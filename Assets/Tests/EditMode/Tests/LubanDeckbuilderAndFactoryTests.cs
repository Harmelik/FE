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
    public class LubanDeckbuilderAndFactoryTests
    {
        [OneTimeSetUp]
        public void LoadTables()
        {
            string jsonDir = Path.Combine(Application.dataPath, "Resources", "ConfigData");
            Config.LoadAll(name => File.ReadAllText(Path.Combine(jsonDir, name + ".json"), Encoding.UTF8));
        }

        [Test]
        public void BuildAvailableCardFamilies_IncludesLockedHigherXpDots_AndFiltersConstructs()
        {
            var deployed = new[] { 1001, 1002, 1003, 1004 };
            List<CardUpgradeFamily> families = LubanDeckbuilderService.BuildAvailableCardFamilies(1001, deployed);

            Assert.IsTrue(families.All(f => f.Variants.All(v => v.IsRuntimeSupported)));
            CardUpgradeFamily shield = families.FirstOrDefault(f => f.UpgradeGroup == 2001);
            Assert.IsNotNull(shield);
            Assert.AreEqual(3, shield.Variants.Count);
            Assert.IsTrue(shield.Variants[0].IsAllowedByCommander);
            Assert.IsTrue(shield.Variants[1].IsAllowedByCommander);
            Assert.IsFalse(shield.Variants[2].IsAllowedByCommander);
        }

        [Test]
        public void ValidateDeck_EnforcesSlotCount_CopyLimits_UpgradeGroup_AndXpCap()
        {
            StageConfig stage = Config.Stage.Get(1);
            var deployed = new[] { 1001, 1002, 1003, 1004 };
            List<int> defaultDeck = LubanDeckbuilderService.BuildDefaultCustomDeck(1001, deployed, stage.CampaignXpCap);

            LubanDeckValidationResult valid = LubanDeckbuilderService.ValidateDeck(1001, deployed, defaultDeck, stage.CampaignXpCap);
            Assert.IsTrue(valid.IsValid);
            Assert.AreEqual(14, valid.RequiredCustomCount);
            Assert.AreEqual(16, valid.TotalDeckCount);

            var dupGroup = new List<int>(defaultDeck);
            dupGroup[dupGroup.Count - 1] = 2001;
            dupGroup[dupGroup.Count - 2] = 2002;
            Assert.IsFalse(LubanDeckbuilderService.ValidateDeck(1001, deployed, dupGroup, stage.CampaignXpCap).IsValid);

            var overXp = new List<int>(defaultDeck);
            overXp[0] = 2002;
            overXp[1] = 1002;
            LubanDeckValidationResult xpFail = LubanDeckbuilderService.ValidateDeck(1001, deployed, overXp, campaignXpCap: 2);
            Assert.IsTrue(xpFail.Issues.Any(i => i.Kind == DeckValidationIssueKind.XpBudgetExceeded));
        }

        [Test]
        public void PresetStore_UpgradesVariantInPlace()
        {
            var store = new CommanderDeckPresetStore();
            var deck = new List<int> { 2001, 1001, 1, 2 };
            Assert.IsTrue(store.TryAddOrUpgradeVariant(deck, 2002, out List<int> next, out bool replaced));
            Assert.IsTrue(replaced);
            Assert.AreEqual(2002, next[0]);
            Assert.IsFalse(next.Contains(2001));
        }

        [Test]
        public void LubanBattleFactory_BuildsStage1Context_AndStarlightBashShieldsCaster()
        {
            StageConfig stage = Config.Stage.Get(1);
            var map = new BattleMap(12, 10);
            List<LubanUnitDeployment> deps = LubanBattleFactory.BuildDefaultPlayerDeployments(stage);
            var deployedIds = deps.Select(d => d.CharacterId).ToList();
            List<int> customDeck = LubanDeckbuilderService.BuildDefaultCustomDeck(1001, deployedIds, stage.CampaignXpCap);

            BattleContext ctx = LubanBattleFactory.CreateBattleContextFromStage(stage, map, 42, 1001, deps, customDeck);
            Assert.AreEqual(4, ctx.Units.AllUnits.Count(u => u.Fac == Faction.Player));
            Assert.AreEqual(5, ctx.Units.AllUnits.Count(u => u.Fac == Faction.Enemy));

            BattleUnit knight = ctx.Units.AllUnits.First(u => u.Fac == Faction.Player && u.DisplayName == "示例骑士");
            BattleUnit enemy = ctx.Units.AllUnits.First(u => u.Fac == Faction.Enemy);
            CardProfile starlight = LubanBattleFactory.CreateCardProfile(Config.Card.Get(6002));
            CardEffectResolver.Resolve(ctx, new CardInstance(new CardInstanceId(999), starlight), CardPlayTarget.ForUnit(enemy.Id, knight.Id), 2);

            Assert.AreEqual(5, knight.Shield);
            Assert.AreEqual(0, enemy.Shield);
        }
    }
}
