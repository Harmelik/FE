using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using FE.Core.Config;

namespace FE.Core
{
    /// <summary>
    /// Pure C# pre-battle preparation session state managing squad deployment, commander switching,
    /// spawn grid swapping, deck edits, preset persistence, and preview/final BattleContext creation.
    /// </summary>
    public sealed class PrepSessionState
    {
        private readonly List<int> rosterCharacterIds = new List<int>();
        private readonly ReadOnlyCollection<int> rosterView;
        private readonly List<GridCoord> spawnGrids = new List<GridCoord>();
        private readonly ReadOnlyCollection<GridCoord> spawnGridsView;
        private readonly Dictionary<int, GridCoord> deployedPositions = new Dictionary<int, GridCoord>();
        private readonly ReadOnlyDictionary<int, GridCoord> deployedPositionsView;
        private readonly List<int> currentCustomCardIds = new List<int>();
        private readonly ReadOnlyCollection<int> currentCustomCardIdsView;

        public StageConfig Stage { get; }
        public int DifficultyId => RosterState.CampaignDifficultyId ?? Stage.DifficultyId;
        public int CampaignXpCap { get; }
        public int MaxDeployLimit { get; }
        public int CommanderId { get; private set; }
        public CampaignRosterState RosterState { get; }
        internal bool HasBoundRoster { get; }
        public IReadOnlyList<int> RosterCharacterIds => rosterView;
        public IReadOnlyList<GridCoord> SpawnGrids => spawnGridsView;
        public IReadOnlyDictionary<int, GridCoord> DeployedPositions => deployedPositionsView;
        public CommanderDeckPresetStore PresetStore { get; }
        public IReadOnlyList<int> CurrentCustomCardIds => currentCustomCardIdsView;
        public LubanDeckValidationResult CurrentValidation { get; private set; }
        public DeckChangeDiff LastTransitionDiff { get; private set; }
        public int DeployedCount => deployedPositions.Count;

        public PrepShopSession OpenShop(CampaignProgressState campaign)
        {
            if (campaign == null) throw new ArgumentNullException(nameof(campaign));
            if (campaign.CurrentStageId != Stage.Id || campaign.RosterState != RosterState)
                throw new InvalidOperationException("商店与备战会话必须使用同一章节和战役阵容。");
            return new PrepShopSession(this, campaign);
        }

        public PrepSessionState(
            StageConfig stage,
            CommanderDeckPresetStore presetStore = null,
            int? campaignXpCapOverride = null,
            CampaignRosterState rosterState = null,
            int preferredCommanderId = 0,
            IReadOnlyDictionary<int, GridCoord> savedDeployedPositions = null)
        {
            Stage = stage ?? throw new ArgumentNullException(nameof(stage));
            PresetStore = presetStore ?? new CommanderDeckPresetStore();
            HasBoundRoster = rosterState != null;
            RosterState = rosterState ?? new CampaignRosterState();
            CampaignXpCap = campaignXpCapOverride ?? stage.CampaignXpCap;

            rosterView = new ReadOnlyCollection<int>(rosterCharacterIds);
            spawnGridsView = new ReadOnlyCollection<GridCoord>(spawnGrids);
            deployedPositionsView = new ReadOnlyDictionary<int, GridCoord>(deployedPositions);
            currentCustomCardIdsView = new ReadOnlyCollection<int>(currentCustomCardIds);

            if (stage.RosterCharacterIds != null)
            {
                for (int i = 0; i < stage.RosterCharacterIds.Count; i++)
                {
                    int charId = stage.RosterCharacterIds[i];
                    if (charId > 0 && !rosterCharacterIds.Contains(charId))
                    {
                        rosterCharacterIds.Add(charId);
                        RosterState.GetOrCreateCharacter(charId);
                    }
                }
            }

            if (stage.PlayerSpawnGrids != null)
            {
                for (int i = 0; i < stage.PlayerSpawnGrids.Count; i++)
                {
                    GridCoordCfg g = stage.PlayerSpawnGrids[i];
                    var coord = new GridCoord(g.X, g.Y);
                    if (!spawnGrids.Contains(coord))
                    {
                        spawnGrids.Add(coord);
                    }
                }
            }

            MaxDeployLimit = Math.Min(Math.Max(0, stage.MaxDeployCount), spawnGrids.Count);
            CommanderId = (preferredCommanderId > 0 && rosterCharacterIds.Contains(preferredCommanderId) && IsCommanderCandidate(preferredCommanderId))
                ? preferredCommanderId
                : stage.DefaultCommanderId;

            if (savedDeployedPositions != null && savedDeployedPositions.Count > 0)
            {
                foreach (KeyValuePair<int, GridCoord> kv in savedDeployedPositions)
                {
                    if (deployedPositions.Count >= MaxDeployLimit)
                    {
                        break;
                    }

                    if (!rosterCharacterIds.Contains(kv.Key) ||
                        !spawnGrids.Contains(kv.Value) ||
                        deployedPositions.ContainsKey(kv.Key))
                    {
                        continue;
                    }

                    bool gridOccupied = false;
                    foreach (GridCoord existing in deployedPositions.Values)
                    {
                        if (existing == kv.Value)
                        {
                            gridOccupied = true;
                            break;
                        }
                    }

                    if (!gridOccupied)
                    {
                        deployedPositions[kv.Key] = kv.Value;
                    }
                }
            }

            if (deployedPositions.Count == 0)
            {
                List<LubanUnitDeployment> defaults = LubanBattleFactory.BuildDefaultPlayerDeployments(stage);
                for (int i = 0; i < defaults.Count; i++)
                {
                    LubanUnitDeployment dep = defaults[i];
                    if (!deployedPositions.ContainsKey(dep.CharacterId))
                    {
                        deployedPositions[dep.CharacterId] = dep.Grid;
                    }
                }
            }

            if (!deployedPositions.ContainsKey(CommanderId) &&
                rosterCharacterIds.Contains(CommanderId) &&
                IsCommanderCandidate(CommanderId))
            {
                if (deployedPositions.Count < MaxDeployLimit)
                {
                    for (int i = 0; i < spawnGrids.Count; i++)
                    {
                        GridCoord candidate = spawnGrids[i];
                        bool occupied = false;
                        foreach (GridCoord existing in deployedPositions.Values)
                        {
                            if (existing == candidate)
                            {
                                occupied = true;
                                break;
                            }
                        }

                        if (!occupied)
                        {
                            deployedPositions[CommanderId] = candidate;
                            break;
                        }
                    }
                }
                else if (deployedPositions.Count > 0)
                {
                    int replaceKey = 0;
                    GridCoord replaceGrid = default;
                    foreach (KeyValuePair<int, GridCoord> kv in deployedPositions)
                    {
                        replaceKey = kv.Key;
                        replaceGrid = kv.Value;
                    }

                    deployedPositions.Remove(replaceKey);
                    deployedPositions[CommanderId] = replaceGrid;
                }
            }

            if (!deployedPositions.ContainsKey(CommanderId) && deployedPositions.Count > 0)
            {
                foreach (int key in deployedPositions.Keys)
                {
                    if (IsCommanderCandidate(key))
                    {
                        CommanderId = key;
                        break;
                    }
                }
            }

            LoadOrCreateDeckForCommander(CommanderId);
            Revalidate();
        }

        public bool IsDeployed(int characterId)
        {
            return deployedPositions.ContainsKey(characterId);
        }

        public bool IsSpawnGrid(GridCoord grid)
        {
            return spawnGrids.Contains(grid);
        }

        public bool TryGetCharacterAtSpawnGrid(GridCoord grid, out int characterId)
        {
            foreach (KeyValuePair<int, GridCoord> kv in deployedPositions)
            {
                if (kv.Value == grid)
                {
                    characterId = kv.Key;
                    return true;
                }
            }

            characterId = 0;
            return false;
        }

        public bool IsCommanderCandidate(int characterId)
        {
            return FE.Core.Config.Config.IsLoaded &&
                   FE.Core.Config.Config.Commander.TryGet(characterId, out _);
        }

        public bool TryToggleDeploy(int characterId, out string feedback)
        {
            feedback = string.Empty;
            if (!rosterCharacterIds.Contains(characterId))
            {
                feedback = "该角色不在本关可出战名单中。";
                return false;
            }

            List<int> prevDeployed = GetDeployedCharacterIdList();

            if (deployedPositions.ContainsKey(characterId))
            {
                if (characterId == CommanderId)
                {
                    feedback = "无法撤下当前主帅，请先切换主帅。";
                    return false;
                }

                deployedPositions.Remove(characterId);
                List<int> nextDeployed = GetDeployedCharacterIdList();
                LastTransitionDiff = LubanDeckbuilderService.EvaluateTransitionDiff(
                    CommanderId,
                    prevDeployed,
                    nextDeployed,
                    currentCustomCardIds,
                    CampaignXpCap,
                    unlockedCardIds: RosterState.UnlockedCardIds,
                    extraWeaknessCardIds: RosterState.BuildTraumaWeaknessCards(nextDeployed, DifficultyId));
                CurrentValidation = LastTransitionDiff.Validation;
                feedback = "已移出出战阵容，请检查牌组槽位与专属卡。";
                return true;
            }

            if (deployedPositions.Count >= MaxDeployLimit)
            {
                feedback = $"本关最多出战 {MaxDeployLimit} 人。";
                return false;
            }

            GridCoord? freeGrid = FindFirstFreeSpawnGrid();
            if (!freeGrid.HasValue)
            {
                feedback = "没有可用的蓝色部署格。";
                return false;
            }

            deployedPositions[characterId] = freeGrid.Value;
            List<int> afterAdd = GetDeployedCharacterIdList();
            LastTransitionDiff = LubanDeckbuilderService.EvaluateTransitionDiff(
                CommanderId,
                prevDeployed,
                afterAdd,
                currentCustomCardIds,
                CampaignXpCap,
                unlockedCardIds: RosterState.UnlockedCardIds,
                extraWeaknessCardIds: RosterState.BuildTraumaWeaknessCards(afterAdd, DifficultyId));
            CurrentValidation = LastTransitionDiff.Validation;
            feedback = "已加入出战阵容。";
            return true;
        }

        public bool TrySelectCommander(int characterId, out string feedback)
        {
            feedback = string.Empty;
            if (!IsCommanderCandidate(characterId))
            {
                feedback = "该角色不具备指挥官资格。";
                return false;
            }

            if (!rosterCharacterIds.Contains(characterId))
            {
                feedback = "该角色不在本关可出战名单中。";
                return false;
            }

            if (characterId == CommanderId)
            {
                return true;
            }

            List<int> prevDeployed = GetDeployedCharacterIdList();
            PresetStore.SavePreset(CommanderId, currentCustomCardIds);

            if (!deployedPositions.ContainsKey(characterId))
            {
                GridCoord? freeGrid = FindFirstFreeSpawnGrid();
                if (freeGrid.HasValue && deployedPositions.Count < MaxDeployLimit)
                {
                    deployedPositions[characterId] = freeGrid.Value;
                }
                else
                {
                    int evictId = FindLastNonCommanderDeployedId();
                    if (evictId <= 0)
                    {
                        feedback = "无法为新主帅腾出部署格。";
                        return false;
                    }

                    GridCoord inheritedGrid = deployedPositions[evictId];
                    deployedPositions.Remove(evictId);
                    deployedPositions[characterId] = inheritedGrid;
                }
            }

            CommanderId = characterId;
            LoadOrCreateDeckForCommander(CommanderId);

            List<int> nextDeployed = GetDeployedCharacterIdList();
            LastTransitionDiff = LubanDeckbuilderService.EvaluateTransitionDiff(
                CommanderId,
                prevDeployed,
                nextDeployed,
                currentCustomCardIds,
                CampaignXpCap,
                unlockedCardIds: RosterState.UnlockedCardIds,
                extraWeaknessCardIds: RosterState.BuildTraumaWeaknessCards(nextDeployed, DifficultyId));
            CurrentValidation = LastTransitionDiff.Validation;

            feedback = FE.Core.Config.Config.Character.TryGet(characterId, out CharacterConfig ch)
                ? $"已切换主帅为「{ch.Name}」。"
                : "已切换主帅。";
            return true;
        }

        public bool TrySwapOrMoveSpawn(GridCoord fromGrid, GridCoord toGrid)
        {
            if (fromGrid == toGrid || !IsSpawnGrid(fromGrid) || !IsSpawnGrid(toGrid))
            {
                return false;
            }

            if (!TryGetCharacterAtSpawnGrid(fromGrid, out int unitA))
            {
                return false;
            }

            if (TryGetCharacterAtSpawnGrid(toGrid, out int unitB))
            {
                deployedPositions[unitA] = toGrid;
                deployedPositions[unitB] = fromGrid;
            }
            else
            {
                deployedPositions[unitA] = toGrid;
            }

            return true;
        }

        public List<CardUpgradeFamily> BuildAvailableCardFamilies(bool includeUnimplemented = false) =>
            LubanDeckbuilderService.BuildAvailableCardFamilies(CommanderId, GetDeployedCharacterIdList(),
                includeUnimplemented, RosterState.UnlockedCardIds);

        public bool TryAddOrUpgradeCard(int cardId, out bool replacedExistingVariant, out string feedback)
        {
            replacedExistingVariant = false;
            feedback = string.Empty;

            if (!FE.Core.Config.Config.IsLoaded)
            {
                feedback = "配置表尚未加载。";
                return false;
            }

            if (!FE.Core.Config.Config.Card.TryGet(cardId, out CardConfig card))
            {
                feedback = $"找不到卡牌 ID={cardId}。";
                return false;
            }

            if (!LubanDeckbuilderService.IsCardUnlocked(card, RosterState.UnlockedCardIds))
            {
                feedback = "该卡牌尚未在战役中解锁。";
                return false;
            }
            if (!LubanDeckbuilderService.IsCardRuntimeSupported(card))
            {
                feedback = $"《{card.Name}》机制暂未实装。";
                return false;
            }

            FE.Core.Config.Config.Commander.TryGet(CommanderId, out CommanderConfig cmd);
            if (card.Role == CardRoleCfg.CharacterSignature)
            {
                Dictionary<int, int> owners = LubanDeckbuilderService.BuildSignatureOwnerLookup();
                if (!owners.TryGetValue(card.Id, out int ownerId) || !deployedPositions.ContainsKey(ownerId))
                {
                    feedback = $"《{card.Name}》所属角色未上场。";
                    return false;
                }
            }
            else if (card.Role == CardRoleCfg.Basic || card.Role == CardRoleCfg.Normal)
            {
                int maxXp = LubanDeckbuilderService.GetCommanderMaxXpForColor(cmd, card.Color);
                if (maxXp < 0)
                {
                    feedback = $"当前主帅不可携带{LubanDeckbuilderService.GetColorDisplayName(card.Color)}卡牌。";
                    return false;
                }

                if (card.XpLevel > maxXp)
                {
                    feedback = $"需{LubanDeckbuilderService.GetColorDisplayName(card.Color)} ≥ {card.XpLevel}级。";
                    return false;
                }
            }
            else
            {
                feedback = $"《{card.Name}》为锁定卡，不可手动编入。";
                return false;
            }

            if (!PresetStore.TryAddOrUpgradeVariant(currentCustomCardIds, cardId, out List<int> next, out replacedExistingVariant))
            {
                feedback = $"《{card.Name}》已达到携带上限。";
                return false;
            }

            currentCustomCardIds.Clear();
            currentCustomCardIds.AddRange(next);
            PresetStore.SavePreset(CommanderId, currentCustomCardIds);
            Revalidate();

            feedback = replacedExistingVariant
                ? $"已将同系卡牌替换为《{card.Name}》。"
                : $"已加入《{card.Name}》。";
            return true;
        }

        public bool TryRemoveCard(int cardId)
        {
            for (int i = currentCustomCardIds.Count - 1; i >= 0; i--)
            {
                if (currentCustomCardIds[i] == cardId)
                {
                    currentCustomCardIds.RemoveAt(i);
                    PresetStore.SavePreset(CommanderId, currentCustomCardIds);
                    Revalidate();
                    return true;
                }
            }

            return false;
        }

        public void StripInvalidCards()
        {
            List<int> cleaned = PresetStore.StripInvalidCards(
                CommanderId,
                GetDeployedCharacterIdList(),
                CampaignXpCap,
                currentCustomCardIds,
                unlockedCardIds: RosterState.UnlockedCardIds);
            currentCustomCardIds.Clear();
            currentCustomCardIds.AddRange(cleaned);
            PresetStore.SavePreset(CommanderId, currentCustomCardIds);
            Revalidate();
        }

        public void Revalidate()
        {
            List<int> deployedIds = GetDeployedCharacterIdList();
            List<int> traumaWeaknesses = RosterState.BuildTraumaWeaknessCards(deployedIds, DifficultyId);
            CurrentValidation = LubanDeckbuilderService.ValidateDeck(
                CommanderId,
                deployedIds,
                currentCustomCardIds,
                CampaignXpCap,
                traumaWeaknesses,
                unlockedCardIds: RosterState.UnlockedCardIds);
        }

        public int GetDeployedTraumaCount()
        {
            int count = 0;
            foreach (int charId in deployedPositions.Keys)
            {
                CharacterProgressionState st = RosterState.GetOrCreateCharacter(charId);
                if (st != null && st.HasTrauma)
                {
                    count++;
                }
            }

            return count;
        }

        public bool CanStartBattle(out string blockingReason)
        {
            blockingReason = string.Empty;
            Revalidate();

            if (deployedPositions.Count == 0)
            {
                blockingReason = "至少需要出战 1 名角色。";
                return false;
            }

            if (!deployedPositions.ContainsKey(CommanderId))
            {
                blockingReason = "当前主帅未在出战阵容中。";
                return false;
            }

            foreach (int id in deployedPositions.Keys)
            {
                if (RosterState.Characters.TryGetValue(id, out var unit) && unit.EquippedWeaponIndex >= 0)
                    continue;
                string name = Config.Config.Character.TryGet(id, out var ch) ? ch.Name : $"角色 #{id}";
                blockingReason = $"「{name}」没有可装备的主手武器，请调整装备或职业。";
                return false;
            }

            if (!CurrentValidation.IsValid)
            {
                blockingReason = CurrentValidation.Issues.Count > 0
                    ? CurrentValidation.Issues[0].Message
                    : "牌组构筑尚不合法。";
                return false;
            }

            return true;
        }

        public List<int> GetDeployedCharacterIdList()
        {
            var ids = new List<int>(deployedPositions.Count);
            foreach (int charId in deployedPositions.Keys)
            {
                ids.Add(charId);
            }

            return ids;
        }

        public List<LubanUnitDeployment> BuildLaunchDeployments()
        {
            var list = new List<LubanUnitDeployment>(deployedPositions.Count);
            // Keep roster ordering deterministic; ensure commander is marked explicitly.
            for (int i = 0; i < rosterCharacterIds.Count; i++)
            {
                int charId = rosterCharacterIds[i];
                if (deployedPositions.TryGetValue(charId, out GridCoord grid))
                {
                    CharacterProgressionState st = RosterState.GetOrCreateCharacter(charId);
                    list.Add(st != null
                        ? st.ToDeployment(grid, isCommander: charId == CommanderId)
                        : new LubanUnitDeployment(charId, grid, isCommander: charId == CommanderId));
                }
            }

            return list;
        }

        /// <summary>
        /// Always succeeds even if the deck is currently incomplete or invalid, so the live HD-2D map,
        /// hover panels, danger zone, and unit detail dossier always stay responsive during Prep.
        /// </summary>
        public BattleContext BuildPreviewBattleContext(BattleMap map, int randomSeed)
        {
            if (map == null)
            {
                throw new ArgumentNullException(nameof(map));
            }

            var controller = new BattleUnitController();
            int nextUnitId = 0;

            List<LubanUnitDeployment> playerDeps = BuildLaunchDeployments();
            for (int i = 0; i < playerDeps.Count; i++)
            {
                // Keep damaged saves editable without inventing a weapon or granting proficiency.
                if (!RosterState.Characters.TryGetValue(playerDeps[i].CharacterId, out var state) ||
                    state.EquippedWeaponIndex < 0) continue;
                BattleUnit unit = LubanBattleFactory.CreateBattleUnit(
                    new UnitId(nextUnitId++),
                    Faction.Player,
                    playerDeps[i]);
                controller.AddUnit(unit, map);
            }

            for (int i = 0; i < Stage.EnemySpawns.Count; i++)
            {
                StageEnemySpawn spawn = Stage.EnemySpawns[i];
                var enemyDep = new LubanUnitDeployment(
                    spawn.CharacterId,
                    new GridCoord(spawn.X, spawn.Y),
                    spawn.ClassId > 0 ? spawn.ClassId : (int?)null,
                    spawn.Level > 0 ? spawn.Level : (int?)null,
                    spawn.IsBoss,
                    isCommander: false);
                BattleUnit unit = LubanBattleFactory.CreateBattleUnit(
                    new UnitId(nextUnitId++),
                    Faction.Enemy,
                    enemyDep,
                    spawn);
                controller.AddUnit(unit, map);
            }

            var turns = new BattleTurnController(controller);
            var energy = new BattleEnergyState();
            var cards = new BattleCardController(
                LubanBattleFactory.CreateBattleCardRules(),
                Array.Empty<CardProfile>());
            var rules = new BattleRulePipeline();
            FE.Core.Config.Config.Commander.TryGet(CommanderId, out CommanderConfig cmdCfg);
            IBattleRuleModifier cmdRule = LubanBattleFactory.CreateCommanderPassiveRule(cmdCfg);
            if (cmdRule != null)
            {
                rules.Register(cmdRule);
            }

            return new BattleContext(
                map,
                controller,
                new SeededBattleRandom(randomSeed),
                turns,
                LubanBattleFactory.CreateObjective(Stage),
                energy,
                cards,
                rules,
                enemyAiRules: LubanBattleFactory.CreateEnemyAiRules(DifficultyId), stage: Stage);
        }

        public BattleContext BuildFinalBattleContext(BattleMap map, int randomSeed, bool enableOpeningMulligan = false)
        {
            if (!CanStartBattle(out string reason)) throw new InvalidOperationException(reason);
            List<int> deployedIds = GetDeployedCharacterIdList();
            List<int> traumaWeaknesses = RosterState.BuildTraumaWeaknessCards(deployedIds, DifficultyId);
            var battle = LubanBattleFactory.CreateBattleContextFromStage(
                Stage,
                map,
                randomSeed,
                CommanderId,
                BuildLaunchDeployments(),
                currentCustomCardIds,
                CampaignXpCap,
                traumaWeaknesses,
                enableOpeningMulligan,
                difficultyOverrideId: DifficultyId,
                unlockedCardIds: RosterState.UnlockedCardIds);
            battle.LaunchRoster = RosterState;
            return battle;
        }

        private void LoadOrCreateDeckForCommander(int commanderId)
        {
            currentCustomCardIds.Clear();
            if (PresetStore.HasPreset(commanderId))
            {
                currentCustomCardIds.AddRange(PresetStore.GetPreset(commanderId));
            }
            else
            {
                List<int> defaultDeck = LubanDeckbuilderService.BuildDefaultCustomDeck(
                    commanderId,
                    GetDeployedCharacterIdList(),
                    CampaignXpCap);
                currentCustomCardIds.AddRange(defaultDeck);
                PresetStore.SavePreset(commanderId, currentCustomCardIds);
            }
        }

        private GridCoord? FindFirstFreeSpawnGrid()
        {
            for (int i = 0; i < spawnGrids.Count; i++)
            {
                GridCoord candidate = spawnGrids[i];
                if (!TryGetCharacterAtSpawnGrid(candidate, out _))
                {
                    return candidate;
                }
            }

            return null;
        }

        private int FindLastNonCommanderDeployedId()
        {
            for (int i = rosterCharacterIds.Count - 1; i >= 0; i--)
            {
                int charId = rosterCharacterIds[i];
                if (charId != CommanderId && deployedPositions.ContainsKey(charId))
                {
                    return charId;
                }
            }

            return 0;
        }
    }
}
