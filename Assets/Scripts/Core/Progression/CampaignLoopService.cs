using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using FE.Core.Config;

namespace FE.Core
{
    public readonly struct CampaignChapterRecord
    {
        public int StageId { get; }
        public string StageName { get; }
        public int Turns { get; }
        public int Rewinds { get; }
        public int DefeatedEnemies { get; }
        public int TotalEnemies { get; }
        public bool BonusObjectiveAchieved { get; }

        public IReadOnlyList<CampaignUnitRecord> UnitContributions { get; }

        public CampaignChapterRecord(int stageId, string stageName, int turns, int rewinds,
            int defeatedEnemies, int totalEnemies, bool bonusObjectiveAchieved,
            IEnumerable<CampaignUnitRecord> contributions = null)
        {
            UnitContributions = contributions?.ToList().AsReadOnly();
            StageId = stageId;
            StageName = stageName ?? string.Empty;
            Turns = Math.Max(0, turns);
            Rewinds = Math.Max(0, rewinds);
            TotalEnemies = Math.Max(0, totalEnemies);
            DefeatedEnemies = Math.Min(TotalEnemies, Math.Max(0, defeatedEnemies));
            BonusObjectiveAchieved = bonusObjectiveAchieved;
        }

        // Equality compares the public chapter results, independent of optional replay details.
        public override bool Equals(object obj) => obj is CampaignChapterRecord other &&
            (StageId, StageName, Turns, Rewinds, DefeatedEnemies, TotalEnemies, BonusObjectiveAchieved)
            .Equals((other.StageId, other.StageName, other.Turns, other.Rewinds, other.DefeatedEnemies,
                other.TotalEnemies, other.BonusObjectiveAchieved));

        public override int GetHashCode() =>
            (StageId, StageName, Turns, Rewinds, DefeatedEnemies, TotalEnemies, BonusObjectiveAchieved).GetHashCode();
    }

    public readonly struct CampaignUnitRecord
    {
        public int CharacterId { get; }
        public int BattlesDeployed { get; }
        public int TotalKills { get; }
        public int TotalRetreats { get; }

        public CampaignUnitRecord(int characterId, int battlesDeployed, int totalKills, int totalRetreats)
        {
            CharacterId = characterId;
            BattlesDeployed = Math.Max(0, battlesDeployed);
            TotalKills = Math.Max(0, totalKills);
            TotalRetreats = Math.Min(BattlesDeployed, Math.Max(0, totalRetreats));
        }
    }

    /// <summary>
    /// Full persistent campaign state spanning multiple chapters, deck presets,
    /// convoy inventory, XP budget cap, and every character's dual-track progression.
    /// </summary>
    public sealed class CampaignProgressState
    {
        public int Gold { get; set; }
        public List<int> UnlockedCardIds => RosterState.UnlockedCardIds;
        public Dictionary<string, int> ShopPurchasedCounts { get; } = new(StringComparer.Ordinal);
        private int currentStageId;
        public int ShopStockStageId => currentStageId;
        public int CurrentStageId
        {
            get => currentStageId;
            set
            {
                if (value == currentStageId) return;
                currentStageId = value;
                ShopPurchasedCounts.Clear();
            }
        }
        public int CampaignXpCap { get; set; }
        public int DifficultyId
        {
            get => RosterState.CampaignDifficultyId.Value;
            set => RosterState.CampaignDifficultyId = value;
        }
        public bool IsCampaignCleared { get; set; }
        public List<CampaignChapterRecord> ChapterRecords { get; } = new();
        public Dictionary<int, CampaignUnitRecord> UnitRecords { get; } = new();
        public int SelectedCommanderId { get; set; }
        public int SavedDeploymentStageId { get; set; }
        public Dictionary<int, GridCoord> SavedDeployedPositions { get; } = new Dictionary<int, GridCoord>();
        public List<int> CompletedStageIds { get; } = new List<int>();
        public CampaignRosterState RosterState { get; }
        public CommanderDeckPresetStore PresetStore { get; }

        public CampaignProgressState(
            int currentStageId,
            int campaignXpCap,
            int difficultyId,
            CampaignRosterState rosterState = null,
            CommanderDeckPresetStore presetStore = null,
            IEnumerable<int> completedStageIds = null)
        {
            CurrentStageId = Math.Max(1, currentStageId);
            CampaignXpCap = Math.Max(0, campaignXpCap);
            RosterState = rosterState ?? new CampaignRosterState();
            if (RosterState.CampaignDifficultyId.HasValue)
                throw new ArgumentException("Roster already belongs to a campaign.", nameof(rosterState));
            DifficultyId = Math.Max(1, difficultyId);
            PresetStore = presetStore ?? new CommanderDeckPresetStore();

            if (completedStageIds != null)
            {
                foreach (int id in completedStageIds)
                {
                    if (id > 0 && !CompletedStageIds.Contains(id))
                    {
                        CompletedStageIds.Add(id);
                    }
                }
            }
        }

        // Preserve historical totals that predate chapter-level accounting.
        internal Dictionary<int, CampaignUnitRecord> LegacyUnits { get; private set; }

        internal IEnumerable<CampaignChapterRecord> UniqueChapters() => ChapterRecords
            .Where(c => Config.Config.Stage.TryGet(c.StageId, out _))
            .GroupBy(c => c.StageId).Select(g => g.Last());

        // Read from the same distinct chapter set as the ending, including for imported in-memory rows.
        internal Dictionary<int, CampaignUnitRecord> UnitTotals(IEnumerable<CampaignChapterRecord> chapters)
        {
            if (LegacyUnits == null) return UnitRecords;
            var totals = new Dictionary<int, CampaignUnitRecord>(LegacyUnits);
            foreach (var chapter in chapters)
            {
                if (chapter.UnitContributions == null) continue;
                foreach (var unit in chapter.UnitContributions)
                    Credit(totals, unit.CharacterId, unit.TotalKills, unit.TotalRetreats > 0);
            }
            return totals;
        }

        internal void RebuildUnitRecords(Dictionary<int, CampaignUnitRecord> legacy)
        {
            LegacyUnits = legacy;
            var totals = UnitTotals(UniqueChapters());
            UnitRecords.Clear();
            foreach (var pair in totals) UnitRecords.Add(pair.Key, pair.Value);
        }

        public void UpsertChapterRecord(CampaignChapterRecord record)
        {
            if (record.StageId <= 0) throw new ArgumentOutOfRangeException(nameof(record));
            int index = ChapterRecords.FindIndex(r => r.StageId == record.StageId);
            if (index < 0) ChapterRecords.Add(record);
            else
            {
                ChapterRecords[index] = record;
                for (int i = ChapterRecords.Count - 1; i > index; i--)
                    if (ChapterRecords[i].StageId == record.StageId) ChapterRecords.RemoveAt(i);
            }
            if (record.UnitContributions != null || LegacyUnits != null)
                RebuildUnitRecords(LegacyUnits ?? new Dictionary<int, CampaignUnitRecord>(UnitRecords));
        }

        public void AccumulateUnitRecord(int characterId, int kills, bool retreated)
        {
            if (characterId <= 0) throw new ArgumentOutOfRangeException(nameof(characterId));
            if (LegacyUnits != null) Credit(LegacyUnits, characterId, kills, retreated);
            Credit(UnitRecords, characterId, kills, retreated);
        }

        private static void Credit(Dictionary<int, CampaignUnitRecord> records, int characterId, int kills, bool retreated)
        {
            records.TryGetValue(characterId, out var prior);
            static int Add(int value, int delta) => (int)Math.Min(int.MaxValue, (long)value + Math.Max(0, delta));
            records[characterId] = new CampaignUnitRecord(characterId, Add(prior.BattlesDeployed, 1),
                Add(prior.TotalKills, kills), Add(prior.TotalRetreats, retreated ? 1 : 0));
        }

        public static CampaignProgressState CreateNewCampaign(int startStageId = 1, int? difficultyId = null)
        {
            if (difficultyId is int selected)
            {
                bool valid = Config.Config.IsLoaded
                    ? Config.Config.Difficulty.TryGet(selected, out _)
                    : selected >= 1 && selected <= 3;
                if (!valid) throw new ArgumentOutOfRangeException(nameof(difficultyId), selected, "无效的战役难度。");
            }

            Config.Config.Stage.TryGet(startStageId, out var stage);
            var state = new CampaignProgressState(
                startStageId,
                stage?.CampaignXpCap ?? 8,
                difficultyId ?? stage?.DifficultyId ?? 2)
            {
                Gold = Config.Config.GlobalConst?.StartingGold ?? 500,
                SelectedCommanderId = stage?.DefaultCommanderId ?? 0
            };

            if (stage?.RosterCharacterIds != null)
            {
                foreach (int id in stage.RosterCharacterIds) state.RosterState.GetOrCreateCharacter(id);
            }

            return state;
        }

        public void CapturePrepState(PrepSessionState prep)
        {
            if (prep == null) return;
            SelectedCommanderId = prep.CommanderId;
            SavedDeploymentStageId = prep.Stage != null ? prep.Stage.Id : CurrentStageId;
            SavedDeployedPositions.Clear();
            foreach (KeyValuePair<int, GridCoord> kv in prep.DeployedPositions)
            {
                SavedDeployedPositions[kv.Key] = kv.Value;
            }
        }
    }

    public sealed class BattleSettlementUnitReport
    {
        public int CharacterId { get; }
        public string CharacterName { get; }
        public bool WasRetreated { get; }
        public bool NewlyTraumatized { get; }
        public int ExpEarned { get; }
        public int LevelsGained { get; }
        public int NewLevel { get; }
        public int NewExp { get; }
        public int MasteryEarned { get; }
        public int UnlockedMasteryPassiveId { get; }
        public int Kills { get; }

        public BattleSettlementUnitReport(
            int characterId,
            string characterName,
            bool wasRetreated,
            bool newlyTraumatized,
            int expEarned,
            int levelsGained,
            int newLevel,
            int newExp,
            int masteryEarned,
            int unlockedMasteryPassiveId,
            int kills)
        {
            CharacterId = characterId;
            CharacterName = characterName ?? string.Empty;
            WasRetreated = wasRetreated;
            NewlyTraumatized = newlyTraumatized;
            ExpEarned = expEarned;
            LevelsGained = levelsGained;
            NewLevel = newLevel;
            NewExp = newExp;
            MasteryEarned = masteryEarned;
            UnlockedMasteryPassiveId = unlockedMasteryPassiveId;
            Kills = kills;
        }
    }

    public sealed class BattleSettlementReport
    {
        public BonusObjectiveResult BonusObjective { get; }
        /// <summary>仅地图事件获得的军费。</summary>
        public int EarnedGold { get; }
        public int ClearGoldReward { get; }
        /// <summary>结算后战役军费余额，含原余额、地图收入和通关奖励。</summary>
        public int TotalGold { get; }
        public int BonusXpCapFromLoot { get; }
        public IReadOnlyList<int> ConvoyWeaponIds { get; }
        public IReadOnlyList<int> ConvoyItemIds { get; }
        public IReadOnlyList<int> NewlyUnlockedCardIds { get; }
        public int ClearedStageId { get; }
        public string ClearedStageName { get; }
        public int NextStageId { get; }
        public bool IsCampaignCleared { get; }
        public int TurnCount { get; }
        public int RewindCount { get; }
        public int DefeatedEnemies { get; }
        public int TotalEnemies { get; }
        public bool BonusObjectiveAchieved { get; }
        public string BonusObjectiveDesc { get; }
        public int OldXpCap { get; }
        public int NewXpCap { get; }
        public IReadOnlyList<BattleSettlementUnitReport> UnitReports { get; }
        public IReadOnlyList<int> RewardWeaponIds { get; }
        public IReadOnlyList<int> RewardItemIds { get; }
        public IReadOnlyList<int> BenchRecoveredCharacterIds { get; }

        public BattleSettlementReport(
            int clearedStageId,
            string clearedStageName,
            int nextStageId,
            int turnCount,
            int rewindCount,
            int defeatedEnemies,
            int totalEnemies,
            bool bonusObjectiveAchieved,
            string bonusObjectiveDesc,
            int oldXpCap,
            int newXpCap,
            IList<BattleSettlementUnitReport> unitReports,
            IList<int> rewardWeaponIds,
            IList<int> rewardItemIds,
            IList<int> benchRecoveredCharacterIds,
            BonusObjectiveResult bonusObjective = default,
            BattleLootLedger loot = null,
            IList<int> newlyUnlockedCardIds = null,
            int clearGoldReward = 0,
            int totalGold = 0)
            : this(nextStageId == 0, clearedStageId, clearedStageName, nextStageId, turnCount, rewindCount,
                defeatedEnemies, totalEnemies, bonusObjectiveAchieved, bonusObjectiveDesc, oldXpCap, newXpCap,
                unitReports, rewardWeaponIds, rewardItemIds, benchRecoveredCharacterIds, bonusObjective, loot,
                newlyUnlockedCardIds, clearGoldReward, totalGold)
        {
        }

        internal BattleSettlementReport(
            bool isCampaignCleared, int clearedStageId, string clearedStageName, int nextStageId,
            int turnCount, int rewindCount, int defeatedEnemies, int totalEnemies,
            bool bonusObjectiveAchieved, string bonusObjectiveDesc, int oldXpCap, int newXpCap,
            IList<BattleSettlementUnitReport> unitReports, IList<int> rewardWeaponIds,
            IList<int> rewardItemIds, IList<int> benchRecoveredCharacterIds, BonusObjectiveResult bonusObjective,
            BattleLootLedger loot, IList<int> newlyUnlockedCardIds, int clearGoldReward, int totalGold)
        {
            IsCampaignCleared = isCampaignCleared;
            BonusObjective = bonusObjective;
            EarnedGold = loot?.EarnedGold ?? 0;
            ClearGoldReward = clearGoldReward;
            TotalGold = totalGold;
            BonusXpCapFromLoot = loot?.PendingBonusXpCap ?? 0;
            ConvoyWeaponIds = loot?.Weapons.ToArray() ?? Array.Empty<int>();
            ConvoyItemIds = loot?.Items.ConvertAll(item => item.ItemId).ToArray() ?? Array.Empty<int>();
            NewlyUnlockedCardIds = new ReadOnlyCollection<int>(newlyUnlockedCardIds ?? Array.Empty<int>());
            ClearedStageId = clearedStageId;
            ClearedStageName = clearedStageName ?? string.Empty;
            NextStageId = nextStageId;
            TurnCount = turnCount;
            RewindCount = rewindCount;
            DefeatedEnemies = defeatedEnemies;
            TotalEnemies = totalEnemies;
            BonusObjectiveAchieved = bonusObjectiveAchieved;
            BonusObjectiveDesc = bonusObjectiveDesc ?? string.Empty;
            OldXpCap = oldXpCap;
            NewXpCap = newXpCap;
            UnitReports = new ReadOnlyCollection<BattleSettlementUnitReport>(unitReports ?? Array.Empty<BattleSettlementUnitReport>());
            RewardWeaponIds = new ReadOnlyCollection<int>(rewardWeaponIds ?? Array.Empty<int>());
            RewardItemIds = new ReadOnlyCollection<int>(rewardItemIds ?? Array.Empty<int>());
            BenchRecoveredCharacterIds = new ReadOnlyCollection<int>(benchRecoveredCharacterIds ?? Array.Empty<int>());
        }
    }

    public static class BattleSettlementService
    {
        private static void CheckConvoyCapacity(ConvoyInventory convoy, StageConfig stage, BattleLootLedger loot)
        {
            // A map and a chapter can both award the same stack.
            var counts = new Dictionary<int, long>();
            void Count(int id, int owned)
            {
                if (id <= 0) return;
                counts.TryGetValue(id, out long added);
                if (owned + added + 1 > int.MaxValue) throw new OverflowException("结算后运输队库存将超出上限。");
                counts[id] = added + 1;
            }
            foreach (int id in loot.PendingConvoyWeapons) Count(id, convoy.GetWeaponCount(id));
            foreach (int id in stage.RewardWeaponIds) Count(id, convoy.GetWeaponCount(id));
            counts.Clear();
            foreach (var item in loot.Items) Count(item.ItemId, convoy.GetItemCount(item.ItemId));
            foreach (int id in stage.RewardItemIds) Count(id, convoy.GetItemCount(id));
        }

        private static bool MatchesObjective(IBattleObjective actual, StageConfig stage)
        {
            var expected = LubanBattleFactory.CreateObjective(stage);
            if (actual.GetType() != expected.GetType()) return false;
            return expected switch
            {
                DefendBattleObjective d => actual is DefendBattleObjective a &&
                    d.RequiredTurns == a.RequiredTurns && d.DefendGrids.SequenceEqual(a.DefendGrids),
                EscapeBattleObjective e => actual is EscapeBattleObjective a &&
                    e.Mode == a.Mode && e.EscapeGrids.SequenceEqual(a.EscapeGrids),
                SeizeBattleObjective s => actual is SeizeBattleObjective a && s.SeizeGrids.SequenceEqual(a.SeizeGrids),
                _ => true
            };
        }

        public static BattleSettlementReport ApplyVictorySettlement(
            CampaignProgressState campaign,
            PrepSessionState prepSession,
            BattleContext finishedContext,
            int rewindCount)
        {
            if (campaign == null) throw new ArgumentNullException(nameof(campaign));
            if (prepSession == null) throw new ArgumentNullException(nameof(prepSession));
            if (finishedContext == null) throw new ArgumentNullException(nameof(finishedContext));

            StageConfig stage = prepSession.Stage;
            if (finishedContext.VictorySettled || finishedContext.Stage != stage ||
                campaign.CurrentStageId != stage.Id ||
                finishedContext.Turns.CurrentOutcome.OutcomeType != BattleOutcomeType.PlayerVictory ||
                !MatchesObjective(finishedContext.Objective, stage) ||
                !Config.Config.Stage.TryGet(stage.Id, out var chapter))
                throw new InvalidOperationException("Victory settlement is unavailable for this battle.");

            // A standalone board can reuse a chapter template for its own map objectives.
            // It has no campaign launch or chapter clear, and may omit a roster binding.
            bool customMap = stage != chapter;
            if (customMap)
            {
                if (finishedContext.Map.IsScenarioMap || finishedContext.LaunchRoster != null ||
                    (prepSession.HasBoundRoster && prepSession.RosterState != campaign.RosterState))
                    throw new InvalidOperationException("Invalid standalone map settlement.");
            }
            else if (prepSession.RosterState != campaign.RosterState || finishedContext.LaunchRoster != campaign.RosterState)
                throw new InvalidOperationException("Battle and prep must belong to this campaign.");

            StageConfig nextStage = null;
            if (!customMap && stage.NextStageId != 0 &&
                (stage.NextStageId < 0 || !Config.Config.Stage.TryGet(stage.NextStageId, out nextStage)))
                throw new InvalidOperationException($"Missing successor for chapter {stage.Id}.");

            rewindCount = Math.Max(rewindCount, finishedContext.RewindCount);
            var bonus = BonusObjectiveEvaluator.Evaluate(finishedContext, stage, rewindCount, BattleOutcomeType.PlayerVictory);
            var loot = finishedContext.MapEvents.Loot;
            int clearGold = customMap ? 0 : stage.ClearGoldReward;
            int finalGold = checked((int)((long)campaign.Gold + clearGold + loot.EarnedGold));
            CheckConvoyCapacity(campaign.RosterState.Convoy, stage, loot);
            bool bonusAchieved = bonus.Status == BonusObjectiveStatus.Achieved;
            int oldXpCap = campaign.CampaignXpCap;
            long xpGain = (long)loot.PendingBonusXpCap + Math.Max(0, stage.ClearXpCapReward) +
                (bonusAchieved ? Math.Max(0, stage.BonusXpCapReward) : 0);
            int finalXpCap = (int)Math.Min(int.MaxValue, oldXpCap + xpGain);
            var unlocked = new List<int>();
            foreach (int id in loot.PendingUnlockedCardIds)
            {
                if (campaign.UnlockedCardIds.Contains(id)) continue;
                campaign.UnlockedCardIds.Add(id);
                unlocked.Add(id);
            }
            campaign.Gold = finalGold;
            campaign.CampaignXpCap = finalXpCap;
            foreach (int id in loot.PendingConvoyWeapons) campaign.RosterState.Convoy.AddWeapon(id, 1);
            foreach (var item in loot.Items) campaign.RosterState.Convoy.StoreItem(item);
            var deployedIds = new List<int>();
            var unitReports = new List<BattleSettlementUnitReport>();
            int defeatedEnemies = 0;
            int totalEnemies = 0;

            IReadOnlyList<BattleUnit> allUnits = finishedContext.Units.AllUnits;
            for (int i = 0; i < allUnits.Count; i++)
            {
                BattleUnit u = allUnits[i];
                if (u.Fac == Faction.Enemy)
                {
                    totalEnemies++;
                    if (u.IsDead) defeatedEnemies++;
                    continue;
                }

                if (u.Fac != Faction.Player || u.CharacterConfigId <= 0)
                {
                    continue;
                }

                deployedIds.Add(u.CharacterConfigId);
                CharacterProgressionState prog = campaign.RosterState.GetOrCreateCharacter(u.CharacterConfigId);
                if (prog == null)
                {
                    continue;
                }

                // Rule 1.2A: Retreated units keep earned EXP/mastery and gain Trauma post-battle.
                // Rule 1.3B: SyncFromBattleUnit persists exact remaining consumable charges.
                prog.SyncFromBattleUnit(u);

                bool retreated = u.IsDead || u.WasAbandonedOnEscape;
                bool newlyTraumatized = false;
                if (retreated)
                {
                    if (!prog.HasTrauma)
                    {
                        prog.SetTrauma(true);
                        newlyTraumatized = true;
                    }
                }

                unitReports.Add(new BattleSettlementUnitReport(
                    u.CharacterConfigId,
                    u.DisplayName,
                    retreated,
                    newlyTraumatized,
                    u.BattleExpEarnedTotal,
                    u.BattleLevelsGained,
                    prog.Level,
                    prog.CurrentExp,
                    u.BattleMasteryEarnedTotal,
                    u.NewlyUnlockedMasteryPassiveId,
                    u.BattleKillsCount));
            }

            // Bench recovery heals Trauma on characters who sat out this chapter.
            List<int> benchRecovered = campaign.RosterState.ResolvePostBattleBenchRecovery(deployedIds);

            // Grant stage rewards directly into shared Convoy.
            var rewardWeapons = new List<int>();
            if (stage.RewardWeaponIds != null)
            {
                for (int i = 0; i < stage.RewardWeaponIds.Count; i++)
                {
                    int wId = stage.RewardWeaponIds[i];
                    if (wId > 0)
                    {
                        campaign.RosterState.Convoy.AddWeapon(wId, 1);
                        rewardWeapons.Add(wId);
                    }
                }
            }

            var rewardItems = new List<int>();
            if (stage.RewardItemIds != null)
            {
                for (int i = 0; i < stage.RewardItemIds.Count; i++)
                {
                    int itId = stage.RewardItemIds[i];
                    if (itId > 0)
                    {
                        campaign.RosterState.Convoy.AddItem(itId, 1);
                        rewardItems.Add(itId);
                    }
                }
            }

            int nextStageId = 0;
            if (nextStage != null)
            {
                nextStageId = nextStage.Id;
                campaign.CurrentStageId = nextStageId;
                campaign.SelectedCommanderId = prepSession.CommanderId;
                campaign.SavedDeploymentStageId = 0;
                campaign.SavedDeployedPositions.Clear();
                if (nextStage.RosterCharacterIds != null)
                {
                    for (int i = 0; i < nextStage.RosterCharacterIds.Count; i++)
                    {
                        campaign.RosterState.GetOrCreateCharacter(nextStage.RosterCharacterIds[i]);
                    }
                }
            }

            // Standalone maps also return nextStageId == 0, but never clear a campaign chapter.
            bool cleared = !customMap && stage.NextStageId == 0;
            var report = new BattleSettlementReport(
                cleared,
                stage.Id,
                stage.Name,
                nextStageId,
                finishedContext.TurnCount,
                rewindCount,
                defeatedEnemies,
                totalEnemies,
                bonusAchieved,
                bonus.Description,
                oldXpCap,
                campaign.CampaignXpCap,
                unitReports,
                rewardWeapons,
                rewardItems,
                benchRecovered,
                bonus,
                loot,
                unlocked,
                clearGold,
                finalGold);

            if (!customMap)
            {
                if (!campaign.CompletedStageIds.Contains(stage.Id)) campaign.CompletedStageIds.Add(stage.Id);
                campaign.UpsertChapterRecord(new CampaignChapterRecord(stage.Id, stage.Name, report.TurnCount,
                    rewindCount, defeatedEnemies, totalEnemies, bonusAchieved,
                    unitReports.Select(u => new CampaignUnitRecord(u.CharacterId, 1, u.Kills, u.WasRetreated ? 1 : 0))));
                if (cleared) campaign.IsCampaignCleared = true;
            }
            finishedContext.VictorySettled = true;
            return report;
        }
    }
}
