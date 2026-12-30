using FE.Core;
using System;
using System.Collections.Generic;

namespace FE.Battle
{
    /// <summary>
    /// 
    /// </summary>
    public class BattleSetUpFactory
    {
        public BattleContext CreateContext(
            BattleEncounterConfig config,
            int battleRandomSeed,
            BattleCommanderPreset commanderPreset = BattleCommanderPreset.DefaultEncounterDeck)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            if (config.MapConfig == null)
            {
                throw new InvalidOperationException(
                    "BattleEncounterConfig has no map config.");
            }

            if (config.PlayerDeployments == null ||
                config.EnemyDeployments == null)
            {
                throw new InvalidOperationException(
                    "BattleEncounterConfig deployment lists are null.");
            }

            if (config.ObjectiveConfig == null)
            {
                throw new InvalidOperationException(
                    "BattleEncounterConfig has no objective config.");
            }

            BattleConfigLoader.EnsureLoaded();

            ValidateBossDeployments(config);
            BattleLaunchData launchData =
                StageFCommanderCatalog.CreatePresetLaunchData(commanderPreset);
            int commanderDeploymentIndex = ResolveCommanderDeploymentIndex(
                config.PlayerDeployments,
                commanderPreset);

            BattleMap map = config.MapConfig.CreateMap();
            BattleUnitController controller = new BattleUnitController();
            IBattleObjective objective =
                config.ObjectiveConfig.CreateRuntimeObjective();
            int value = 0;
            UnitId curId = new UnitId(value);
            for (int i = 0; i < config.PlayerDeployments.Count; i++)
            {
                var player = config.PlayerDeployments[i];
                bool isCommander =
                    commanderDeploymentIndex >= 0 &&
                    i == commanderDeploymentIndex;
                BattleUnit unit = CreateUnit(
                    curId,
                    Faction.Player,
                    player,
                    isCommander);
                var addedUnit = controller.AddUnit(unit, map);
                if (addedUnit == null)
                {
                    throw new InvalidOperationException(
                        $"Player deployment {curId} could not be added. " +
                        $"Position: {player.GridPosition}.");
                }
                value++;
                curId = new UnitId(value);
            }

            foreach (var enemy in config.EnemyDeployments)
            {
                BattleUnit unit = CreateUnit(
                    curId,
                    Faction.Enemy,
                    enemy);
                var addedUnit = controller.AddUnit(unit, map);
                if (addedUnit == null)
                {
                    throw new InvalidOperationException(
                        $"Enemy deployment {curId} could not be added. " +
                        $"Position: {enemy.GridPosition}.");
                }
                value++;
                curId = new UnitId(value);
            }
            BattleTurnController turns =
                new BattleTurnController(controller);
            BattleEnergyState energy = config.DeckConfig != null
                ? config.DeckConfig.CreateEnergyState()
                : new BattleEnergyState();
            BattleCardController cards = launchData != null
                ? new BattleCardController(launchData.CardRules, launchData.BattleDeck)
                : (config.DeckConfig != null
                    ? config.DeckConfig.CreateCardController()
                    : new BattleCardController());

            BattleRulePipeline rules = new BattleRulePipeline();
            if (launchData?.Commander?.PassiveRule != null)
            {
                rules.Register(launchData.Commander.PassiveRule);
            }

            return new BattleContext(
                map,
                controller,
                new SeededBattleRandom(battleRandomSeed),
                turns,
                objective,
                energy,
                cards,
                rules);
        }

        public static BattleMap CreateMapForStage(FE.Core.Config.StageConfig stage, BattleMapConfig fallback)
        {
            if (stage != null && ChapterMapCatalog.TryCreateBuiltInMap(stage.MapAssetKey, out BattleMap builtIn))
                return builtIn;
            return fallback != null ? fallback.CreateMap() : new BattleMap(12, 10, isScenarioMap: true);
        }

        public BattleContext CreateContextFromLubanStage(
            int stageId,
            BattleMapConfig mapConfig,
            int battleRandomSeed,
            int? commanderIdOverride = null,
            IReadOnlyList<LubanUnitDeployment> playerDeploymentsOverride = null,
            IReadOnlyList<int> customCardIdsOverride = null,
            int? campaignXpCapOverride = null)
        {
            BattleConfigLoader.EnsureLoaded();

            FE.Core.Config.StageConfig stage = FE.Core.Config.Config.Stage.Get(stageId);
            if (stage == null)
            {
                throw new InvalidOperationException($"Missing Luban StageConfig ID={stageId}.");
            }

            int commanderId = commanderIdOverride.HasValue && commanderIdOverride.Value > 0
                ? commanderIdOverride.Value
                : stage.DefaultCommanderId;

            IReadOnlyList<LubanUnitDeployment> playerDeployments =
                playerDeploymentsOverride != null && playerDeploymentsOverride.Count > 0
                    ? playerDeploymentsOverride
                    : LubanBattleFactory.BuildDefaultPlayerDeployments(stage);

            var deployedIds = new List<int>(playerDeployments.Count);
            for (int i = 0; i < playerDeployments.Count; i++)
            {
                deployedIds.Add(playerDeployments[i].CharacterId);
            }

            int xpCap = campaignXpCapOverride ?? stage.CampaignXpCap;
            IReadOnlyList<int> customCardIds = customCardIdsOverride != null
                ? customCardIdsOverride
                : LubanDeckbuilderService.BuildDefaultCustomDeck(commanderId, deployedIds, xpCap);

            BattleMap map = CreateMapForStage(stage, mapConfig);
            return LubanBattleFactory.CreateBattleContextFromStage(
                stage,
                map,
                battleRandomSeed,
                commanderId,
                playerDeployments,
                customCardIds,
                xpCap);
        }

        private static int ResolveCommanderDeploymentIndex(
            IReadOnlyList<UnitDeploymentData> deployments,
            BattleCommanderPreset preset)
        {
            if (preset == BattleCommanderPreset.DefaultEncounterDeck ||
                deployments == null ||
                deployments.Count == 0)
            {
                return -1;
            }

            WeaponCategory preferredCategory = preset == BattleCommanderPreset.Archer
                ? WeaponCategory.Bow
                : WeaponCategory.Tome;

            for (int i = 0; i < deployments.Count; i++)
            {
                WeaponDefinition weaponDef = deployments[i]?.UnitDefinition?.EquippedWeapon;
                if (weaponDef != null && weaponDef.Category == preferredCategory)
                {
                    return i;
                }
            }

            return 0;
        }

        private static void ValidateBossDeployments(
            BattleEncounterConfig config)
        {
            foreach (UnitDeploymentData deployment in
                     config.PlayerDeployments)
            {
                if (deployment != null && deployment.IsBoss)
                {
                    throw new InvalidOperationException(
                        "Player deployments cannot be marked as bosses.");
                }
            }

            if (config.ObjectiveConfig.Kind !=
                BattleObjectiveKind.DefeatBoss)
            {
                return;
            }

            foreach (UnitDeploymentData deployment in
                     config.EnemyDeployments)
            {
                if (deployment != null && deployment.IsBoss)
                {
                    return;
                }
            }

            throw new InvalidOperationException(
                "DefeatBoss objective requires at least one " +
                "boss enemy deployment.");
        }

        private static BattleUnit CreateUnit(
            UnitId id,
            Faction faction,
            UnitDeploymentData deployment,
            bool isCommander = false)
        {
            UnitDataDefinition definition = deployment?.UnitDefinition;
            if (definition == null)
            {
                throw new InvalidOperationException(
                    $"Deployment {id} has no unit definition.");
            }

            if (definition.UnitClass == null)
            {
                throw new InvalidOperationException(
                    $"Unit {definition.name} has no class assigned.");
            }

            if (definition.EquippedWeapon == null)
            {
                throw new InvalidOperationException(
                    $"Unit {definition.name} has no equipped weapon assigned.");
            }

            UnitClassProfile unitClass =
                definition.UnitClass.CreateProfile();
            WeaponProfile weapon =
                definition.EquippedWeapon.CreateProfile();

            if (!unitClass.CanEquip(weapon.Category))
            {
                throw new InvalidOperationException(
                    $"Unit {definition.name} cannot equip " +
                    $"{weapon.DisplayName} in class {unitClass.DisplayName}.");
            }

            List<InventoryItemEntry> initialInventory =
                definition.CreateInitialInventory(weapon);
            for (int i = 0; i < initialInventory.Count; i++)
            {
                InventoryItemEntry item = initialInventory[i];
                if (item.Kind == BattleItemKind.Weapon &&
                    !unitClass.CanEquip(item.Weapon.Category))
                {
                    throw new InvalidOperationException(
                        $"Unit {definition.name} cannot equip " +
                        $"{item.Weapon.DisplayName} in class {unitClass.DisplayName}.");
                }
            }

            return new BattleUnit(
                id,
                faction,
                definition.DisplayName,
                definition.Level,
                unitClass,
                weapon,
                definition.CreateStats(),
                deployment.ToGridCoord(),
                deployment.IsBoss,
                initialInventory,
                isCommander,
                definition.PersonalPassiveIds,
                definition.EquippedPassiveIds);
        }
    }
}

