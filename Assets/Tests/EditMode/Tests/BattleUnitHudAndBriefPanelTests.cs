using FE.Core;
using FE.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace FE.Tests
{
    public class BattleUnitHudAndBriefPanelTests
    {
        [Test]
        public void WeaponIconCatalog_ResolvesStandardAndReaverColors_ForAllSixCategories()
        {
            var sword = new WeaponProfile("铁剑", WeaponCategory.Sword, DamageType.Physical, 5, 90, 0, 1, 1);
            var tome = new WeaponProfile("火球术", WeaponCategory.Tome, DamageType.Magical, 6, 85, 0, 1, 2);
            var axe = new WeaponProfile("铁斧", WeaponCategory.Axe, DamageType.Physical, 7, 75, 0, 1, 1);
            var bow = new WeaponProfile("铁弓", WeaponCategory.Bow, DamageType.Physical, 6, 85, 5, 2, 2);
            var lance = new WeaponProfile("铁枪", WeaponCategory.Lance, DamageType.Physical, 6, 80, 0, 1, 1);
            var crossbow = new WeaponProfile("猎手轻弩", WeaponCategory.Crossbow, DamageType.Physical, 6, 90, 5, 1, 2);

            AssertWeaponColor(sword, WeaponTriangleColor.Red, expectedReaver: false);
            AssertWeaponColor(tome, WeaponTriangleColor.Red, expectedReaver: false);
            AssertWeaponColor(axe, WeaponTriangleColor.Green, expectedReaver: false);
            AssertWeaponColor(bow, WeaponTriangleColor.Green, expectedReaver: false);
            AssertWeaponColor(lance, WeaponTriangleColor.Blue, expectedReaver: false);
            AssertWeaponColor(crossbow, WeaponTriangleColor.Blue, expectedReaver: false);

            var reaverSword = new WeaponProfile("斩枪剑", WeaponCategory.Sword, DamageType.Physical, 5, 90, 0, 1, 1, reversesWeaponTriangle: true);
            var reaverAxe = new WeaponProfile("斩剑斧", WeaponCategory.Axe, DamageType.Physical, 7, 80, 0, 1, 1, reversesWeaponTriangle: true);
            var reaverLance = new WeaponProfile("斩斧枪", WeaponCategory.Lance, DamageType.Physical, 6, 85, 0, 1, 1, reversesWeaponTriangle: true);

            AssertWeaponColor(reaverSword, WeaponTriangleColor.Green, expectedReaver: true);
            AssertWeaponColor(reaverAxe, WeaponTriangleColor.Blue, expectedReaver: true);
            AssertWeaponColor(reaverLance, WeaponTriangleColor.Red, expectedReaver: true);

            Assert.That(BattleHudIconCatalog.GetBreakSlashSprite(), Is.Not.Null);
            Assert.That(BattleHudIconCatalog.GetBuffArrowSprite(), Is.Not.Null);
            Assert.That(BattleHudIconCatalog.GetDebuffArrowSprite(), Is.Not.Null);
            Assert.That(BattleHudIconCatalog.GetPoisonIconSprite(), Is.Not.Null);
            Assert.That(BattleHudIconCatalog.GetRootedIconSprite(), Is.Not.Null);
        }

        [Test]
        public void HealthBarView_EngageModel_SeparatesBreakSlash_BuffDebuffArrows_PoisonRooted_AndBreakPreview()
        {
            var root = new GameObject("HudRoot", typeof(RectTransform));
            var barGo = new GameObject("HealthBar", typeof(RectTransform));
            barGo.transform.SetParent(root.transform, false);
            BattleUnitHealthBarView barView = barGo.AddComponent<BattleUnitHealthBarView>();

            var swordClass = new UnitClassProfile("剑士", WeaponCategory.Sword, 5);
            var reaverSword = new WeaponProfile("斩枪剑", WeaponCategory.Sword, DamageType.Physical, 5, 90, 0, 1, 1, reversesWeaponTriangle: true);
            var commanderWithPassivesOnly = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "指挥官",
                3,
                swordClass,
                reaverSword,
                new UnitStats(30, 10, 6, 2, 4, 90, 15),
                new GridCoord(2, 2),
                isBoss: false,
                initialInventory: null,
                isCommander: true,
                personalPassiveIds: new[] { 101 });

            barView.Init(commanderWithPassivesOnly.Fac);
            barView.SetUnitIdentity(
                commanderWithPassivesOnly.EquippedWeapon,
                commanderWithPassivesOnly.IsCommander || commanderWithPassivesOnly.IsBoss,
                commanderWithPassivesOnly.Fac);
            barView.SetHealth(30, 30, 0);
            barView.SetStatuses(commanderWithPassivesOnly.Statuses);

            // Weapon diamond & commander crown visible; passive-only unit produces zero status arrows/icons
            Assert.That(barView.DisplayedWeaponCategory, Is.EqualTo(WeaponCategory.Sword));
            Assert.That(barView.DisplayedWeaponColor, Is.EqualTo(WeaponTriangleColor.Green));
            Assert.That(barView.DisplayedWeaponIsReaver, Is.True);
            Assert.That(barView.IsCommanderCrownVisible, Is.True);
            Assert.That(barView.HasBuffArrow, Is.False);
            Assert.That(barView.HasDebuffArrow, Is.False);
            Assert.That(barView.VisibleStatusBadgeCount, Is.EqualTo(0));

            // Buff only
            commanderWithPassivesOnly.AddStatus(new UnitStatusInstance(UnitStatusType.PAtkDelta, 4, 1, StatusScope.FullTurn));
            barView.SetStatuses(commanderWithPassivesOnly.Statuses);
            Assert.That(barView.HasBuffArrow, Is.True);
            Assert.That(barView.HasDebuffArrow, Is.False);
            Assert.That(barView.IsAlternatingBuffDebuff, Is.False);
            Assert.That(barView.VisibleStatusLabels, Is.EqualTo(new[] { "↑" }));

            // Both Buff & Debuff -> alternating mode
            commanderWithPassivesOnly.AddStatus(new UnitStatusInstance(UnitStatusType.PhyDefDelta, -3, 1, StatusScope.FullTurn));
            barView.SetStatuses(commanderWithPassivesOnly.Statuses);
            Assert.That(barView.HasBuffArrow, Is.True);
            Assert.That(barView.HasDebuffArrow, Is.True);
            Assert.That(barView.IsAlternatingBuffDebuff, Is.True);
            Assert.That(barView.VisibleStatusLabels, Is.EqualTo(new[] { "↑↓" }));

            // Poison + Rooted + Broken
            commanderWithPassivesOnly.AddStatus(new UnitStatusInstance(UnitStatusType.Poisoned, 5, 2, StatusScope.MultiTurn));
            commanderWithPassivesOnly.AddStatus(new UnitStatusInstance(UnitStatusType.Rooted, 0, 2, StatusScope.MultiTurn));
            commanderWithPassivesOnly.AddStatus(new UnitStatusInstance(UnitStatusType.Broken, 1, 1, StatusScope.FullTurn));
            barView.SetStatuses(commanderWithPassivesOnly.Statuses);
            Assert.That(barView.IsPoisonIconVisible, Is.True);
            Assert.That(barView.IsRootedIconVisible, Is.True);
            Assert.That(barView.IsBrokenSlashVisible, Is.True);
            Assert.That(barView.VisibleStatusLabels, Is.EqualTo(new[] { "禁", "毒", "破", "↑↓" }));

            // Break forecast preview toggles cleanly with ClearPreview()
            barView.ShowBreakPreview(true);
            Assert.That(barView.IsBreakPreviewVisible, Is.True);
            barView.ClearPreview();
            Assert.That(barView.IsBreakPreviewVisible, Is.False);

            Object.DestroyImmediate(root);
        }

        [Test]
        public void UnitInfoView_FortuneWeaveLayout_DisplaysStatsWeaponShieldPassives_AndUpdatesDockHeight()
        {
            var root = new GameObject("UiRoot", typeof(RectTransform));
            var infoGo = new GameObject("UnitInfoView", typeof(RectTransform), typeof(CanvasGroup));
            infoGo.transform.SetParent(root.transform, false);
            CanvasGroup canvasGroup = infoGo.GetComponent<CanvasGroup>();
            UnitInfoView infoView = infoGo.AddComponent<UnitInfoView>();

            var mageClass = new UnitClassProfile("法师", WeaponCategory.Tome, 4);
            var fireTome = new WeaponProfile("炎之魔导书", WeaponCategory.Tome, DamageType.Magical, 6, 88, 5, 1, 2);
            var bossMage = new BattleUnit(
                new UnitId(2),
                Faction.Enemy,
                "暗黑魔导将",
                4,
                mageClass,
                fireTome,
                new UnitStats(28, 3, 4, 11, 8, 90, 14),
                new GridCoord(1, 1),
                isBoss: true);

            infoView.Show(bossMage, new BattleMap(4, 4));
            float compactHeight = infoView.PanelRect.sizeDelta.y;

            Assert.That(infoView.IsVisible, Is.True);
            Assert.That(canvasGroup.alpha, Is.EqualTo(1f));
            Assert.That(canvasGroup.interactable, Is.False);
            Assert.That(canvasGroup.blocksRaycasts, Is.False);
            Assert.That(infoView.AttackLabelText, Is.EqualTo("魔攻"));
            Assert.That(infoView.WeaponNameText, Does.Contain("炎之魔导书"));
            Assert.That(infoView.MovementText, Is.EqualTo("4"));
            Assert.That(infoView.IsCommanderBadgeVisible, Is.True);
            Assert.That(infoView.IsBrokenIconVisible, Is.False);
            Assert.That(infoView.ShieldText, Is.EqualTo(string.Empty));

            // Adding Shield + Break + Debuff expands status strip and increases panel height cleanly
            bossMage.AddStatus(new UnitStatusInstance(UnitStatusType.Shield, 7, 1));
            bossMage.AddStatus(new UnitStatusInstance(UnitStatusType.Broken, 1, 1, StatusScope.FullTurn));
            infoView.Show(bossMage, new BattleMap(4, 4));

            Assert.That(infoView.ShieldText, Is.EqualTo("+7"));
            Assert.That(infoView.IsBrokenIconVisible, Is.True);
            Assert.That(infoView.StatusSummaryText.gameObject.activeSelf, Is.True);
            Assert.That(infoView.PanelRect.sizeDelta.y, Is.GreaterThan(compactHeight));

            Object.DestroyImmediate(root);
        }

        private static void AssertWeaponColor(
            WeaponProfile weapon,
            WeaponTriangleColor expectedColor,
            bool expectedReaver)
        {
            BattleHudIconCatalog.ResolveWeaponDisplayInfo(
                weapon,
                out WeaponTriangleColor actualColor,
                out bool actualReaver);
            Assert.That(actualColor, Is.EqualTo(expectedColor), weapon.DisplayName);
            Assert.That(actualReaver, Is.EqualTo(expectedReaver), weapon.DisplayName);
            Assert.That(BattleHudIconCatalog.GetWeaponDiamondSprite(weapon), Is.Not.Null, weapon.DisplayName);
        }
    }
}
