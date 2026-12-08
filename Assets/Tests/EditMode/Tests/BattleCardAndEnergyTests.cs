using System.Collections.Generic;
using System.Linq;
using FE.Core;
using FE.Presentation;
using NUnit.Framework;

namespace FE.Tests
{
    public class BattleCardAndEnergyTests
    {
        [Test]
        public void OpeningHand_DrawsFourDeterministically_WithTwoStartingEnergy()
        {
            List<CardProfile> deck = CreateStandardDeck(8);

            BattleContext contextA = CreateContext(deck, seed: 42, out _, out _, out _);
            BattleContext contextB = CreateContext(deck, seed: 42, out _, out _, out _);

            Assert.That(contextA.Energy.CurrentEnergy, Is.EqualTo(2));
            Assert.That(contextA.Energy.MaxEnergy, Is.EqualTo(6));
            Assert.That(contextA.Cards.Hand.Count, Is.EqualTo(4));
            Assert.That(contextA.Cards.DrawPile.Count, Is.EqualTo(4));
            Assert.That(contextA.Cards.DiscardPile.Count, Is.EqualTo(0));
            Assert.That(
                contextA.Cards.Hand.Select(card => card.InstanceId.Value),
                Is.EqualTo(contextB.Cards.Hand.Select(card => card.InstanceId.Value)));
        }

        [Test]
        public void TurnTransition_DrawsTwoUpToCap_KeepsHand_ReshufflesDiscard_NoPassiveEnergy()
        {
            var deck = new List<CardProfile>
            {
                DefaultBattleCardCatalog.CreateEmpowermentArrayCard(),
                DefaultBattleCardCatalog.CreateEmpowermentArrayCard(),
                DefaultBattleCardCatalog.CreateEmpowermentArrayCard(),
                DefaultBattleCardCatalog.CreateSwiftOrderCard(),
                DefaultBattleCardCatalog.CreateArcaneBoltCard(),
                DefaultBattleCardCatalog.CreateIronShieldCard()
            };

            BattleContext context = CreateContext(
                deck,
                seed: 7,
                out BattleUnit player,
                out _,
                out BattleUnit enemy);
            var processor = new BattleCommandProcessor(context);

            // Play one 1-cost card so discard pile has 1 card and energy drops from 2 to 1.
            CardInstance cardToPlay = context.Cards.Hand.First(
                card => card.Profile.CardId == "empowerment_array");
            BattleCommandResult playResult = processor.Execute(
                new PlayCardCommand(
                    cardToPlay.InstanceId,
                    CardPlayTarget.ForTile(new GridCoord(0, 0))));
            Assert.That(playResult.IsSuccess, Is.True);
            Assert.That(context.Cards.Hand.Count, Is.EqualTo(3));
            Assert.That(context.Cards.DiscardPile.Count, Is.EqualTo(1));
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(1));

            // Advance Player -> Enemy -> Player (Turn 2).
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);
            Assert.That(context.Cards.Hand.Count, Is.EqualTo(3));
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);

            // 2 cards remained in draw pile, both drawn -> Hand = 5, Energy still 1 (no passive turn-start energy).
            Assert.That(context.Turns.TurnNumber, Is.EqualTo(2));
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(1));
            Assert.That(context.Cards.Hand.Count, Is.EqualTo(5));
            Assert.That(context.Cards.DrawPile.Count, Is.EqualTo(0));

            // Advance Turn 2 -> Turn 3: only 1 card left in discard, reshuffled and drawn up to cap 6.
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);
            Assert.That(context.Cards.Hand.Count, Is.EqualTo(6));
            Assert.That(context.Cards.DrawPile.Count, Is.EqualTo(0));
            Assert.That(context.Cards.DiscardPile.Count, Is.EqualTo(0));

            // Ensure unit references stay valid without unused warnings.
            Assert.That(player.IsDead, Is.False);
            Assert.That(enemy.IsDead, Is.False);
        }

        [Test]
        public void CombatAndKill_GrantEnergyUpToCap_AndRewindRestoresEnergy()
        {
            BattleContext context = CreateContext(
                CreateStandardDeck(4),
                seed: 11,
                out BattleUnit player,
                out BattleUnit allyMage,
                out BattleUnit enemy,
                playerAttack: 15,
                enemyHp: 10);
            var processor = new BattleCommandProcessor(context);

            // Spend 1 energy first -> 1 left.
            CardInstance swiftCard = context.Cards.Hand.First(
                card => card.Profile.CardId == "swift_order");
            Assert.That(
                processor.Execute(new PlayCardCommand(
                    swiftCard.InstanceId,
                    CardPlayTarget.ForUnit(player.Id))).IsSuccess,
                Is.True);
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(1));

            // Add a second and third enemy within movement range so combat/kill energy can reach max cap (6).
            var extraEnemy = new BattleUnit(
                new UnitId(99),
                Faction.Enemy,
                "BackupEnemy",
                CreateStats(maxHp: 30, patk: 4),
                new GridCoord(0, 3));
            var thirdEnemy = new BattleUnit(
                new UnitId(100),
                Faction.Enemy,
                "ThirdEnemy",
                CreateStats(maxHp: 10, patk: 4),
                new GridCoord(3, 1));
            Assert.That(context.Units.AddUnit(extraEnemy, context.Map), Is.Not.Null);
            Assert.That(context.Units.AddUnit(thirdEnemy, context.Map), Is.Not.Null);

            // Player attacks and kills enemy at (2, 1) from (2, 0) -> +1 combat +1 kill = 3 energy.
            BattleCommandResult attackResult = processor.Execute(
                new MoveAndAttackCommand(
                    player.Id,
                    enemy.Id,
                    new GridCoord(2, 0)));
            Assert.That(attackResult.IsSuccess, Is.True);
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(3));

            // Ally moves from (0, 1) to (0, 2) and attacks extraEnemy at (0, 3) (non-lethal) -> +1 combat = 4 energy.
            BattleCommandResult secondAttack = processor.Execute(
                new MoveAndAttackCommand(
                    allyMage.Id,
                    extraEnemy.Id,
                    new GridCoord(0, 2)));
            Assert.That(secondAttack.IsSuccess, Is.True);
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(4));

            // Cycle to Turn 2 PlayerPhase, then test clamping at MaxEnergy = 6.
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);

            // Player moves from (2, 0) to (3, 0) and kills thirdEnemy at (3, 1) (+1 combat +1 kill = +2 -> 6).
            Assert.That(
                processor.Execute(new MoveAndAttackCommand(
                    player.Id,
                    thirdEnemy.Id,
                    new GridCoord(3, 0))).IsSuccess,
                Is.True);
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(6));

            // Ally attacks extraEnemy again from (0, 2) while already at cap -> stays clamped at 6.
            Assert.That(
                processor.Execute(new MoveAndAttackCommand(
                    allyMage.Id,
                    extraEnemy.Id,
                    new GridCoord(0, 2))).IsSuccess,
                Is.True);
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(6));

            // Rewind to before the first kill -> energy returns to 1.
            Assert.That(processor.TryRewindToBefore(1), Is.True);
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(1));
            Assert.That(enemy.IsDead, Is.False);
        }

        [Test]
        public void EmpowermentArrayCard_ChangesTerrainWithoutActing_AndRewindRestoresAll()
        {
            BattleContext context = CreateContext(
                new List<CardProfile>
                {
                    DefaultBattleCardCatalog.CreateEmpowermentArrayCard(),
                    DefaultBattleCardCatalog.CreateIronShieldCard(),
                    DefaultBattleCardCatalog.CreateSwiftOrderCard(),
                    DefaultBattleCardCatalog.CreateArcaneBoltCard()
                },
                seed: 3,
                out BattleUnit player,
                out _,
                out _);
            var processor = new BattleCommandProcessor(context);

            CardInstance terrainCard = context.Cards.Hand.First(
                card => card.Profile.CardId == "empowerment_array");
            var targetGrid = new GridCoord(3, 3);
            Assert.That(context.Map.GetTerrainType(targetGrid), Is.EqualTo(TerrainType.Plain));

            BattleCommandResult result = processor.Execute(
                new PlayCardCommand(
                    terrainCard.InstanceId,
                    CardPlayTarget.ForTile(targetGrid)));

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(context.Map.GetTerrainType(targetGrid), Is.EqualTo(TerrainType.EmpowermentArray));
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(1));
            Assert.That(context.Cards.Hand.Count, Is.EqualTo(3));
            Assert.That(context.Cards.DiscardPile.Count, Is.EqualTo(1));
            Assert.That(player.HasActed, Is.False);

            string historyText = BattleHistoryTextFormatter.Format(
                processor.History.Entries[0],
                context);
            Assert.That(historyText, Does.Contain("指挥官"));
            Assert.That(historyText, Does.Contain("强化阵"));

            // Rewind restores plain terrain, hand, discard, and energy.
            Assert.That(processor.TryRewindToBefore(0), Is.True);
            Assert.That(context.Map.GetTerrainType(targetGrid), Is.EqualTo(TerrainType.Plain));
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(2));
            Assert.That(context.Cards.Hand.Count, Is.EqualTo(4));
            Assert.That(context.Cards.DiscardPile.Count, Is.EqualTo(0));
        }

        [Test]
        public void IronShieldCard_AbsorbsDamageInForecastAndCombat_AndRewindsCleanly()
        {
            BattleContext context = CreateContext(
                new List<CardProfile>
                {
                    DefaultBattleCardCatalog.CreateEmpowermentArrayCard(),
                    DefaultBattleCardCatalog.CreateIronShieldCard(),
                    DefaultBattleCardCatalog.CreateSwiftOrderCard(),
                    DefaultBattleCardCatalog.CreateArcaneBoltCard()
                },
                seed: 5,
                out BattleUnit player,
                out _,
                out BattleUnit enemy,
                playerHp: 20,
                playerAttack: 5,
                enemyHp: 20,
                enemyAttack: 8);
            var processor = new BattleCommandProcessor(context);

            CardInstance shieldCard = context.Cards.Hand.First(
                card => card.Profile.CardId == "iron_shield");
            Assert.That(
                processor.Execute(new PlayCardCommand(
                    shieldCard.InstanceId,
                    CardPlayTarget.ForUnit(player.Id))).IsSuccess,
                Is.True);

            Assert.That(player.Shield, Is.EqualTo(5));

            var attackFrom = new GridCoord(2, 0);
            Assert.That(
                CombatForecastQuery.TryCalculate(
                    context,
                    enemy,
                    player,
                    attackFrom,
                    out CombatForecastResult forecast),
                Is.True);
            // Enemy deals 8 raw damage, 5 absorbed by shield -> 3 HP damage -> projected HP 17.
            Assert.That(forecast.AttackerForecast.Damage, Is.EqualTo(8));
            Assert.That(forecast.DefenderForecast.ProjectedHp, Is.EqualTo(17));

            // Advance to enemy phase and have enemy attack player.
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);
            Assert.That(
                processor.Execute(new MoveAndAttackCommand(
                    enemy.Id,
                    player.Id,
                    attackFrom)).IsSuccess,
                Is.True);

            Assert.That(player.Shield, Is.EqualTo(0));
            Assert.That(player.CurHP, Is.EqualTo(17));

            // Rewind to before IronShield -> shield = 0, HP = 20.
            Assert.That(processor.TryRewindToBefore(0), Is.True);
            Assert.That(player.Shield, Is.EqualTo(0));
            Assert.That(player.CurHP, Is.EqualTo(20));
        }

        [Test]
        public void SwiftOrderCard_IncreasesMovementForTurn_AndResetsNextTurn()
        {
            BattleContext context = CreateContext(
                new List<CardProfile>
                {
                    DefaultBattleCardCatalog.CreateEmpowermentArrayCard(),
                    DefaultBattleCardCatalog.CreateIronShieldCard(),
                    DefaultBattleCardCatalog.CreateSwiftOrderCard(),
                    DefaultBattleCardCatalog.CreateArcaneBoltCard()
                },
                seed: 9,
                out BattleUnit player,
                out _,
                out _);
            var processor = new BattleCommandProcessor(context);

            int baseMovement = player.Movement;
            CardInstance swiftCard = context.Cards.Hand.First(
                card => card.Profile.CardId == "swift_order");
            Assert.That(
                processor.Execute(new PlayCardCommand(
                    swiftCard.InstanceId,
                    CardPlayTarget.ForUnit(player.Id))).IsSuccess,
                Is.True);

            Assert.That(player.TurnMovementBonus, Is.EqualTo(2));
            Assert.That(player.Movement, Is.EqualTo(baseMovement + 2));
            Assert.That(
                MovementQuery.TryCalculate(player, context.Map, context.Units, out MovementRange range),
                Is.True);
            Assert.That(range.MovementLimit, Is.EqualTo(baseMovement + 2));

            // Turn resets when PlayerPhase cycles back.
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);
            Assert.That(player.TurnMovementBonus, Is.EqualTo(0));
            Assert.That(player.Movement, Is.EqualTo(baseMovement));
        }

        [Test]
        public void ArcaneBoltUnitSkill_ConsumesCasterAction_DealsMagicDamage_GrantsKillEnergy_AndRewinds()
        {
            BattleContext context = CreateContext(
                new List<CardProfile>
                {
                    DefaultBattleCardCatalog.CreateEmpowermentArrayCard(),
                    DefaultBattleCardCatalog.CreateIronShieldCard(),
                    DefaultBattleCardCatalog.CreateSwiftOrderCard(),
                    DefaultBattleCardCatalog.CreateArcaneBoltCard()
                },
                seed: 13,
                out _,
                out BattleUnit allyMage,
                out BattleUnit enemy,
                mageMAtk: 8,
                enemyHp: 10);
            var processor = new BattleCommandProcessor(context);

            // Add another enemy so battle does not immediately end if first dies.
            var backupEnemy = new BattleUnit(
                new UnitId(99),
                Faction.Enemy,
                "Backup",
                CreateStats(maxHp: 20, patk: 4),
                new GridCoord(5, 5));
            Assert.That(context.Units.AddUnit(backupEnemy, context.Map), Is.Not.Null);

            // Place allyMage within range 2 of enemy (enemy is at (2, 1), allyMage at (0, 1)).
            CardInstance arcaneBolt = context.Cards.Hand.First(
                card => card.Profile.CardId == "arcane_bolt");
            List<BattleUnit> validCasters =
                CardTargetQuery.GetValidCasters(context, arcaneBolt.Profile);
            Assert.That(validCasters.Any(unit => unit.Id == allyMage.Id), Is.True);

            BattleCommandResult result = processor.Execute(
                new PlayCardCommand(
                    arcaneBolt.InstanceId,
                    CardPlayTarget.ForUnit(enemy.Id, casterUnitId: allyMage.Id)));

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.CardPlayResult.HasValue, Is.True);
            // MAtk(8) + Power(3) - MagicDef(0) = 11 >= enemyHp(10) -> defeated, no counter.
            Assert.That(result.CardPlayResult.Value.AppliedAmount, Is.EqualTo(10));
            Assert.That(result.CardPlayResult.Value.TargetDefeated, Is.True);
            Assert.That(result.CardPlayResult.Value.EnergySpent, Is.EqualTo(2));
            Assert.That(result.CardPlayResult.Value.EnergyGained, Is.EqualTo(1));
            Assert.That(enemy.IsDead, Is.True);
            Assert.That(context.Units.GetUnitByGrid(new GridCoord(2, 1)), Is.Null);
            Assert.That(allyMage.HasActed, Is.True);
            Assert.That(allyMage.CurHP, Is.EqualTo(allyMage.BaseStats.MaxHP));
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(1));

            // Rewind restores enemy to life on the board, allyMage unacted, hand, and energy.
            Assert.That(processor.TryRewindToBefore(0), Is.True);
            Assert.That(enemy.IsDead, Is.False);
            Assert.That(enemy.CurHP, Is.EqualTo(10));
            Assert.That(context.Units.GetUnitByGrid(new GridCoord(2, 1)), Is.SameAs(enemy));
            Assert.That(allyMage.HasActed, Is.False);
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(2));
            Assert.That(context.Cards.Hand.Count, Is.EqualTo(4));
        }

        [Test]
        public void ArcaneBoltWithMovement_FindsReachableCasters_MovesAndCasts_AndRewindsPositionAndCard()
        {
            BattleContext context = CreateContext(
                new List<CardProfile>
                {
                    DefaultBattleCardCatalog.CreateEmpowermentArrayCard(),
                    DefaultBattleCardCatalog.CreateIronShieldCard(),
                    DefaultBattleCardCatalog.CreateSwiftOrderCard(),
                    DefaultBattleCardCatalog.CreateArcaneBoltCard()
                },
                seed: 17,
                out _,
                out BattleUnit allyMage,
                out BattleUnit originalEnemy,
                mageMAtk: 8);
            // Move original enemy far away and place target enemy 5 tiles from allyMage (0, 1).
            var farEnemy = new BattleUnit(
                new UnitId(88),
                Faction.Enemy,
                "FarTarget",
                CreateStats(maxHp: 10, patk: 4),
                new GridCoord(4, 2));
            Assert.That(context.Units.AddUnit(farEnemy, context.Map), Is.Not.Null);
            // Move allyMage? No, originalEnemy is at (2, 1) which is range 2 from (0, 1) —
            // remove originalEnemy first by checking farEnemy-specific destination (2, 2) where only farEnemy is in range?
            // Even cleaner: remove originalEnemy? Let's just check stationary GetValidTargetGrids doesn't contain (4, 2)!
            CardInstance arcaneBolt = context.Cards.Hand.First(
                card => card.Profile.CardId == "arcane_bolt");

            List<GridCoord> stationaryTargets =
                CardTargetQuery.GetValidTargetGrids(context, arcaneBolt.Profile, allyMage.Id);
            Assert.That(stationaryTargets.Contains(farEnemy.CurGrid), Is.False);

            List<BattleUnit> movableCasters =
                CardTargetQuery.GetValidCastersWithMovement(context, arcaneBolt.Profile);
            Assert.That(movableCasters.Any(unit => unit.Id == allyMage.Id), Is.True);

            var castFrom = new GridCoord(2, 2);
            List<GridCoord> validDestinations =
                CardTargetQuery.GetValidCasterDestinations(context, arcaneBolt.Profile, allyMage);
            Assert.That(validDestinations.Contains(castFrom), Is.True);

            var processor = new BattleCommandProcessor(context);
            BattleCommandResult result = processor.Execute(
                new PlayCardCommand(
                    arcaneBolt.InstanceId,
                    CardPlayTarget.ForUnit(
                        farEnemy.Id,
                        casterUnitId: allyMage.Id,
                        casterDestination: castFrom)));

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.CardPlayResult.HasValue, Is.True);
            Assert.That(result.CardPlayResult.Value.CasterDestination, Is.EqualTo(castFrom));
            Assert.That(allyMage.CurGrid, Is.EqualTo(castFrom));
            Assert.That(context.Units.GetUnitByGrid(castFrom), Is.SameAs(allyMage));
            Assert.That(context.Units.GetUnitByGrid(new GridCoord(0, 1)), Is.Null);
            Assert.That(allyMage.HasActed, Is.True);
            Assert.That(farEnemy.IsDead, Is.True);
            Assert.That(originalEnemy.IsDead, Is.False);
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(1));

            // Rewind restores allyMage position, unacted state, enemy alive, hand, and energy.
            Assert.That(processor.TryRewindToBefore(0), Is.True);
            Assert.That(allyMage.CurGrid, Is.EqualTo(new GridCoord(0, 1)));
            Assert.That(context.Units.GetUnitByGrid(new GridCoord(0, 1)), Is.SameAs(allyMage));
            Assert.That(context.Units.GetUnitByGrid(castFrom), Is.Null);
            Assert.That(allyMage.HasActed, Is.False);
            Assert.That(farEnemy.IsDead, Is.False);
            Assert.That(farEnemy.CurHP, Is.EqualTo(10));
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(2));
            Assert.That(context.Cards.Hand.Count, Is.EqualTo(4));
        }

        [Test]
        public void InvalidCardPlays_FailWithoutMutatingState()
        {
            BattleContext context = CreateContext(
                new List<CardProfile>
                {
                    DefaultBattleCardCatalog.CreateEmpowermentArrayCard(),
                    DefaultBattleCardCatalog.CreateIronShieldCard(),
                    DefaultBattleCardCatalog.CreateSwiftOrderCard(),
                    DefaultBattleCardCatalog.CreateArcaneBoltCard()
                },
                seed: 21,
                out BattleUnit player,
                out BattleUnit allyMage,
                out BattleUnit enemy);
            context.Map.SetTerrain(new GridCoord(4, 4), TerrainType.Wall);
            var processor = new BattleCommandProcessor(context);

            CardInstance terrainCard = context.Cards.Hand.First(
                card => card.Profile.CardId == "empowerment_array");
            CardInstance arcaneBolt = context.Cards.Hand.First(
                card => card.Profile.CardId == "arcane_bolt");

            // 1. Invalid terrain target (Wall).
            Assert.That(
                processor.Execute(new PlayCardCommand(
                    terrainCard.InstanceId,
                    CardPlayTarget.ForTile(new GridCoord(4, 4)))).IsSuccess,
                Is.False);

            // 2. UnitSkill without caster.
            Assert.That(
                processor.Execute(new PlayCardCommand(
                    arcaneBolt.InstanceId,
                    CardPlayTarget.ForUnit(enemy.Id))).IsSuccess,
                Is.False);

            // 3. UnitSkill out of range (player at (0,0), move backup enemy to (5,5) -> dist 10 > 3).
            var farEnemy = new BattleUnit(
                new UnitId(50),
                Faction.Enemy,
                "FarEnemy",
                CreateStats(maxHp: 20, patk: 4),
                new GridCoord(5, 5));
            Assert.That(context.Units.AddUnit(farEnemy, context.Map), Is.Not.Null);
            Assert.That(
                processor.Execute(new PlayCardCommand(
                    arcaneBolt.InstanceId,
                    CardPlayTarget.ForUnit(farEnemy.Id, casterUnitId: player.Id))).IsSuccess,
                Is.False);

            // 4. Already acted caster cannot cast UnitSkill.
            Assert.That(
                processor.Execute(new MoveAndWaitCommand(
                    allyMage.Id,
                    allyMage.CurGrid)).IsSuccess,
                Is.True);
            Assert.That(
                processor.Execute(new PlayCardCommand(
                    arcaneBolt.InstanceId,
                    CardPlayTarget.ForUnit(enemy.Id, casterUnitId: allyMage.Id))).IsSuccess,
                Is.False);

            // 5. Insufficient energy (spend 2 energy -> 0 left, then 1-cost card fails).
            CardInstance shieldCard = context.Cards.Hand.First(
                card => card.Profile.CardId == "iron_shield");
            Assert.That(
                processor.Execute(new PlayCardCommand(
                    shieldCard.InstanceId,
                    CardPlayTarget.ForUnit(player.Id))).IsSuccess,
                Is.True);
            Assert.That(
                processor.Execute(new PlayCardCommand(
                    terrainCard.InstanceId,
                    CardPlayTarget.ForTile(new GridCoord(0, 0)))).IsSuccess,
                Is.True);
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(0));

            CardInstance swiftCard = context.Cards.Hand.First(
                card => card.Profile.CardId == "swift_order");
            Assert.That(
                processor.Execute(new PlayCardCommand(
                    swiftCard.InstanceId,
                    CardPlayTarget.ForUnit(player.Id))).IsSuccess,
                Is.False);

            // 6. Regain 1 energy via combat, then verify EnemyPhase blocks playing cards.
            Assert.That(
                processor.Execute(new MoveAndAttackCommand(
                    player.Id,
                    enemy.Id,
                    new GridCoord(2, 0))).IsSuccess,
                Is.True);
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(1));
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);
            Assert.That(
                processor.Execute(new PlayCardCommand(
                    swiftCard.InstanceId,
                    CardPlayTarget.ForUnit(player.Id))).IsSuccess,
                Is.False);
            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(1));
            Assert.That(player.TurnMovementBonus, Is.EqualTo(0));
        }

        private static List<CardProfile> CreateStandardDeck(int count)
        {
            var deck = new List<CardProfile>(count);
            for (int i = 0; i < count; i++)
            {
                deck.Add((i % 4) switch
                {
                    0 => DefaultBattleCardCatalog.CreateEmpowermentArrayCard(),
                    1 => DefaultBattleCardCatalog.CreateIronShieldCard(),
                    2 => DefaultBattleCardCatalog.CreateSwiftOrderCard(),
                    _ => DefaultBattleCardCatalog.CreateArcaneBoltCard()
                });
            }

            return deck;
        }

        private static BattleContext CreateContext(
            IReadOnlyList<CardProfile> deck,
            int seed,
            out BattleUnit player,
            out BattleUnit allyMage,
            out BattleUnit enemy,
            int playerHp = 20,
            int playerAttack = 6,
            int mageMAtk = 6,
            int enemyHp = 20,
            int enemyAttack = 6)
        {
            var map = new BattleMap(6, 6);
            var units = new BattleUnitController();

            player = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "Hero",
                CreateStats(maxHp: playerHp, patk: playerAttack, movement: 3),
                new GridCoord(1, 0));

            allyMage = new BattleUnit(
                new UnitId(2),
                Faction.Player,
                "Mage",
                CreateStats(maxHp: 18, patk: 2, matk: mageMAtk, movement: 3),
                new GridCoord(0, 1));

            enemy = new BattleUnit(
                new UnitId(3),
                Faction.Enemy,
                "Bandit",
                CreateStats(maxHp: enemyHp, patk: enemyAttack, movement: 3),
                new GridCoord(2, 1));

            Assert.That(units.AddUnit(player, map), Is.Not.Null);
            Assert.That(units.AddUnit(allyMage, map), Is.Not.Null);
            Assert.That(units.AddUnit(enemy, map), Is.Not.Null);

            return new BattleContext(
                map,
                units,
                new SeededBattleRandom(seed),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(BattleCardRules.Default, deck));
        }

        private static UnitStats CreateStats(
            int maxHp = 20,
            int patk = 6,
            int matk = 0,
            int phyDef = 0,
            int magicDef = 0,
            int hit = 100,
            int avoid = 0,
            int movement = 3)
        {
            return new UnitStats(
                maxHp,
                patk,
                phyDef: phyDef,
                matk: matk,
                magicDef: magicDef,
                hit: hit,
                avoid: avoid,
                movement: movement,
                minAttackRange: 1,
                maxAttackRange: 1);
        }
    }
}
