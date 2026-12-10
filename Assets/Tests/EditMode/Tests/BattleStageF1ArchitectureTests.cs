using System.Collections.Generic;
using System.Linq;
using FE.Core;
using NUnit.Framework;

namespace FE.Tests
{
    public class BattleStageF1ArchitectureTests
    {
        private static UnitStats MakeStats(
            int maxHp = 20,
            int patk = 6,
            int phyDef = 0,
            int matk = 0,
            int magicDef = 0,
            int speed = 6,
            int dexterity = 10,
            int luck = 4,
            int movement = 4)
        {
            return UnitStats.Create(
                maxHp,
                patk,
                phyDef,
                matk,
                magicDef,
                speed,
                dexterity,
                luck,
                movement: movement,
                minAttackRange: 1,
                maxAttackRange: 1);
        }

        [Test]
        public void DualLayerTerrain_MistOnForest_AddsPhysicalAvoidOnly_AndRewindRestoresOverlay()
        {
            var map = new BattleMap(6, 6);
            var units = new BattleUnitController();
            var forestTile = new GridCoord(2, 2);
            map.SetTerrain(forestTile, TerrainType.Forest);

            var mistCard = CardProfile.CreateComposable(
                "mist_veil",
                "迷雾",
                "为目标地块施加迷雾（物理闪避+30，对魔法无效）。",
                energyCost: 1,
                CardCastMode.CommanderTactic,
                CardTargetKind.Tile,
                CardColor.Yellow,
                new[] { CardEffectAtom.PlaceOverlay(TileOverlayType.Mist, durationTurns: 1) },
                CardAreaShape.Single());

            var hero = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "剑士",
                MakeStats(maxHp: 24, patk: 8, matk: 2, phyDef: 3, magicDef: 2, movement: 4, speed: 6, dexterity: 8, luck: 4),
                forestTile);

            Assert.That(units.AddUnit(hero, map), Is.Not.Null);

            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(1),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(BattleCardRules.Default, new[] { mistCard, mistCard, mistCard, mistCard }));
            var processor = new BattleCommandProcessor(context);

            int basePhysAvoid = hero.GetPanelAvoid(DamageType.Physical, map.GetTerrain(forestTile));
            int baseMagicAvoid = hero.GetPanelAvoid(DamageType.Magical, map.GetTerrain(forestTile));

            CardInstance inst = context.Cards.Hand.First();
            BattleCommandResult result = processor.Execute(
                new PlayCardCommand(inst.InstanceId, CardPlayTarget.ForTile(forestTile)));

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(map.GetBaseTerrainType(forestTile), Is.EqualTo(TerrainType.Forest));
            Assert.That(map.TryGetOverlay(forestTile, out TileOverlayInstance overlay), Is.True);
            Assert.That(overlay.Type, Is.EqualTo(TileOverlayType.Mist));

            TerrainProfile combined = map.GetTerrain(forestTile);
            Assert.That(combined.DisplayName, Is.EqualTo("森林 · 迷雾"));
            Assert.That(combined.PhyDefBonus, Is.EqualTo(1));
            Assert.That(combined.PhysicalAvoidBonus, Is.EqualTo(60));
            Assert.That(combined.MagicalAvoidBonus, Is.EqualTo(30));
            Assert.That(hero.GetPanelAvoid(DamageType.Physical, combined), Is.EqualTo(basePhysAvoid + 30));
            Assert.That(hero.GetPanelAvoid(DamageType.Magical, combined), Is.EqualTo(baseMagicAvoid));

            Assert.That(processor.TryRewindToBefore(0), Is.True);
            Assert.That(map.TryGetOverlay(forestTile, out _), Is.False);
            Assert.That(map.GetBaseTerrainType(forestTile), Is.EqualTo(TerrainType.Forest));
        }

        [Test]
        public void DualLayerTerrain_OverlayReplacement_PreservesBaseForest_AndTicksDownOnPlayerTurn()
        {
            var map = new BattleMap(5, 5);
            var units = new BattleUnitController();
            units.AddUnit(new BattleUnit(new UnitId(1), Faction.Player, "P", MakeStats(), new GridCoord(0, 0)), map);
            units.AddUnit(new BattleUnit(new UnitId(2), Faction.Enemy, "E", MakeStats(), new GridCoord(4, 4)), map);
            var grid = new GridCoord(1, 1);
            map.SetTerrain(grid, TerrainType.Forest);
            map.SetOverlay(grid, TileOverlayType.EmpowermentArray, Faction.Player, durationTurns: 2);
            map.SetOverlay(grid, TileOverlayType.Mist, Faction.Player, durationTurns: 1);

            Assert.That(map.GetBaseTerrainType(grid), Is.EqualTo(TerrainType.Forest));
            Assert.That(map.TryGetOverlay(grid, out TileOverlayInstance overlay), Is.True);
            Assert.That(overlay.Type, Is.EqualTo(TileOverlayType.Mist));

            var context = new BattleContext(map, units, new SeededBattleRandom(2), new BattleTurnController(units));
            var processor = new BattleCommandProcessor(context);

            // End Player Phase -> Enemy Phase -> End Enemy Phase -> Player Phase (ticks overlay down).
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);
            BattleCommandResult nextTurn = processor.Execute(new EndPhaseCommand());
            Assert.That(nextTurn.IsSuccess, Is.True);
            Assert.That(nextTurn.PhaseTransition.Value.RevertedTerrainGrids, Has.Member(grid));
            Assert.That(map.TryGetOverlay(grid, out _), Is.False);
            Assert.That(map.GetBaseTerrainType(grid), Is.EqualTo(TerrainType.Forest));
        }

        [Test]
        public void UnifiedStatus_NegativeMovementAndRoot_ClampMovementToZero_AndRewindRestores()
        {
            var map = new BattleMap(5, 5);
            var units = new BattleUnitController();
            var hero = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "游侠",
                MakeStats(maxHp: 20, patk: 6, movement: 4),
                new GridCoord(1, 1));
            units.AddUnit(hero, map);

            var slowCard = CardProfile.CreateComposable(
                "bog_slow",
                "泥沼减移动",
                "移动力 -1。",
                0,
                CardCastMode.CommanderTactic,
                CardTargetKind.AllyUnit,
                CardColor.Neutral,
                new[] { CardEffectAtom.ApplyStatus(UnitStatusType.MovementDelta, -1, durationTurns: 1) });

            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(3),
                new BattleTurnController(units),
                cards: new BattleCardController(BattleCardRules.Default, new[] { slowCard, slowCard, slowCard, slowCard }));
            var processor = new BattleCommandProcessor(context);

            Assert.That(hero.Movement, Is.EqualTo(4));
            Assert.That(processor.Execute(new PlayCardCommand(context.Cards.Hand[0].InstanceId, CardPlayTarget.ForUnit(hero.Id))).IsSuccess, Is.True);
            Assert.That(hero.Movement, Is.EqualTo(3));

            hero.AddStatus(new UnitStatusInstance(UnitStatusType.Rooted, 1, 2, StatusScope.MultiTurn, StatusStackMode.RefreshDuration));
            Assert.That(hero.IsRooted, Is.True);
            Assert.That(hero.Movement, Is.EqualTo(0));

            Assert.That(processor.TryRewindToBefore(0), Is.True);
            Assert.That(hero.IsRooted, Is.False);
            Assert.That(hero.Movement, Is.EqualTo(4));
        }

        [Test]
        public void UnifiedStatus_NextStrikeBonus_BoostsFirstStrikeOnly_NotFollowUp()
        {
            var map = new BattleMap(5, 5);
            var units = new BattleUnitController();
            var fastClass = new UnitClassProfile("Fast", WeaponCategory.Sword, 5);
            var sword = new WeaponProfile("IronSword", WeaponCategory.Sword, DamageType.Physical, 4, 100, 0, 1, 1);

            var hero = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "快剑手",
                1,
                fastClass,
                sword,
                MakeStats(maxHp: 24, patk: 6, phyDef: 4, movement: 5, speed: 12, dexterity: 20, luck: 5),
                new GridCoord(1, 1));
            var enemy = new BattleUnit(
                new UnitId(2),
                Faction.Enemy,
                "重甲",
                1,
                fastClass,
                sword,
                MakeStats(maxHp: 30, patk: 4, phyDef: 5, movement: 3, speed: 5, dexterity: 5, luck: 30),
                new GridCoord(2, 1));

            units.AddUnit(hero, map);
            units.AddUnit(enemy, map);

            var buffCard = CardProfile.CreateComposable(
                "strike_plus_6",
                "重斩蓄力",
                "下次攻击第一击伤害 +6。",
                energyCost: 1,
                CardCastMode.CommanderTactic,
                CardTargetKind.AllyUnit,
                CardColor.Red,
                new[]
                {
                    CardEffectAtom.ApplyStatus(
                        UnitStatusType.NextStrikeDamageBonus,
                        6,
                        durationTurns: 1,
                        scope: StatusScope.NextStrike,
                        stackMode: StatusStackMode.Additive)
                });

            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(4),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(BattleCardRules.Default, new[] { buffCard, buffCard, buffCard, buffCard }));
            var processor = new BattleCommandProcessor(context);

            Assert.That(processor.Execute(new PlayCardCommand(context.Cards.Hand[0].InstanceId, CardPlayTarget.ForUnit(hero.Id))).IsSuccess, Is.True);

            // Base damage = (6 + 4) - 5 = 5. First strike = 5 + 6 = 11. Follow-up = 5. Total = 16.
            Assert.That(CombatForecastQuery.TryCalculate(context, hero, enemy, hero.CurGrid, out CombatForecastResult forecast), Is.True);
            Assert.That(forecast.AttackerForecast.AttackCount, Is.EqualTo(2));
            Assert.That(forecast.AttackerForecast.Damage, Is.EqualTo(5));
            Assert.That(forecast.AttackerForecast.FirstStrikeDamage, Is.EqualTo(11));
            Assert.That(forecast.TotalAttackerRawDamage, Is.EqualTo(16));
            Assert.That(forecast.DefenderForecast.ProjectedHp, Is.EqualTo(14));

            BattleCommandResult attack = processor.Execute(new MoveAndAttackCommand(hero.Id, enemy.Id, hero.CurGrid));
            Assert.That(attack.IsSuccess, Is.True);
            Assert.That(hero.GetNextStrikeDamageBonus(), Is.EqualTo(0));
            Assert.That(enemy.CurHP, Is.EqualTo(14));
        }

        [Test]
        public void UnifiedStatus_AttackSpeedBonus_GrantsFollowUpAcrossCombat()
        {
            var map = new BattleMap(5, 5);
            var units = new BattleUnitController();
            var cls = new UnitClassProfile("Infantry", WeaponCategory.Sword, 4);
            var sword = new WeaponProfile("Sword", WeaponCategory.Sword, DamageType.Physical, 4, 100, 0, 1, 1);

            var hero = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "友军",
                1,
                cls,
                sword,
                MakeStats(maxHp: 22, patk: 6, movement: 4, speed: 6, dexterity: 20),
                new GridCoord(1, 1));
            var enemy = new BattleUnit(
                new UnitId(2),
                Faction.Enemy,
                "敌军",
                1,
                cls,
                sword,
                MakeStats(maxHp: 24, patk: 4, phyDef: 3, movement: 4, speed: 6, dexterity: 5),
                new GridCoord(2, 1));

            units.AddUnit(hero, map);
            units.AddUnit(enemy, map);

            var context = new BattleContext(map, units, new SeededBattleRandom(5), new BattleTurnController(units));

            Assert.That(CombatForecastQuery.TryCalculate(context, hero, enemy, hero.CurGrid, out CombatForecastResult before), Is.True);
            Assert.That(before.AttackerForecast.AttackCount, Is.EqualTo(1));

            hero.AddStatus(new UnitStatusInstance(UnitStatusType.AttackSpeedBonus, 4, remainingTurns: 1, StatusScope.FullTurn));
            Assert.That(hero.AttackSpeed, Is.EqualTo(10));

            Assert.That(CombatForecastQuery.TryCalculate(context, hero, enemy, hero.CurGrid, out CombatForecastResult after), Is.True);
            Assert.That(after.AttackerForecast.AttackCount, Is.EqualTo(2));
        }

        [Test]
        public void UnifiedStatus_PercentMaxHpDot_DealsTwentyPercentAtTurnStart()
        {
            var map = new BattleMap(5, 5);
            var units = new BattleUnitController();
            var hero = new BattleUnit(new UnitId(1), Faction.Player, "P", MakeStats(maxHp: 20), new GridCoord(0, 0));
            var enemy = new BattleUnit(new UnitId(2), Faction.Enemy, "E", MakeStats(maxHp: 30), new GridCoord(4, 4));
            units.AddUnit(hero, map);
            units.AddUnit(enemy, map);

            enemy.AddStatus(new UnitStatusInstance(UnitStatusType.PercentMaxHpDot, 20, remainingTurns: 2, StatusScope.MultiTurn));
            var context = new BattleContext(map, units, new SeededBattleRandom(6), new BattleTurnController(units));
            var processor = new BattleCommandProcessor(context);

            BattleCommandResult transition = processor.Execute(new EndPhaseCommand());
            Assert.That(transition.IsSuccess, Is.True);
            Assert.That(enemy.CurHP, Is.EqualTo(24)); // 30 - 20% (6) = 24
            Assert.That(transition.PhaseTransition.Value.TurnStartStatusEvents.Count, Is.EqualTo(1));
            Assert.That(transition.PhaseTransition.Value.TurnStartStatusEvents[0].DamageDealt, Is.EqualTo(6));
        }

        [Test]
        public void AreaShape_SelfCenteredDiamondRadius2_HitsThirteenTiles_AndMultiTargetCardPlayResult()
        {
            var map = new BattleMap(9, 9);
            var units = new BattleUnitController();
            var mageClass = new UnitClassProfile("Mage", WeaponCategory.Tome, 4);
            var tome = new WeaponProfile("Tome", WeaponCategory.Tome, DamageType.Magical, 4, 90, 0, 1, 2);
            var casterOrigin = new GridCoord(4, 4);

            var mage = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "法师",
                1,
                mageClass,
                tome,
                MakeStats(maxHp: 20, patk: 2, matk: 8, magicDef: 4, movement: 4),
                casterOrigin);
            var enemy1 = new BattleUnit(new UnitId(2), Faction.Enemy, "E1", MakeStats(maxHp: 20, magicDef: 2), new GridCoord(4, 6)); // dist 2
            var enemy2 = new BattleUnit(new UnitId(3), Faction.Enemy, "E2", MakeStats(maxHp: 20, magicDef: 3), new GridCoord(5, 5)); // dist 2
            var outOfRange = new BattleUnit(new UnitId(4), Faction.Enemy, "E3", MakeStats(maxHp: 20, magicDef: 2), new GridCoord(4, 7)); // dist 3

            units.AddUnit(mage, map);
            units.AddUnit(enemy1, map);
            units.AddUnit(enemy2, map);
            units.AddUnit(outOfRange, map);

            var arcaneStorm = CardProfile.CreateComposable(
                "arcane_storm",
                "奥术风暴",
                "自身周围13格法术风暴。",
                energyCost: 2,
                CardCastMode.UnitSkill,
                CardTargetKind.Self,
                CardColor.Purple,
                new[] { CardEffectAtom.MagicalDamage(4) },
                CardAreaShape.SelfDiamond(2),
                role: CardRole.Signature,
                casterRequirement: CasterWeaponRequirement.Tome);

            List<GridCoord> stormTiles = arcaneStorm.AreaShape.ResolveAffectedGrids(map, casterOrigin);
            Assert.That(stormTiles.Count, Is.EqualTo(12)); // radius-2 diamond excluding caster center = 12 surrounding tiles (13 total footprint)
            Assert.That(stormTiles, Has.Member(new GridCoord(4, 6)));
            Assert.That(stormTiles, Has.Member(new GridCoord(5, 5)));
            Assert.That(stormTiles, Has.No.Member(casterOrigin));

            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(7),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(BattleCardRules.Default, new[] { arcaneStorm, arcaneStorm, arcaneStorm, arcaneStorm }));
            var processor = new BattleCommandProcessor(context);

            BattleCommandResult result = processor.Execute(
                new PlayCardCommand(context.Cards.Hand[0].InstanceId, CardPlayTarget.ForSelf(mage.Id)));

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.CardPlayResult.Value.UnitHits.Count, Is.EqualTo(2));
            Assert.That(enemy1.CurHP, Is.EqualTo(10)); // 20 - (8 + 4 - 2) = 10
            Assert.That(enemy2.CurHP, Is.EqualTo(11)); // 20 - (8 + 4 - 3) = 11
            Assert.That(outOfRange.CurHP, Is.EqualTo(20));
        }

        [Test]
        public void AreaShape_Directional1x3Volley_RotatesFourDirections_AndAppliesFlyingEffectiveness()
        {
            var map = new BattleMap(9, 9);
            var units = new BattleUnitController();
            var archerClass = new UnitClassProfile("Archer", WeaponCategory.Bow, 4);
            var bow = new WeaponProfile("Bow", WeaponCategory.Bow, DamageType.Physical, 4, 90, 5, 2, 2);
            var origin = new GridCoord(4, 4);

            var archer = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "猎手",
                1,
                archerClass,
                bow,
                MakeStats(maxHp: 22, patk: 8, movement: 4),
                origin);

            var flyerClass = new UnitClassProfile("Pegasus", WeaponCategory.Lance, 5, MovementType.Flying);
            var lance = new WeaponProfile("Lance", WeaponCategory.Lance, DamageType.Physical, 4, 80, 0, 1, 1);
            var northFlyer = new BattleUnit(
                new UnitId(2),
                Faction.Enemy,
                "天马",
                1,
                flyerClass,
                lance,
                MakeStats(maxHp: 40, patk: 5, phyDef: 5, movement: 5),
                new GridCoord(5, 6)); // (-(-1), 2)? Wait: for North, East (2, -1) -> North (1, 2) => (5, 6)!
            var footEnemy = new BattleUnit(
                new UnitId(3),
                Faction.Enemy,
                "步兵",
                MakeStats(maxHp: 30, patk: 5, phyDef: 5, movement: 3),
                new GridCoord(4, 6)); // North (0, 2) => (4, 6)

            units.AddUnit(archer, map);
            units.AddUnit(northFlyer, map);
            units.AddUnit(footEnemy, map);

            var volley = CardProfile.CreateComposable(
                "volley",
                "一齐射击",
                "1x3 齐射，飞行特攻。",
                energyCost: 2,
                CardCastMode.UnitSkill,
                CardTargetKind.Direction,
                CardColor.Green,
                new[] { CardEffectAtom.PhysicalDamage(4, MovementType.Flying, effectivenessMultiplier: 3) },
                CardAreaShape.Volley1x3(),
                role: CardRole.Signature,
                casterRequirement: CasterWeaponRequirement.Bow);

            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(8),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(BattleCardRules.Default, new[] { volley, volley, volley, volley }));

            List<CardinalDirection> validDirs = CardTargetQuery.GetValidDirections(context, volley, archer.Id);
            Assert.That(validDirs, Is.EqualTo(new[] { CardinalDirection.North }));

            var processor = new BattleCommandProcessor(context);
            BattleCommandResult result = processor.Execute(
                new PlayCardCommand(context.Cards.Hand[0].InstanceId, CardPlayTarget.ForDirection(CardinalDirection.North, archer.Id)));

            Assert.That(result.IsSuccess, Is.True);
            // Flyer: (8 + 4) * 3 - 5 = 31 damage => 40 - 31 = 9 HP.
            Assert.That(northFlyer.CurHP, Is.EqualTo(9));
            // Foot: (8 + 4) - 5 = 7 damage => 30 - 7 = 23 HP.
            Assert.That(footEnemy.CurHP, Is.EqualTo(23));
        }

        [Test]
        public void AreaShape_Directional3x3Hammer_SupportsAnchorOverrideForFutureBulletRelocation()
        {
            var map = new BattleMap(9, 9);
            CardAreaShape hammer = CardAreaShape.Hammer3x3();

            // Standard melee east swing from (2,4): covers x=3..5, y=3..5 (9 tiles).
            List<GridCoord> meleeEast = hammer.ResolveAffectedGrids(map, new GridCoord(2, 4), CardinalDirection.East);
            Assert.That(meleeEast.Count, Is.EqualTo(9));
            Assert.That(meleeEast, Has.Member(new GridCoord(3, 4)));
            Assert.That(meleeEast, Has.Member(new GridCoord(5, 5)));

            // Pistol bullet impact anchor at (6,4): centers 3x3 directly around (6,4) -> x=5..7, y=3..5.
            List<GridCoord> bulletImpact = hammer.ResolveAffectedGrids(
                map,
                new GridCoord(2, 4),
                CardinalDirection.East,
                anchorOverride: new GridCoord(6, 4));
            Assert.That(bulletImpact.Count, Is.EqualTo(9));
            Assert.That(bulletImpact, Has.Member(new GridCoord(6, 4)));
            Assert.That(bulletImpact, Has.Member(new GridCoord(5, 3)));
            Assert.That(bulletImpact, Has.Member(new GridCoord(7, 5)));
        }

        [Test]
        public void TrapOverlay_HiddenToMovement_InterruptsEnemyMidPath_AppliesRootAndDot_AndRewindRestores()
        {
            var map = new BattleMap(7, 7);
            var units = new BattleUnitController();
            var hero = new BattleUnit(new UnitId(1), Faction.Player, "猎手", MakeStats(maxHp: 22, movement: 4), new GridCoord(0, 0));
            var enemy = new BattleUnit(new UnitId(2), Faction.Enemy, "敌骑", MakeStats(maxHp: 25, movement: 5), new GridCoord(1, 3));
            units.AddUnit(hero, map);
            units.AddUnit(enemy, map);

            var trapCard = CardProfile.CreateComposable(
                "snare_trap",
                "捕兽陷阱",
                "在5格内无人地格设置陷阱。",
                energyCost: 1,
                CardCastMode.CommanderTactic,
                CardTargetKind.Tile,
                CardColor.Green,
                new[] { CardEffectAtom.PlaceOverlay(TileOverlayType.Trap, durationTurns: 0, power: 2, secondaryPower: 20) },
                CardAreaShape.UnoccupiedTile(),
                tags: CardTags.Trap,
                minRange: 1,
                maxRange: 5);

            var trapGrid = new GridCoord(3, 3);
            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(9),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(BattleCardRules.Default, new[] { trapCard, trapCard, trapCard, trapCard }));
            var processor = new BattleCommandProcessor(context);

            // Hero at (0,0) -> (3,3) is Manhattan distance 6 (outside base range 5), so (3,3) is initially invalid.
            Assert.That(CardTargetQuery.IsValidTarget(context, trapCard, CardPlayTarget.ForTile(trapGrid), out _), Is.False);

            // Hero moves closer to (1,1) -> (3,3) is Manhattan distance 4 (within range 5).
            Assert.That(processor.Execute(new MoveAndWaitCommand(hero.Id, new GridCoord(1, 1))).IsSuccess, Is.True);
            Assert.That(processor.Execute(new PlayCardCommand(context.Cards.Hand[0].InstanceId, CardPlayTarget.ForTile(trapGrid))).IsSuccess, Is.True);

            // End player turn -> Enemy tries to move from (1,3) to (5,3), passing through (3,3).
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);
            BattleCommandResult enemyMove = processor.Execute(new MoveAndWaitCommand(enemy.Id, new GridCoord(5, 3)));

            Assert.That(enemyMove.IsSuccess, Is.True);
            Assert.That(enemyMove.TrapTrigger.HasValue, Is.True);
            Assert.That(enemyMove.TrapTrigger.Value.TrapGrid, Is.EqualTo(trapGrid));
            Assert.That(enemy.CurGrid, Is.EqualTo(trapGrid));
            Assert.That(enemy.IsRooted, Is.True);
            Assert.That(enemy.Movement, Is.EqualTo(0));
            Assert.That(map.TryGetOverlay(trapGrid, out _), Is.False);

            // Rewind before enemy stepped on trap restores trap & removes Rooted.
            int lastHistoryIndex = processor.History.Count - 1;
            Assert.That(processor.TryRewindToBefore(lastHistoryIndex), Is.True);
            Assert.That(enemy.CurGrid, Is.EqualTo(new GridCoord(1, 3)));
            Assert.That(enemy.IsRooted, Is.False);
            Assert.That(map.TryGetOverlay(trapGrid, out TileOverlayInstance restoredTrap), Is.True);
            Assert.That(restoredTrap.Type, Is.EqualTo(TileOverlayType.Trap));
        }

        [Test]
        public void CardLifecycle_ExhaustPile_MoraleDraw_AndWeaknessCannotVoluntarilyDiscard()
        {
            var map = new BattleMap(5, 5);
            var units = new BattleUnitController();
            var hero = new BattleUnit(new UnitId(1), Faction.Player, "战士", MakeStats(maxHp: 24, patk: 8, movement: 4), new GridCoord(1, 1));
            var enemy = new BattleUnit(new UnitId(2), Faction.Enemy, "敌兵", MakeStats(maxHp: 24, patk: 4, movement: 3), new GridCoord(2, 1));
            units.AddUnit(hero, map);
            units.AddUnit(enemy, map);

            var exhaustCard = CardProfile.CreateComposable(
                "one_shot",
                "一次性战术",
                "消耗。",
                energyCost: 1,
                CardCastMode.CommanderTactic,
                CardTargetKind.AllyUnit,
                CardColor.Red,
                new[] { CardEffectAtom.ApplyStatus(UnitStatusType.Shield, 4) },
                exhaustsOnPlay: true);
            var weaknessCard = CardProfile.CreateComposable(
                "mana_shortage",
                "法力短缺",
                "无法主动丢弃。",
                energyCost: 2,
                CardCastMode.CommanderTactic,
                CardTargetKind.Self,
                CardColor.Neutral,
                new[] { CardEffectAtom.ClearSelf() },
                role: CardRole.Weakness);

            var deck = new List<CardProfile>
            {
                exhaustCard,
                weaknessCard,
                exhaustCard,
                weaknessCard,
                exhaustCard,
                weaknessCard
            };

            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(10),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(BattleCardRules.MoraleDefault, deck));
            var processor = new BattleCommandProcessor(context);

            // Weakness in hand cannot be voluntarily discarded.
            CardInstance weaknessInst = context.Cards.Hand.First(c => c.Profile.Role == CardRole.Weakness);
            Assert.That(context.Cards.TryDiscardFromHand(weaknessInst.InstanceId, out _), Is.False);
            Assert.That(context.Cards.Hand, Has.Member(weaknessInst));

            // Playing exhaust card sends it to ExhaustPile instead of DiscardPile.
            CardInstance exhaustInst = context.Cards.Hand.First(c => c.Profile.CardId == "one_shot");
            Assert.That(processor.Execute(new PlayCardCommand(exhaustInst.InstanceId, CardPlayTarget.ForUnit(hero.Id))).IsSuccess, Is.True);
            Assert.That(context.Cards.ExhaustPile, Has.Member(exhaustInst));
            Assert.That(context.Cards.DiscardPile.Count, Is.EqualTo(0));

            // Combat triggers Morale -> next turn draws 1 base + 1 morale = 2 cards!
            Assert.That(processor.Execute(new MoveAndAttackCommand(hero.Id, enemy.Id, hero.CurGrid)).IsSuccess, Is.True);
            Assert.That(context.Cards.MoraleEarnedThisTurn, Is.True);

            int handBeforeTurnEnd = context.Cards.Hand.Count;
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True); // Enemy phase
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True); // Player turn 2
            Assert.That(context.Cards.Hand.Count, Is.EqualTo(handBeforeTurnEnd + 2));
        }

        private sealed class ArcherTrapRangePassive : BattleRuleModifierBase
        {
            public override int ModifyCardMaxRange(BattleContext context, CardProfile card, int currentMaxRange)
            {
                return (card.Tags & CardTags.Trap) != 0 ? currentMaxRange + 1 : currentMaxRange;
            }
        }

        private sealed class MageFirstPurpleDiscountPassive : BattleRuleModifierBase
        {
            private int lastDiscountedTurn = -1;

            public override int ModifyCardCost(BattleContext context, CardProfile card, int currentCost)
            {
                if (card.Color == CardColor.Purple &&
                    card.CastMode == CardCastMode.UnitSkill &&
                    context != null &&
                    lastDiscountedTurn != context.Turns.TurnNumber)
                {
                    return currentCost - 1;
                }

                return currentCost;
            }

            public void NotifyPlayed(BattleContext context, CardProfile card)
            {
                if (card.Color == CardColor.Purple && card.CastMode == CardCastMode.UnitSkill)
                {
                    lastDiscountedTurn = context.Turns.TurnNumber;
                }
            }
        }

        [Test]
        public void RulePipeline_CommanderCostAndRangeModifiers_InHandWeaknessLock_AndRevelationOnDraw()
        {
            var map = new BattleMap(7, 7);
            var units = new BattleUnitController();
            var mageClass = new UnitClassProfile("Mage", WeaponCategory.Tome, 4);
            var tome = new WeaponProfile("Tome", WeaponCategory.Tome, DamageType.Magical, 4, 90, 0, 1, 2);

            var mage = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "法师",
                1,
                mageClass,
                tome,
                MakeStats(maxHp: 20, matk: 8, movement: 4),
                new GridCoord(1, 1));
            var enemy = new BattleUnit(
                new UnitId(2),
                Faction.Enemy,
                "敌人",
                MakeStats(maxHp: 24, magicDef: 2),
                new GridCoord(1, 3));
            units.AddUnit(mage, map);
            units.AddUnit(enemy, map);

            var trapCard = CardProfile.CreateComposable(
                "trap",
                "捕兽陷阱",
                "陷阱。",
                1,
                CardCastMode.CommanderTactic,
                CardTargetKind.Tile,
                CardColor.Green,
                new[] { CardEffectAtom.PlaceOverlay(TileOverlayType.Trap) },
                CardAreaShape.UnoccupiedTile(),
                tags: CardTags.Trap,
                minRange: 1,
                maxRange: 5);

            var purpleSkill = CardProfile.CreateComposable(
                "purple_bolt",
                "紫晶射线",
                "紫色单位技。",
                energyCost: 2,
                CardCastMode.UnitSkill,
                CardTargetKind.EnemyUnit,
                CardColor.Purple,
                new[] { CardEffectAtom.MagicalDamage(4) },
                minRange: 1,
                maxRange: 3);

            var manaShortage = CardProfile.CreateComposable(
                "mana_shortage",
                "法力短缺",
                "在手时无法打出紫色单位技。",
                energyCost: 2,
                CardCastMode.CommanderTactic,
                CardTargetKind.Self,
                CardColor.Neutral,
                new[] { CardEffectAtom.ClearSelf() },
                role: CardRole.Weakness,
                blocksHandColor: CardColor.Purple,
                blocksHandCastMode: CardCastMode.UnitSkill);

            var bogRevelation = CardProfile.CreateComposable(
                "bogged_down",
                "陷入泥潭",
                "抽到时全体友军移动力 -1。",
                energyCost: 0,
                CardCastMode.CommanderTactic,
                CardTargetKind.Self,
                CardColor.Neutral,
                new[] { CardEffectAtom.ApplyStatus(UnitStatusType.MovementDelta, -1, durationTurns: 1, targetAllAllies: true) },
                role: CardRole.Weakness,
                tags: CardTags.Revelation,
                triggerOnDraw: true);

            var pipeline = new BattleRulePipeline();
            pipeline.Register(new ArcherTrapRangePassive());
            pipeline.Register(new MageFirstPurpleDiscountPassive());

            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(11),
                new BattleTurnController(units),
                energy: new BattleEnergyState(new BattleEnergyRules(startingEnergy: 3, maxEnergy: 6, combatGain: 1, killBonusGain: 1, turnStartEnergy: 0)),
                cards: new BattleCardController(
                    new BattleCardRules(openingHandSize: 0, turnStartDrawCount: 1, maxHandSize: 6, discardHandAtTurnEnd: false),
                    new[] { purpleSkill, manaShortage, bogRevelation, trapCard }),
                rules: pipeline);

            // Passive 1: Trap card gets +1 range (from 5 to 6).
            Assert.That(pipeline.GetEffectiveMaxRange(context, trapCard), Is.EqualTo(6));
            // Passive 2: Purple UnitSkill gets -1 cost (from 2 to 1).
            Assert.That(pipeline.GetEffectiveEnergyCost(context, purpleSkill), Is.EqualTo(1));

            // Draw all 4 cards deterministically so drawEvents captures Revelation regardless of shuffle order.
            var drawEvents = new List<CardDrawTriggerEvent>();
            context.Cards.Draw(4, context.BattleRandom, context, drawEvents);

            // Revelation (陷入泥潭) should have auto-triggered (-1 move to mage) and moved directly to discard.
            Assert.That(drawEvents.Any(e => e.CardId == "bogged_down" && e.AutoDiscarded), Is.True);
            Assert.That(mage.Movement, Is.EqualTo(3));
            Assert.That(context.Cards.DiscardPile.Any(c => c.Profile.CardId == "bogged_down"), Is.True);

            // In-hand weakness (法力短缺) blocks playing purple UnitSkill until cleared for 2 Energy.
            CardInstance purpleInst = context.Cards.Hand.First(c => c.Profile.CardId == "purple_bolt");
            CardInstance shortageInst = context.Cards.Hand.First(c => c.Profile.CardId == "mana_shortage");
            var processor = new BattleCommandProcessor(context);

            BattleCommandResult blocked = processor.Execute(
                new PlayCardCommand(purpleInst.InstanceId, CardPlayTarget.ForUnit(enemy.Id, mage.Id)));
            Assert.That(blocked.IsSuccess, Is.False);

            // Pay 2 Energy to clear 法力短缺 -> now 1 Energy remains, discounted 紫晶射线 (cost 1) can be played!
            Assert.That(processor.Execute(new PlayCardCommand(shortageInst.InstanceId, CardPlayTarget.ForSelf())).IsSuccess, Is.True);
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(1));

            BattleCommandResult unblocked = processor.Execute(
                new PlayCardCommand(purpleInst.InstanceId, CardPlayTarget.ForUnit(enemy.Id, mage.Id)));
            Assert.That(unblocked.IsSuccess, Is.True);
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(0));
        }

        [Test]
        public void DeckValidationService_EnforcesColorXpBudgetCopies_AndAppendsSignatureWeaknessAndAllyCards()
        {
            CardProfile MakeCard(string id, CardColor color, int xp, int maxCopies = 2) =>
                CardProfile.CreateComposable(
                    id,
                    id,
                    id,
                    1,
                    CardCastMode.CommanderTactic,
                    CardTargetKind.AllyUnit,
                    color,
                    new[] { CardEffectAtom.ApplyStatus(UnitStatusType.Shield, 2) },
                    xpLevel: xp,
                    maxCopies: maxCopies);

            var sig = CardProfile.CreateComposable("sig", "Sig", "Sig", 1, CardCastMode.UnitSkill, CardTargetKind.Self, CardColor.Green, new[] { CardEffectAtom.ClearSelf() }, role: CardRole.Signature);
            var weak = CardProfile.CreateComposable("weak", "Weak", "Weak", 0, CardCastMode.CommanderTactic, CardTargetKind.Self, CardColor.Neutral, new[] { CardEffectAtom.ClearSelf() }, role: CardRole.Weakness);
            var allyCard = CardProfile.CreateComposable("ally", "Ally", "Ally", 1, CardCastMode.CommanderTactic, CardTargetKind.AllyUnit, CardColor.Blue, new[] { CardEffectAtom.ApplyStatus(UnitStatusType.Shield, 5) }, role: CardRole.AllySynergy);

            var archerCommander = new CommanderProfile(
                "archer_cmd",
                "猎手",
                new[] { new ColorXpAllowance(CardColor.Green, 3), new ColorXpAllowance(CardColor.Red, 2) },
                customCardCount: 3,
                xpBudget: 4,
                sig,
                weak);

            CardProfile g0 = MakeCard("g0", CardColor.Green, 0);
            CardProfile r2 = MakeCard("r2", CardColor.Red, 2, maxCopies: 1);
            CardProfile r3 = MakeCard("r3", CardColor.Red, 3);
            CardProfile p1 = MakeCard("p1", CardColor.Purple, 1);

            // Valid: Green 0 + Green 0 + Red 2 = 2 XP <= 4 budget, valid colors & copies; plus sig + weak + ally = 6 cards.
            DeckValidationResult valid = DeckValidationService.Validate(
                archerCommander,
                new[] { g0, g0, r2 },
                new[] { allyCard });
            Assert.That(valid.IsValid, Is.True);
            Assert.That(valid.UsedXp, Is.EqualTo(2));
            Assert.That(valid.FinalDeck.Count, Is.EqualTo(6));

            // Invalid: Purple card + Red Lv3 exceeds max Lv2 + duplicate maxCopies=1 card.
            DeckValidationResult invalid = DeckValidationService.Validate(
                archerCommander,
                new[] { r2, r2, p1, r3 });
            Assert.That(invalid.IsValid, Is.False);
            Assert.That(invalid.Errors.Count, Is.GreaterThanOrEqualTo(4));
        }
    }
}
