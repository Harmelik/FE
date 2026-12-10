using System;
using System.Collections.Generic;
using FE.Battle;
using FE.Core;
using FE.Presentation;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Tests
{
    public class BattleInventoryTests
    {
        [Test]
        public void BattleUnit_InventoryEnforcesCapacityAndEquipRules()
        {
            var swordClass = new UnitClassProfile("剑士", WeaponCategory.Sword, 5);
            var ironSword = new WeaponProfile("铁剑", WeaponCategory.Sword, DamageType.Physical, 5, 90, 0, 1, 1);
            var killingEdge = new WeaponProfile("必杀剑", WeaponCategory.Sword, DamageType.Physical, 7, 80, 25, 1, 1);
            var ironBow = new WeaponProfile("铁弓", WeaponCategory.Bow, DamageType.Physical, 5, 85, 0, 2, 3);
            var vulnerary = new ConsumableProfile("vulnerary", "伤药", "回复10点HP", ConsumableEffectKind.HealSelf, 10, 3);

            var unit = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "剑圣",
                1,
                swordClass,
                ironSword,
                UnitStats.Create(25, 13, 5, 10, 5, speed: 14, dexterity: 13, luck: 9),
                new GridCoord(0, 0),
                isBoss: false,
                new[]
                {
                    InventoryItemEntry.FromWeapon(ironSword),
                    InventoryItemEntry.FromWeapon(killingEdge),
                    InventoryItemEntry.FromWeapon(ironBow),
                    InventoryItemEntry.FromConsumable(vulnerary)
                });

            Assert.That(unit.Inventory.Count, Is.EqualTo(4));
            Assert.That(unit.EquippedWeaponIndex, Is.EqualTo(0));
            Assert.That(unit.EquippedWeapon.DisplayName, Is.EqualTo("铁剑"));

            Assert.That(unit.CanEquipInventorySlot(1), Is.True);
            Assert.That(unit.CanEquipInventorySlot(2), Is.False); // Bow cannot be equipped by Swordmaster
            Assert.That(unit.CanEquipInventorySlot(3), Is.False); // Consumable is not a weapon

            Assert.That(unit.TryEquipWeaponAt(1), Is.True);
            Assert.That(unit.EquippedWeaponIndex, Is.EqualTo(1));
            Assert.That(unit.EquippedWeapon.DisplayName, Is.EqualTo("必杀剑"));
            Assert.That(unit.TryEquipWeaponAt(2), Is.False);
            Assert.That(unit.EquippedWeaponIndex, Is.EqualTo(1));

            // Exceeding 5-item capacity must throw
            var sixItems = new[]
            {
                InventoryItemEntry.FromWeapon(ironSword),
                InventoryItemEntry.FromWeapon(killingEdge),
                InventoryItemEntry.FromConsumable(vulnerary),
                InventoryItemEntry.FromConsumable(vulnerary),
                InventoryItemEntry.FromConsumable(vulnerary),
                InventoryItemEntry.FromConsumable(vulnerary)
            };

            Assert.Throws<ArgumentException>(() =>
                new BattleUnit(
                    new UnitId(2),
                    Faction.Player,
                    "超载",
                    1,
                    swordClass,
                    ironSword,
                    UnitStats.Create(25, 10, 5, 0, 5, speed: 10, dexterity: 10, luck: 5),
                    new GridCoord(0, 1),
                    false,
                    sixItems));
        }

        [Test]
        public void MoveAndUseItemCommand_HealsUnit_DecrementsAndRemovesDepletedConsumable_AndEndsAction()
        {
            var swordClass = new UnitClassProfile("剑士", WeaponCategory.Sword, 5);
            var ironSword = new WeaponProfile("铁剑", WeaponCategory.Sword, DamageType.Physical, 5, 90, 0, 1, 1);
            var killingEdge = new WeaponProfile("必杀剑", WeaponCategory.Sword, DamageType.Physical, 7, 80, 25, 1, 1);
            var vulnerary = new ConsumableProfile("vulnerary", "伤药", "回复10点HP", ConsumableEffectKind.HealSelf, 10, 2);

            // Put consumable at slot 0, primary weapon at slot 1, secondary weapon at slot 2
            // to verify EquippedWeaponIndex shifts safely when slot 0 depletes.
            var hero = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "剑圣",
                1,
                swordClass,
                ironSword,
                UnitStats.Create(30, 13, 5, 0, 5, speed: 14, dexterity: 12, luck: 8),
                new GridCoord(0, 0),
                false,
                new[]
                {
                    InventoryItemEntry.FromConsumable(vulnerary, remainingUses: 2),
                    InventoryItemEntry.FromWeapon(ironSword),
                    InventoryItemEntry.FromWeapon(killingEdge)
                });

            Assert.That(hero.EquippedWeaponIndex, Is.EqualTo(1));
            Assert.That(hero.CanUseConsumableSlot(0), Is.False); // Full HP cannot drink heal item

            hero.ApplyDamage(18); // HP 30 -> 12
            Assert.That(hero.CanUseConsumableSlot(0), Is.True);

            var map = new BattleMap(5, 5);
            var units = new BattleUnitController();
            Assert.That(units.AddUnit(hero, map), Is.Not.Null);
            var context = new BattleContext(map, units, new SeededBattleRandom(1), new BattleTurnController(units));
            var processor = new BattleCommandProcessor(context);

            // Turn 1: Move and use vulnerary (2 -> 1 uses) and equip killingEdge (slot 2)
            BattleCommandResult use1 = processor.Execute(
                new MoveAndUseItemCommand(hero.Id, new GridCoord(1, 0), itemSlotIndex: 0, equipWeaponSlotIndex: 2));
            Assert.That(use1.IsSuccess, Is.True);
            Assert.That(use1.ItemUseResult.HasValue, Is.True);
            Assert.That(use1.ItemUseResult.Value.HealAmount, Is.EqualTo(10));
            Assert.That(use1.ItemUseResult.Value.RemainingUses, Is.EqualTo(1));
            Assert.That(use1.ItemUseResult.Value.ItemDepleted, Is.False);
            Assert.That(hero.CurHP, Is.EqualTo(22));
            Assert.That(hero.CurGrid, Is.EqualTo(new GridCoord(1, 0)));
            Assert.That(hero.HasActed, Is.True);
            Assert.That(hero.EquippedWeaponIndex, Is.EqualTo(2));
            Assert.That(hero.EquippedWeapon.DisplayName, Is.EqualTo("必杀剑"));
            Assert.That(hero.Inventory[0].RemainingUses, Is.EqualTo(1));

            // Simulate next turn refresh & another hit
            hero.ResetActionState();
            hero.ApplyDamage(10); // HP 22 -> 12

            BattleCommandResult use2 = processor.Execute(
                new MoveAndUseItemCommand(hero.Id, new GridCoord(2, 0), itemSlotIndex: 0));
            Assert.That(use2.IsSuccess, Is.True);
            Assert.That(use2.ItemUseResult.Value.RemainingUses, Is.EqualTo(0));
            Assert.That(use2.ItemUseResult.Value.ItemDepleted, Is.True);
            Assert.That(hero.CurHP, Is.EqualTo(22));
            Assert.That(hero.Inventory.Count, Is.EqualTo(2)); // Depleted slot 0 removed!
            Assert.That(hero.EquippedWeaponIndex, Is.EqualTo(1)); // Shifted from 2 -> 1 cleanly
            Assert.That(hero.EquippedWeapon.DisplayName, Is.EqualTo("必杀剑"));
        }

        [Test]
        public void SnapshotAndRewind_RestoresInventoryUsesDepletedItemsAndPreMoveWeapon()
        {
            var swordClass = new UnitClassProfile("剑士", WeaponCategory.Sword, 5);
            var ironSword = new WeaponProfile("铁剑", WeaponCategory.Sword, DamageType.Physical, 5, 90, 0, 1, 1);
            var killingEdge = new WeaponProfile("必杀剑", WeaponCategory.Sword, DamageType.Physical, 7, 80, 25, 1, 1);
            var vulnerary = new ConsumableProfile("vulnerary", "伤药", "回复10点HP", ConsumableEffectKind.HealSelf, 10, 1);

            var hero = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "剑圣",
                1,
                swordClass,
                ironSword,
                UnitStats.Create(30, 13, 5, 0, 5, speed: 14, dexterity: 12, luck: 8),
                new GridCoord(0, 0),
                false,
                new[]
                {
                    InventoryItemEntry.FromWeapon(ironSword),
                    InventoryItemEntry.FromWeapon(killingEdge),
                    InventoryItemEntry.FromConsumable(vulnerary, remainingUses: 1)
                });
            hero.ApplyDamage(15); // HP = 15

            var map = new BattleMap(5, 5);
            var units = new BattleUnitController();
            Assert.That(units.AddUnit(hero, map), Is.Not.Null);
            var context = new BattleContext(map, units, new SeededBattleRandom(1), new BattleTurnController(units));
            var processor = new BattleCommandProcessor(context);

            // Command switches to killingEdge (slot 1) AND consumes last vulnerary charge (slot 2)
            BattleCommandResult result = processor.Execute(
                new MoveAndUseItemCommand(hero.Id, new GridCoord(1, 0), itemSlotIndex: 2, equipWeaponSlotIndex: 1));
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(hero.Inventory.Count, Is.EqualTo(2));
            Assert.That(hero.EquippedWeapon.DisplayName, Is.EqualTo("必杀剑"));
            Assert.That(hero.CurHP, Is.EqualTo(25));

            // Rewind back to before the action
            Assert.That(processor.TryRewindToBefore(0), Is.True);
            Assert.That(hero.CurGrid, Is.EqualTo(new GridCoord(0, 0)));
            Assert.That(hero.CurHP, Is.EqualTo(15));
            Assert.That(hero.HasActed, Is.False);
            Assert.That(hero.EquippedWeaponIndex, Is.EqualTo(0));
            Assert.That(hero.EquippedWeapon.DisplayName, Is.EqualTo("铁剑"));
            Assert.That(hero.Inventory.Count, Is.EqualTo(3));
            Assert.That(hero.Inventory[2].Kind, Is.EqualTo(BattleItemKind.Consumable));
            Assert.That(hero.Inventory[2].RemainingUses, Is.EqualTo(1));
        }

        [Test]
        public void BattleActionMenuView_AndBattleInventoryView_DisplaySlotsAndInvokeCallbacks()
        {
            // Test BattleActionMenuView item button creation & callback
            var menuRoot = new GameObject("ActionMenuTest", typeof(RectTransform), typeof(CanvasGroup));
            Button atkBtn = CreateButton(menuRoot.transform, "AttackButton", "攻击");
            Button waitBtn = CreateButton(menuRoot.transform, "WaitButton", "待命");
            Button cancelBtn = CreateButton(menuRoot.transform, "CancelButton", "取消");

            BattleActionMenuView actionMenu = menuRoot.AddComponent<BattleActionMenuView>();
            var so = new SerializedObject(actionMenu);
            so.FindProperty("canvasGroup").objectReferenceValue = menuRoot.GetComponent<CanvasGroup>();
            so.FindProperty("attackButton").objectReferenceValue = atkBtn;
            so.FindProperty("waitButton").objectReferenceValue = waitBtn;
            so.FindProperty("cancelButton").objectReferenceValue = cancelBtn;
            so.ApplyModifiedPropertiesWithoutUndo();

            var lanceClass = new UnitClassProfile("骑士", WeaponCategory.Lance, 4);
            var ironLance = new WeaponProfile("铁枪", WeaponCategory.Lance, DamageType.Physical, 6, 80, 0, 1, 1);
            var javelin = new WeaponProfile("投枪", WeaponCategory.Lance, DamageType.Physical, 4, 75, 0, 1, 2);
            var vulnerary = new ConsumableProfile("vulnerary", "伤药", "回复10点HP", ConsumableEffectKind.HealSelf, 10, 3);

            var knight = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "近卫",
                1,
                lanceClass,
                ironLance,
                UnitStats.Create(30, 15, 8, 0, 3, speed: 6, dexterity: 8, luck: 7),
                new GridCoord(0, 0),
                false,
                new[]
                {
                    InventoryItemEntry.FromWeapon(ironLance),
                    InventoryItemEntry.FromWeapon(javelin),
                    InventoryItemEntry.FromConsumable(vulnerary)
                });
            knight.ApplyDamage(5);

            bool openedInventory = false;
            actionMenu.Show(
                knight,
                canAttack: false,
                attackCallback: null,
                waitCallback: () => { },
                cancelCallback: () => { },
                skillLabel: null,
                canUseSkill: false,
                skillCallback: null,
                canOpenItems: true,
                itemCallback: () => openedInventory = true);

            Transform itemBtnTransform = menuRoot.transform.Find("ItemButton");
            Assert.That(itemBtnTransform, Is.Not.Null);
            Button itemBtn = itemBtnTransform.GetComponent<Button>();
            Assert.That(itemBtn.gameObject.activeSelf, Is.True);
            Assert.That(itemBtn.interactable, Is.True);
            itemBtn.onClick.Invoke();
            Assert.That(openedInventory, Is.True);

            // Test BattleInventoryView 5-slot display & interactions
            var invGo = new GameObject("InventoryViewTest", typeof(RectTransform), typeof(CanvasGroup));
            BattleInventoryView invView = invGo.AddComponent<BattleInventoryView>();

            int clickedSlot = -1;
            bool closedInv = false;
            invView.Show(
                knight,
                slot => clickedSlot = slot,
                () => closedInv = true);

            Assert.That(invView.IsVisible, Is.True);
            Assert.That(invView.SlotCount, Is.EqualTo(BattleUnit.MaxInventoryCapacity));
            Assert.That(invView.GetSlotNameText(0), Is.EqualTo("铁枪"));
            Assert.That(invView.GetSlotActionText(0), Is.EqualTo("已装备"));
            Assert.That(invView.IsSlotInteractable(0), Is.False);

            Assert.That(invView.GetSlotNameText(1), Is.EqualTo("投枪"));
            Assert.That(invView.GetSlotActionText(1), Is.EqualTo("装备"));
            Assert.That(invView.IsSlotInteractable(1), Is.True);

            Assert.That(invView.GetSlotNameText(2), Is.EqualTo("伤药"));
            Assert.That(invView.GetSlotActionText(2), Is.EqualTo("使用"));
            Assert.That(invView.IsSlotInteractable(2), Is.True);

            Assert.That(invView.GetSlotNameText(3), Is.EqualTo("—"));
            Assert.That(invView.IsSlotInteractable(3), Is.False);

            invView.SimulateClickSlot(1);
            Assert.That(clickedSlot, Is.EqualTo(1));

            invView.SimulateClickClose();
            Assert.That(closedInv, Is.True);
            Assert.That(invView.IsVisible, Is.False);

            UnityEngine.Object.DestroyImmediate(menuRoot);
            UnityEngine.Object.DestroyImmediate(invGo);
        }

        [Test]
        public void BattleForecastView_ShowsWeaponSwitchControlsWhenMultipleWeaponsReachTarget()
        {
            var root = new GameObject("ForecastWeaponSwitchTest", typeof(RectTransform), typeof(CanvasGroup));
            var ourPanel = new GameObject("OurBattleInfo", typeof(RectTransform));
            ourPanel.transform.SetParent(root.transform, false);
            var targetPanel = new GameObject("TargetBattleInfo", typeof(RectTransform));
            targetPanel.transform.SetParent(root.transform, false);

            TMP_Text pName = CreateTmpText(ourPanel.transform, "UnitName");
            TMP_Text pWpn = CreateTmpText(ourPanel.transform, "WeaponName");
            TMP_Text pHp = CreateTmpText(ourPanel.transform, "LeftHP");
            TMP_Text pAtk = CreateTmpText(ourPanel.transform, "AtkText");
            TMP_Text pHitLabel = CreateTmpText(ourPanel.transform, "Hit");
            TMP_Text pHit = CreateTmpText(ourPanel.transform, "HitText");
            Slider pSlider = new GameObject("HPSlider", typeof(RectTransform), typeof(Slider)).GetComponent<Slider>();
            pSlider.transform.SetParent(ourPanel.transform, false);

            TMP_Text eName = CreateTmpText(targetPanel.transform, "UnitName");
            TMP_Text eWpn = CreateTmpText(targetPanel.transform, "WeaponName");
            TMP_Text eHp = CreateTmpText(targetPanel.transform, "LeftHP");
            TMP_Text eAtk = CreateTmpText(targetPanel.transform, "AtkText");
            TMP_Text eHitLabel = CreateTmpText(targetPanel.transform, "Hit");
            TMP_Text eHit = CreateTmpText(targetPanel.transform, "HitText");
            Slider eSlider = new GameObject("HPSlider", typeof(RectTransform), typeof(Slider)).GetComponent<Slider>();
            eSlider.transform.SetParent(targetPanel.transform, false);

            BattleForecastView view = root.AddComponent<BattleForecastView>();
            var so = new SerializedObject(view);
            so.FindProperty("playerUnitName").objectReferenceValue = pName;
            so.FindProperty("playerWeaponName").objectReferenceValue = pWpn;
            so.FindProperty("playerLeftHP").objectReferenceValue = pHp;
            so.FindProperty("playerAtk").objectReferenceValue = pAtk;
            so.FindProperty("playerHit").objectReferenceValue = pHit;
            so.FindProperty("playerHPSlider").objectReferenceValue = pSlider;
            so.FindProperty("enemyUnitName").objectReferenceValue = eName;
            so.FindProperty("enemyWeaponName").objectReferenceValue = eWpn;
            so.FindProperty("enemyLeftHP").objectReferenceValue = eHp;
            so.FindProperty("enemyAtk").objectReferenceValue = eAtk;
            so.FindProperty("enemyHit").objectReferenceValue = eHit;
            so.FindProperty("enemyHPSlider").objectReferenceValue = eSlider;
            so.FindProperty("canvasGroup").objectReferenceValue = root.GetComponent<CanvasGroup>();
            so.ApplyModifiedPropertiesWithoutUndo();

            var swordClass = new UnitClassProfile("剑士", WeaponCategory.Sword, 5);
            var ironSword = new WeaponProfile("铁剑", WeaponCategory.Sword, DamageType.Physical, 5, 90, 0, 1, 1);
            var killingEdge = new WeaponProfile("必杀剑", WeaponCategory.Sword, DamageType.Physical, 7, 80, 25, 1, 1);
            var hero = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "剑圣",
                1,
                swordClass,
                ironSword,
                UnitStats.Create(28, 13, 5, 0, 4, speed: 14, dexterity: 13, luck: 9),
                new GridCoord(0, 0),
                false,
                new[] { InventoryItemEntry.FromWeapon(ironSword), InventoryItemEntry.FromWeapon(killingEdge) });
            var enemy = new BattleUnit(
                new UnitId(2),
                Faction.Enemy,
                "盗贼",
                UnitStats.Create(24, 8, 3, 0, 2, speed: 8, dexterity: 8, luck: 4, movement: 4, minAttackRange: 1, maxAttackRange: 1),
                new GridCoord(1, 0));

            Assert.That(hero.GetEquippableWeaponSlotsForDistance(1).Count, Is.EqualTo(2));

            var forecast = new CombatForecastResult(
                hero.Id,
                enemy.Id,
                1,
                new CombatSideForecast(hero.Id, 28, 28, 12, 95, 22, true, critChance: 10, attackCount: 2),
                new CombatSideForecast(enemy.Id, 24, 24, 6, 70, 2, true, critChance: 0, attackCount: 1));

            bool prevClicked = false;
            bool nextClicked = false;
            view.Show(
                forecast,
                hero,
                enemy,
                canSwitchWeapon: true,
                onPreviousWeapon: () => prevClicked = true,
                onNextWeapon: () => nextClicked = true);

            Assert.That(view.CanSwitchWeaponVisible, Is.True);
            Assert.That(pWpn.text, Is.EqualTo("铁剑"));
            view.SimulatePreviousWeaponClick();
            view.SimulateNextWeaponClick();
            Assert.That(prevClicked, Is.True);
            Assert.That(nextClicked, Is.True);

            view.Hide();
            Assert.That(view.CanSwitchWeaponVisible, Is.False);

            UnityEngine.Object.DestroyImmediate(root);
        }

        [Test]
        public void BattleSetUpFactory_LoadsDemoUnitInventoryFromAssets()
        {
            BattleEncounterConfig encounter = AssetDatabase.LoadAssetAtPath<BattleEncounterConfig>(
                "Assets/Datas/BattleEncounters/Chapter01Encounter.asset");
            Assert.That(encounter, Is.Not.Null);

            var factory = new BattleSetUpFactory();
            BattleContext context = factory.CreateContext(encounter, battleRandomSeed: 1);

            BattleUnit swordsman = null;
            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (unit.Fac == Faction.Player && unit.DisplayName == "剑圣")
                {
                    swordsman = unit;
                    break;
                }
            }

            Assert.That(swordsman, Is.Not.Null);
            Assert.That(swordsman.Inventory.Count, Is.GreaterThanOrEqualTo(3));
            Assert.That(swordsman.EquippedWeaponIndex, Is.EqualTo(0));
            Assert.That(swordsman.Inventory[0].Weapon.DisplayName, Is.EqualTo("铁剑"));
            Assert.That(swordsman.Inventory[1].Weapon.DisplayName, Is.EqualTo("必杀剑"));
            Assert.That(swordsman.Inventory[2].Kind, Is.EqualTo(BattleItemKind.Consumable));
            Assert.That(swordsman.Inventory[2].Consumable.DisplayName, Is.EqualTo("伤药"));
            Assert.That(swordsman.Inventory[2].RemainingUses, Is.EqualTo(3));
        }

        private static TMP_Text CreateTmpText(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            return go.GetComponent<TextMeshProUGUI>();
        }

        private static Button CreateButton(Transform parent, string name, string label)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            TMP_Text txt = CreateTmpText(go.transform, "Label");
            txt.text = label;
            return go.GetComponent<Button>();
        }
    }
}
