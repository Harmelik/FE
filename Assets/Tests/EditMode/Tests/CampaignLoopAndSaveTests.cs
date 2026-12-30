using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FE.Core;
using FE.Core.Config;
using NUnit.Framework;
using UnityEngine;

namespace FE.Tests
{
    public class CampaignLoopAndSaveTests
    {
        [OneTimeSetUp]
        public void LoadTables()
        {
            string jsonDir = Path.Combine(Application.dataPath, "Resources", "ConfigData");
            Config.LoadAll(name => File.ReadAllText(Path.Combine(jsonDir, name + ".json"), Encoding.UTF8));
        }

        [Test]
        public void BattleExpCalculator_ScalesWithLevelDiff_AndEnforcesChipAndSupportCaps()
        {
            Assert.AreEqual(30, BattleExpCalculator.CalculateKillExp(5, 5, false));
            Assert.AreEqual(45, BattleExpCalculator.CalculateKillExp(2, 5, false));
            Assert.AreEqual(50, BattleExpCalculator.CalculateKillExp(5, 5, true));
            Assert.AreEqual(2, BattleExpCalculator.CalculateKillExp(20, 1, false));

            var cls = new UnitClassProfile("Warrior", WeaponCategory.Sword, 5);
            var wpn = new WeaponProfile("Iron", WeaponCategory.Sword, DamageType.Physical, 4, 100, 0, 1, 1);
            var hero = new BattleUnit(new UnitId(1), Faction.Player, "Hero", 1, cls, wpn, UnitStats.Create(30, 8, 5, 0, 3, 8, 8, 5), new GridCoord(0, 0));
            var enemy = new BattleUnit(new UnitId(2), Faction.Enemy, "Enemy", 1, cls, wpn, UnitStats.Create(20, 6, 4, 0, 3, 6, 6, 5), new GridCoord(1, 0));

            int totalChip = 0;
            for (int i = 0; i < 10; i++)
            {
                BattleExpCalculator.CalculateCombatGain(hero, enemy, 10, enemyDefeated: false, out int e, out _);
                totalChip += e;
            }
            Assert.AreEqual(BattleExpCalculator.EnemyChipCap, totalChip);

            // Final kill still awards full kill EXP
            BattleExpCalculator.CalculateCombatGain(hero, enemy, 10, enemyDefeated: true, out int killExp, out int killMastery);
            Assert.AreEqual(30, killExp);
            Assert.AreEqual(BattleExpCalculator.MasteryPerCombat + BattleExpCalculator.MasteryKillBonus, killMastery);

            // Support EXP cap per stage
            int totalSupport = 0;
            for (int i = 0; i < 12; i++)
            {
                BattleExpCalculator.CalculateUnitHealGain(hero, hero, 15, out int he, out _);
                totalSupport += he;
            }
            Assert.AreEqual(BattleExpCalculator.SupportPerStageCap, totalSupport);
        }

        [Test]
        public void LiveLevelUp_RaisesCurHpAndBaseStats_AndRewindRestoresCompletely_WithLimit()
        {
            StageConfig stage1 = Config.Stage.Get(1);
            var prep = new PrepSessionState(stage1);
            CharacterProgressionState heroProg = prep.RosterState.GetOrCreateCharacter(1001);
            heroProg.AddExp(90, out _);

            BattleMap map = new BattleMap(12, 10);
            BattleContext ctx = prep.BuildFinalBattleContext(map, randomSeed: 5);
            BattleUnit hero = ctx.Units.AllUnits.First(u => u.Fac == Faction.Player && u.CharacterConfigId == 1001);
            BattleUnit enemy = ctx.Units.AllUnits.First(u => u.Fac == Faction.Enemy);
            int startMaxHp = hero.BaseStats.MaxHP;
            int startCurHp = hero.CurHP;
            int startExp = hero.CurrentExp;

            var events = new List<BattleProgressionGainEvent>();

            // Execute a unit skill heal/attack? Move adjacent and attack with a guaranteed hit via mock card
            var strikeCard = CardProfile.CreateComposable(
                "test_finisher",
                "绝杀",
                "物攻+40",
                energyCost: 0,
                CardCastMode.UnitSkill,
                CardTargetKind.EnemyUnit,
                CardColor.Red,
                new[] { FE.Core.CardEffectAtom.PhysicalDamage(40) },
                minRange: 1,
                maxRange: 30);
            var cardCtx = new BattleContext(
                map,
                ctx.Units,
                ctx.BattleRandom,
                ctx.Turns,
                ctx.Objective,
                ctx.Energy,
                new BattleCardController(BattleCardRules.Default, new[] { strikeCard, strikeCard, strikeCard, strikeCard }),
                ctx.Rules);
            var proc2 = new BattleCommandProcessor(cardCtx, maxRewinds: 1);
            proc2.ProgressionGained += evs => events.AddRange(evs);

            Assert.IsTrue(proc2.Execute(new PlayCardCommand(cardCtx.Cards.Hand[0].InstanceId, CardPlayTarget.ForUnit(enemy.Id, hero.Id, hero.CurGrid))).IsSuccess);
            Assert.IsTrue(enemy.IsDead);
            Assert.AreEqual(2, hero.Level);
            Assert.Greater(hero.BaseStats.MaxHP, startMaxHp);
            Assert.AreEqual(startCurHp + (hero.BaseStats.MaxHP - startMaxHp), hero.CurHP);
            Assert.Greater(events.Count, 0);
            Assert.IsTrue(events.Any(e => e.HasLevelUp));

            // Rewind #1 restores level, stats, exp, mastery, and enemy chip pool
            Assert.IsTrue(proc2.CanRewind);
            Assert.IsTrue(proc2.TryRewindToBefore(0));
            Assert.IsFalse(enemy.IsDead);
            Assert.AreEqual(1, hero.Level);
            Assert.AreEqual(startExp, hero.CurrentExp);
            Assert.AreEqual(startMaxHp, hero.BaseStats.MaxHP);
            Assert.AreEqual(0, enemy.ChipExpGrantedPool);

            // Rewind limit reached
            Assert.IsFalse(proc2.CanRewind);
            Assert.AreEqual(0, proc2.RemainingRewinds);
            Assert.IsFalse(proc2.TryRewindToBefore(0));
        }

        [Test]
        public void VictorySettlement_PersistsConsumableCharges_GrantsLoot_AndTransitionsToStage2()
        {
            CampaignProgressState campaign = CampaignProgressState.CreateNewCampaign(1);
            CharacterProgressionState benched = campaign.RosterState.GetOrCreateCharacter(1005);
            benched.SetTrauma(true);

            CharacterProgressionState heroProg = campaign.RosterState.GetOrCreateCharacter(1001);
            Assert.AreEqual(1, heroProg.Consumables.Count);

            StageConfig stage1 = Config.Stage.Get(1);
            var prep = new PrepSessionState(stage1, campaign.PresetStore, campaign.CampaignXpCap, campaign.RosterState);
            BattleContext ctx = prep.BuildFinalBattleContext(new BattleMap(12, 10), 11);
            BattleUnit hero = ctx.Units.AllUnits.First(u => u.Fac == Faction.Player && u.CharacterConfigId == 1001);
            int vulnSlot = -1;
            for (int i = 0; i < hero.Inventory.Count; i++)
            {
                if (hero.Inventory[i].Kind == BattleItemKind.Consumable && hero.Inventory[i].Consumable.ConfigItemId == 1)
                {
                    vulnSlot = i;
                    break;
                }
            }
            Assert.GreaterOrEqual(vulnSlot, 0);
            hero.ApplyDamage(5);
            var proc = new BattleCommandProcessor(ctx);
            Assert.IsTrue(proc.Execute(new MoveAndUseItemCommand(hero.Id, hero.CurGrid, vulnSlot)).IsSuccess);

            BattleUnit boss = ctx.Units.AllUnits.First(u => u.Fac == Faction.Enemy && u.IsBoss);
            boss.ApplyDamage(boss.CurHP);
            BattleUnit finisher = ctx.Units.AllUnits.First(u => u.Fac == Faction.Player && !u.HasActed);
            Assert.IsTrue(proc.Execute(new MoveAndWaitCommand(finisher.Id, finisher.CurGrid)).IsSuccess);
            Assert.AreEqual(BattleOutcomeType.PlayerVictory, ctx.Turns.CurrentOutcome.Type);

            BattleSettlementReport report = BattleSettlementService.ApplyVictorySettlement(campaign, prep, ctx, 0);
            Assert.AreEqual(2, report.NextStageId);
            Assert.AreEqual(2, campaign.CurrentStageId);
            Assert.IsTrue(report.BonusObjectiveAchieved);
            Assert.AreEqual(11, campaign.CampaignXpCap); // 8 + 2 clear + 1 bonus
            Assert.IsFalse(benched.HasTrauma); // Bench recovery
            Assert.Contains(1005, report.BenchRecoveredCharacterIds.ToList());

            // Strict consumable remaining uses persisted (2/3)
            Assert.AreEqual(1, heroProg.Consumables.Count);
            Assert.AreEqual(2, heroProg.Consumables[0].RemainingUses);

            // Stage 2 built-in map spawns are all walkable
            Assert.IsTrue(ChapterMapCatalog.TryCreateBuiltInMap("Chapter02Map", out BattleMap ch2Map));
            StageConfig stage2 = Config.Stage.Get(2);
            foreach (GridCoordCfg g in stage2.PlayerSpawnGrids)
            {
                Assert.IsTrue(ch2Map.GetTerrain(new GridCoord(g.X, g.Y)).WalkableByFoot, $"Player spawn ({g.X},{g.Y}) blocked!");
            }
            foreach (StageEnemySpawn e in stage2.EnemySpawns)
            {
                Assert.IsTrue(ch2Map.GetTerrain(new GridCoord(e.X, e.Y)).WalkableByFoot, $"Enemy spawn ({e.X},{e.Y}) blocked!");
            }
        }

        [Test]
        public void CampaignSaveSerializer_RoundTripsAllProgressionAndPresets()
        {
            CampaignProgressState original = CampaignProgressState.CreateNewCampaign(1);
            CharacterProgressionState hero = original.RosterState.GetOrCreateCharacter(1001);
            hero.AddExp(145, out _); // Lv 2, 45 EXP
            hero.TryLearnProficiencyFromManual(103, original.RosterState.Convoy, out _);
            hero.TryTakeConsumableFromConvoy(1, original.RosterState.Convoy, out _);
            original.CurrentStageId = 2;
            original.CampaignXpCap = 11;
            original.CompletedStageIds.Add(1);
            original.PresetStore.SavePreset(1001, new[] { 1001, 2001 });
            original.SelectedCommanderId = 1002;
            original.SavedDeploymentStageId = 2;
            original.SavedDeployedPositions[1002] = new GridCoord(1, 3);
            original.SavedDeployedPositions[1001] = new GridCoord(2, 2);

            string json = CampaignSaveSerializer.Serialize(original, "测试档");
            Assert.IsTrue(CampaignSaveSerializer.Deserialize(json, out CampaignProgressState loaded, out SaveSlotSummary sum));
            Assert.AreEqual(2, sum.StageId);
            Assert.AreEqual(11, loaded.CampaignXpCap);
            Assert.Contains(1, loaded.CompletedStageIds);
            Assert.AreEqual(1002, loaded.SelectedCommanderId);
            Assert.AreEqual(2, loaded.SavedDeploymentStageId);
            Assert.AreEqual(new GridCoord(1, 3), loaded.SavedDeployedPositions[1002]);
            Assert.AreEqual(new GridCoord(2, 2), loaded.SavedDeployedPositions[1001]);

            var restoredPrep = new PrepSessionState(
                Config.Stage.Get(2),
                loaded.PresetStore,
                loaded.CampaignXpCap,
                loaded.RosterState,
                preferredCommanderId: loaded.SelectedCommanderId,
                savedDeployedPositions: loaded.SavedDeploymentStageId == 2 ? loaded.SavedDeployedPositions : null);
            Assert.AreEqual(1002, restoredPrep.CommanderId);
            Assert.AreEqual(new GridCoord(1, 3), restoredPrep.DeployedPositions[1002]);
            Assert.AreEqual(new GridCoord(2, 2), restoredPrep.DeployedPositions[1001]);

            CharacterProgressionState loadedHero = loaded.RosterState.GetOrCreateCharacter(1001);
            Assert.AreEqual(hero.Level, loadedHero.Level);
            Assert.AreEqual(hero.CurrentExp, loadedHero.CurrentExp);
            Assert.AreEqual(hero.CurrentStats.Hp, loadedHero.CurrentStats.Hp);
            Assert.AreEqual(hero.GrowthAccumulators.Hp, loadedHero.GrowthAccumulators.Hp);
            Assert.IsTrue(loadedHero.HasProficiency(WeaponCategoryCfg.Axe));
            Assert.AreEqual(hero.Consumables.Count, loadedHero.Consumables.Count);
            Assert.AreEqual(2, loadedHero.Consumables.Count);
            Assert.AreEqual(3, loadedHero.Consumables[0].RemainingUses);
            Assert.AreEqual(3, loadedHero.Consumables[1].RemainingUses);
            Assert.IsTrue(loaded.PresetStore.HasPreset(1001));
            CollectionAssert.AreEqual(new[] { 1001, 2001 }, loaded.PresetStore.GetPreset(1001));
        }
    }
}
