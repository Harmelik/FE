using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FE.Core;
using FE.Core.Config;
using Luban.SimpleJSON;
using NUnit.Framework;
using static FE.Core.PrepShopKind;
using static FE.Core.ShopBuyDestination;

namespace FE.Tests
{
    public sealed class PrepShopAndEconomyTests
    {
        private const int Hero = 1001, Ranger = 1002, Mage = 1003, Gunner = 1004;
        private const int Sword = 1001, Lance = 1002, Bow = 1003, Fire = 1004, Crossbow = 1005,
            Axe = 1006, Reaver = 1010, Musket = 1098, RoyalBlade = 1099;
        private const int Potion = 1, Seal = 101, BowManual = 102, AxeManual = 103, TomeManual = 104, Salve = 201;
        private const int Unknown = 999999;

        private CampaignProgressState campaign;
        private PrepSessionState prep;
        private PrepShopSession shop;
        private ConvoyInventory Warehouse => campaign.RosterState.Convoy;
        private CharacterProgressionState Unit(int id) => campaign.RosterState.Characters[id];

        private static string Table(string name) =>
            File.ReadAllText(Path.Combine("Assets", "Resources", "ConfigData", name + ".json"));

        [OneTimeSetUp]
        public void LoadTables() => Config.LoadAll(Table);

        [OneTimeTearDown]
        public void ReleaseTables() => Config.Clear();

        [SetUp]
        public void SetUp() => StartChapter(1);

        private void StartChapter(int id)
        {
            campaign = CampaignProgressState.CreateNewCampaign(id);
            OpenPrep();
        }

        private void OpenPrep()
        {
            prep = new PrepSessionState(Config.Stage.Get(campaign.CurrentStageId), campaign.PresetStore,
                campaign.CampaignXpCap, campaign.RosterState, campaign.SelectedCommanderId);
            shop = prep.OpenShop(campaign);
        }

        private void Load(JSONNode data) => Load(data.ToString());

        private void Load(string json)
        {
            Assert.IsTrue(CampaignSaveSerializer.Deserialize(json, out campaign, out var summary));
            Assert.AreEqual(campaign.CurrentStageId, summary.StageId);
            OpenPrep();
        }

        // Include ordered weapons, explicit charges, stock, every character and card preset.
        // The ID mirror is also observed by the shop but is not serialized separately.
        private string Snapshot()
        {
            var data = JSON.Parse(CampaignSaveSerializer.Serialize(campaign));
            data.Remove("savedAtUtc");
            foreach (var u in campaign.RosterState.Characters.Values)
                CollectionAssert.AreEqual(u.Consumables.Select(c => c.ItemId), u.ConsumableItemIds);
            return data.ToString();
        }

        private ShopCatalogEntry Offer(PrepShopKind kind, int id) =>
            shop.GetCatalog(kind).Single(e => e.ConfigId == id);

        private ShopSellableEntry Sale(PrepShopKind kind, int id, int? owner = null, int? uses = null) =>
            shop.GetSellableEntries(owner, kind).Single(e => e.ConfigId == id && (!uses.HasValue || e.RemainingUses == uses));

        private void Buy(PrepShopKind kind, int id, int quantity = 1,
            ShopBuyDestination destination = Convoy, int? target = null)
        {
            int gold = campaign.Gold;
            int price = kind == Armory ? Config.Weapon.Get(id).Price : Config.Item.Get(id).Price;
            var before = Offer(kind, id);
            Assert.IsTrue(shop.TryBuy(kind, id, quantity, destination, target, out string message), message);
            Assert.AreEqual(gold - (long)price * quantity, campaign.Gold, message);
            Assert.AreEqual(campaign.Gold, shop.Gold);
            var after = Offer(kind, id);
            Assert.AreEqual(before.MaxStock < 0 ? -1 : before.RemainingStock - quantity, after.RemainingStock);
            Assert.AreEqual(before.ConvoyOwnedCount + (destination == Convoy ? quantity : 0), after.ConvoyOwnedCount);
            Assert.AreEqual(before.TotalArmyOwnedCount + quantity, after.TotalArmyOwnedCount);
        }

        private void RejectBuy(PrepShopKind kind, int id, int quantity = 1,
            ShopBuyDestination destination = Convoy, int? target = null)
        {
            string before = Snapshot();
            bool accepted = shop.TryBuy(kind, id, quantity, destination, target, out string message);
            Assert.AreEqual(before, Snapshot(), message);
            Assert.IsFalse(accepted, message);
            Assert.IsNotEmpty(message);
        }

        private void Sell(PrepShopKind kind, ShopSellableEntry entry, int price, int? owner = null, int quantity = 1)
        {
            int gold = campaign.Gold;
            Assert.IsFalse(entry.IsLocked, entry.LockReason);
            Assert.AreEqual(price, entry.UnitPrice);
            Assert.IsTrue(shop.TrySell(kind, owner, entry.EntryIndex, quantity, out string message), message);
            Assert.AreEqual(gold + (long)price * quantity, campaign.Gold, message);
            Assert.AreEqual(campaign.Gold, shop.Gold);
        }

        private void RejectSale(PrepShopKind kind, int? source, int index, int quantity = 1)
        {
            string before = Snapshot();
            bool accepted = shop.TrySell(kind, source, index, quantity, out string message);
            Assert.AreEqual(before, Snapshot(), message);
            Assert.IsFalse(accepted, message);
            Assert.IsNotEmpty(message);
        }

        #region Catalog, stock and save compatibility

        [TestCase(1, 1, 0)]
        [TestCase(2, 2, 1)]
        [TestCase(3, 2, 1)]
        [TestCase(4, 2, 2)]
        [TestCase(5, 3, 2)]
        public void RealShelves_EveryForeignKeyResolvesAndTrades(int chapter, int salves, int seals)
        {
            StartChapter(chapter);
            campaign.Gold = 50000;
            var weapons = shop.GetCatalog(Armory);
            var items = shop.GetCatalog(ItemShop);
            Assert.IsTrue(weapons.All(e => e.Weapon != null && e.Item == null &&
                e.GoodsKind == ShopGoodsKindCfg.Weapon && e.Weapon.ExclusiveCharacterIds.Count == 0));
            Assert.IsTrue(items.All(e => e.Item != null && e.Weapon == null && e.GoodsKind == ShopGoodsKindCfg.Item));
            Assert.AreEqual(prep.Stage.ShopStocks.Count, weapons.Count + items.Count);
            CollectionAssert.AreEquivalent(chapter < 3 ? new[] { Sword, Lance, Axe, Bow, Crossbow, Fire }
                : new[] { Sword, Lance, Axe, Bow, Crossbow, Fire, Reaver }, weapons.Select(e => e.ConfigId));
            CollectionAssert.AreEquivalent(chapter < 2 ? new[] { Potion, Salve }
                : new[] { Potion, Salve, BowManual, AxeManual, TomeManual, Seal }, items.Select(e => e.ConfigId));

            foreach (var row in prep.Stage.ShopStocks)
            {
                var kind = row.GoodsKind == ShopGoodsKindCfg.Weapon ? Armory : ItemShop;
                int id = row.ConfigId;
                var entry = Offer(kind, id);
                Assert.AreEqual(row.GoodsKind, entry.GoodsKind);
                Assert.AreEqual(id, kind == Armory ? Config.Weapon.Get(id).Id : Config.Item.Get(id).Id);
                Assert.AreEqual(kind == Armory ? Config.Weapon.Get(id).Price : Config.Item.Get(id).Price, entry.UnitPrice);
                Assert.Greater(entry.UnitPrice, 0);
                int limit = id switch
                {
                    Salve => salves, Seal => seals, Reaver or BowManual or AxeManual or TomeManual => 1, _ => -1
                };
                Assert.AreEqual(limit, row.Stock, entry.Name);
                Assert.AreEqual(limit, entry.MaxStock);
                Assert.AreEqual(limit, entry.RemainingStock);
                Buy(kind, id);
                Sell(kind, Sale(kind, id), entry.UnitPrice / 2);
                Assert.AreEqual(entry.ConvoyOwnedCount, Offer(kind, id).ConvoyOwnedCount);
                Assert.AreEqual(limit < 0 ? -1 : limit - 1, Offer(kind, id).RemainingStock);
            }
        }

        [Test]
        public void Catalog_BlocksExclusiveAndNonpositivePricesIndependently()
        {
            // The real Prfs also have price 0. Separate the two conditions in memory.
            string AlterPrices(string name)
            {
                if (name != "tbweapon" && name != "tbitem") return Table(name);
                var rows = JSON.Parse(Table(name));
                foreach (var row in rows.Children)
                {
                    int id = row["id"].AsInt;
                    if (id == Musket || id == RoyalBlade) row["price"] = 500;
                    if (id == Lance || id == Potion) row["price"] = 0;
                    if (id == Sword || id == Salve) row["price"] = -1;
                }
                return rows.ToString();
            }

            try
            {
                Config.LoadAll(AlterPrices);
                StartChapter(1);
                campaign.Gold = 5000;
                var stage = new StageConfig(JSON.Parse(Table("tbstage")).Children.Single(s => s["id"].AsInt == 1));
                foreach (int id in new[] { Musket, RoyalBlade, Unknown, Potion, Bow })
                    stage.ShopStocks.Add(new StageShopStockCfg(new JSONObject
                        { ["goodsKind"] = (int)ShopGoodsKindCfg.Weapon, ["configId"] = id, ["stock"] = -1 }));
                foreach (int limit in new[] { 0, -2 })
                    stage.ShopStocks.Add(new StageShopStockCfg(new JSONObject
                        { ["goodsKind"] = (int)ShopGoodsKindCfg.Item, ["configId"] = Seal, ["stock"] = limit }));
                shop = new PrepSessionState(stage, rosterState: campaign.RosterState).OpenShop(campaign);
                CollectionAssert.AreEquivalent(new[] { Axe, Bow, Crossbow, Fire }, shop.GetCatalog(Armory).Select(e => e.ConfigId));
                Assert.IsEmpty(shop.GetCatalog(ItemShop));
                foreach (int id in new[] { Sword, Lance, Musket, RoyalBlade, Unknown, Potion }) RejectBuy(Armory, id);
                foreach (int id in new[] { Potion, Salve, Seal }) RejectBuy(ItemShop, id);
                foreach (var kind in new[] { Armory, ItemShop })
                foreach (var e in shop.GetSellableEntries(null, kind).Where(e =>
                    e.ConfigId is Sword or Lance or Musket or RoyalBlade or Potion or Salve))
                {
                    Assert.IsTrue(e.IsLocked);
                    RejectSale(kind, null, e.EntryIndex);
                }
            }
            finally { Config.LoadAll(Table); }
        }

        [TestCase(Armory, Sword)]
        [TestCase(ItemShop, Potion)]
        public void Unlimited_SingleThenBatchNeverConsumesQuota(PrepShopKind kind, int id)
        {
            int owned = Offer(kind, id).ConvoyOwnedCount;
            campaign.Gold = 10000;
            Buy(kind, id);
            Buy(kind, id, 7);
            Buy(kind, id, 2);
            Assert.AreEqual(owned + 10, Sale(kind, id).Quantity);
            Assert.AreEqual(-1, Offer(kind, id).RemainingStock);
            Assert.IsEmpty(campaign.ShopPurchasedCounts);
        }

        [Test]
        public void Limited_PartialPurchaseReopenAndResaleNeverRefillQuota()
        {
            StartChapter(5);
            campaign.Gold = 20000;
            Buy(ItemShop, Salve, 2);
            campaign.CurrentStageId = 5;
            OpenPrep();
            Assert.AreEqual(1, Offer(ItemShop, Salve).RemainingStock);
            RejectBuy(ItemShop, Salve, 2);
            Buy(ItemShop, Salve, 1, UnitBag, Hero);
            Sell(ItemShop, Sale(ItemShop, Salve, Hero), 300, Hero);
            Sell(ItemShop, Sale(ItemShop, Salve), 300, quantity: 2);
            Assert.AreEqual(0, Offer(ItemShop, Salve).RemainingStock);
            RejectBuy(ItemShop, Salve);
            Buy(Armory, Reaver);
            Sell(Armory, Sale(Armory, Reaver), 900);
            RejectBuy(Armory, Reaver, 1, UnitBagAndEquip, Hero);
            Assert.AreEqual(2, campaign.ShopPurchasedCounts.Count);
        }

        [Test]
        public void Save_PreservesGoldBothStockKindsMainHandAndCharges()
        {
            StartChapter(5);
            campaign.Gold = 8123;
            Buy(Armory, Reaver, 1, UnitBagAndEquip, Hero);
            Buy(ItemShop, Salve, 2);
            Buy(ItemShop, Potion, 1, UnitBag, Hero);
            var counts = campaign.ShopPurchasedCounts.ToArray();
            Assert.AreEqual(2, counts.Length);
            string json = CampaignSaveSerializer.Serialize(campaign);
            var data = JSON.Parse(json);
            Assert.AreEqual(5, data["shopStockStageId"].AsInt);
            Assert.AreEqual(2, data["shopPurchasedCounts"].Count);
            Load(json);
            Assert.AreEqual(4823, shop.Gold);
            Assert.AreEqual(5, campaign.ShopStockStageId);
            CollectionAssert.AreEquivalent(counts, campaign.ShopPurchasedCounts.ToArray());
            Assert.AreEqual(0, Offer(Armory, Reaver).RemainingStock);
            Assert.AreEqual(1, Offer(ItemShop, Salve).RemainingStock);
            Assert.AreEqual(Reaver, Unit(Hero).WeaponIds[0]);
            CollectionAssert.AreEqual(new[] { 3, 3 }, Unit(Hero).Consumables.Select(i => i.RemainingUses));
            Assert.AreEqual(Reaver, Player(Launch(), Hero).EquippedWeapon.ConfigWeaponId);
            RejectBuy(Armory, Reaver);
            Buy(ItemShop, Salve);
            RejectBuy(ItemShop, Salve);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void VersionOneSave_MissingShopFieldsPreservesProgress(bool hasGold)
        {
            StartChapter(2);
            campaign.CompletedStageIds.Add(1);
            campaign.Gold = 731;
            Unit(Hero).SetTrauma(true);
            Unit(Hero).AddExp(143, out _);
            var deck = prep.CurrentCustomCardIds.Reverse().ToArray();
            campaign.PresetStore.SavePreset(Hero, deck);
            var data = JSON.Parse(CampaignSaveSerializer.Serialize(campaign));
            data["saveVersion"] = 1;
            data.Remove("shopStockStageId");
            data.Remove("shopPurchasedCounts");
            if (!hasGold) data.Remove("gold");
            var hero = data["characters"].Children.Single(c => c["characterId"].AsInt == Hero);
            hero.Remove("profs");
            hero["consumables"][0]["uses"] = 2;
            int swords = Warehouse.GetWeaponCount(Sword);
            int cap = campaign.CampaignXpCap;
            Load(data);
            if (hasGold) Assert.AreEqual(731, campaign.Gold);
            Assert.AreEqual(2, campaign.ShopStockStageId);
            Assert.IsEmpty(campaign.ShopPurchasedCounts);
            Assert.AreEqual(2, Offer(ItemShop, Salve).RemainingStock);
            CollectionAssert.AreEqual(new[] { 1 }, campaign.CompletedStageIds);
            CollectionAssert.AreEqual(deck, prep.CurrentCustomCardIds);
            Assert.AreEqual(cap, campaign.CampaignXpCap);
            Assert.AreEqual(swords, Warehouse.GetWeaponCount(Sword));
            Assert.AreEqual(2, Unit(Hero).Level);
            Assert.AreEqual(43, Unit(Hero).CurrentExp);
            Assert.IsTrue(Unit(Hero).HasTrauma);
            Assert.IsTrue(Unit(Hero).HasProficiency(WeaponCategoryCfg.Lance));
            Assert.AreEqual(2, Unit(Hero).Consumables.Single().RemainingUses);
            Assert.AreEqual(Sword, Player(Launch(), Hero).EquippedWeapon.ConfigWeaponId);
        }

        [Test]
        public void Save_StaleStockBelongsOnlyToItsChapter()
        {
            StartChapter(2);
            campaign.Gold = 3000;
            Buy(ItemShop, Salve, 2);
            var data = JSON.Parse(CampaignSaveSerializer.Serialize(campaign));
            data["currentStageId"] = 3;
            Load(data);
            Assert.AreEqual(1800, shop.Gold);
            Assert.IsEmpty(campaign.ShopPurchasedCounts);
            Assert.AreEqual(3, campaign.ShopStockStageId);
            Assert.AreEqual(2, Offer(ItemShop, Salve).RemainingStock);
        }

        [Test]
        public void Session_RejectsForeignRosterAndCannotTradeAfterAdvancement()
        {
            Assert.Throws<InvalidOperationException>(() => prep.OpenShop(CampaignProgressState.CreateNewCampaign()));
            var entry = Sale(Armory, Sword);
            campaign.CurrentStageId = 2;
            Assert.Throws<InvalidOperationException>(() => prep.OpenShop(campaign));
            Assert.IsEmpty(shop.GetCatalog(Armory));
            Assert.IsEmpty(shop.GetSellableEntries(null, Armory));
            RejectBuy(Armory, Sword);
            RejectSale(Armory, null, entry.EntryIndex);
        }

        #endregion

        #region Purchases and deployment

        private static BattleUnit Player(BattleContext battle, int id) =>
            battle.Units.AllUnits.Single(u => u.Fac == Faction.Player && u.CharacterConfigId == id);

        private static BattleMap ChapterMap(StageConfig stage)
        {
            if (ChapterMapCatalog.TryCreateBuiltInMap(stage.MapAssetKey, out var map)) return map;
            // Chapter 1 is the only map stored as a Unity text asset.
            Assert.AreEqual(1, stage.Id);
            string yaml = File.ReadAllText(Path.Combine("Assets", "Datas", "BattleMaps", stage.MapAssetKey + ".asset"));
            int Size(string field) => int.Parse(Regex.Match(yaml, @"(?m)^\s*" + field + @":\s*(\d+)").Groups[1].Value);
            map = new BattleMap(Size("width"), Size("height"), isScenarioMap: true);
            var tiles = Regex.Matches(yaml, @"gridPosition:\s*\{x:\s*(\d+),\s*y:\s*(\d+)\}\s*terrainType:\s*(\d+)");
            Assert.Greater(tiles.Count, 0);
            Assert.AreEqual(Regex.Matches(yaml, "gridPosition:").Count, tiles.Count);
            foreach (Match tile in tiles)
                map.SetTerrain(new GridCoord(int.Parse(tile.Groups[1].Value), int.Parse(tile.Groups[2].Value)),
                    (TerrainType)int.Parse(tile.Groups[3].Value));
            return map;
        }

        private BattleContext Launch()
        {
            Assert.IsTrue(prep.CanStartBattle(out string reason), reason);
            return prep.BuildFinalBattleContext(ChapterMap(prep.Stage), 7);
        }

        private void SetSavedWeapons(int characterId, params int[] ids)
        {
            var data = JSON.Parse(CampaignSaveSerializer.Serialize(campaign));
            var hero = data["characters"].Children.Single(c => c["characterId"].AsInt == characterId);
            var weapons = new JSONArray();
            foreach (int id in ids) weapons.Add(id);
            hero["weapons"] = weapons;
            Load(data);
        }

        private void Reclass(int characterId, int classId)
        {
            Assert.IsTrue(Unit(characterId).TryReclassTo(classId, Warehouse, out string message), message);
            Assert.AreEqual(classId, Unit(characterId).CurrentClassId);
        }

        [TestCase(Armory, Sword, 0, Convoy, null)]
        [TestCase(Armory, Sword, -1, UnitBag, Hero)]
        [TestCase(ItemShop, Salve, int.MinValue, Convoy, null)]
        [TestCase(Armory, Sword, 2, UnitBag, Ranger)]
        [TestCase(Armory, Lance, 2, UnitBagAndEquip, Hero)]
        [TestCase(ItemShop, Potion, 2, UnitBag, Ranger)]
        [TestCase(ItemShop, Salve, 1, UnitBagAndEquip, Hero)]
        [TestCase(Armory, Potion, 1, Convoy, null)]
        [TestCase(ItemShop, Sword, 1, UnitBag, Hero)]
        [TestCase(Armory, Musket, 1, Convoy, null)]
        [TestCase(Armory, RoyalBlade, 1, UnitBagAndEquip, Hero)]
        [TestCase(Armory, 0, 1, Convoy, null)]
        [TestCase(ItemShop, Unknown, 1, Convoy, null)]
        [TestCase(Armory, Unknown, 1, UnitBagAndEquip, Hero)]
        [TestCase(Armory, Reaver, 1, UnitBag, null)]
        [TestCase(ItemShop, Seal, 1, UnitBag, 0)]
        [TestCase(Armory, Reaver, 1, UnitBagAndEquip, Unknown)]
        [TestCase(ItemShop, Salve, 1, UnitBag, Unknown)]
        [TestCase((PrepShopKind)99, Potion, 1, Convoy, null)]
        [TestCase(Armory, Reaver, 1, (ShopBuyDestination)99, Hero)]
        public void Buy_InvalidRequestIsAtomic(PrepShopKind kind, int id, int quantity,
            ShopBuyDestination destination, int? target)
        {
            StartChapter(3);
            campaign.Gold = 50000;
            Buy(ItemShop, Salve);
            RejectBuy(kind, id, quantity, destination, target);
        }

        [Test]
        public void Buy_UnknownExplicitConvoyTargetCannotConsumeQuota()
        {
            campaign.Gold = 1000;
            RejectBuy(ItemShop, Salve, 1, Convoy, Unknown);
        }

        [Test]
        public void Buy_InsufficientFundsEvenByOneThenExactBalance()
        {
            campaign.Gold = 599;
            RejectBuy(ItemShop, Salve, 1, UnitBag, Hero);
            RejectBuy(ItemShop, Potion, 2);
            campaign.Gold++;
            Buy(ItemShop, Salve, 1, UnitBag, Hero);
            Assert.Zero(shop.Gold);
            RejectBuy(Armory, Sword);
        }

        [TestCase(4294968)] // first 500G product above Int32.MaxValue
        [TestCase(8589935)] // would wrap to a small positive amount in Int32
        [TestCase(int.MaxValue)]
        public void Buy_TotalAboveInt32DoesNotWrap(int quantity)
        {
            campaign.Gold = int.MaxValue;
            Assert.Greater((long)Config.Weapon.Get(Sword).Price * quantity, int.MaxValue);
            RejectBuy(Armory, Sword, quantity);
        }

        [Test]
        public void ExtremePriceAndCharges_LargestProductRejectedAndHalfPriceFloorsExactly()
        {
            try
            {
                Config.LoadAll(name =>
                {
                    if (name != "tbitem") return Table(name);
                    var rows = JSON.Parse(Table(name));
                    var potion = rows.Children.Single(row => row["id"].AsInt == Potion);
                    potion["price"] = int.MaxValue;
                    potion["maxUses"] = int.MaxValue;
                    return rows.ToString();
                });
                StartChapter(1);
                LoadPotionStack(0);
                campaign.Gold = int.MaxValue;
                Assert.AreEqual(int.MaxValue, Offer(ItemShop, Potion).UnitPrice);
                RejectBuy(ItemShop, Potion, int.MaxValue);
                RejectBuy(ItemShop, Potion, 2);
                Buy(ItemShop, Potion);
                Assert.Zero(campaign.Gold);
                Sell(ItemShop, Sale(ItemShop, Potion), int.MaxValue / 2);
                Warehouse.AddItem(Potion);
                LoadPotionStack(1, int.MaxValue - 2);
                Sell(ItemShop, Sale(ItemShop, Potion), (int.MaxValue - 2) / 2);
            }
            finally { Config.LoadAll(Table); }
        }

        [TestCase(Armory, Sword)]
        [TestCase(ItemShop, Potion)]
        public void Buy_ConvoyCountLimitStillAllowsExactlyOneMore(PrepShopKind kind, int id)
        {
            campaign.Gold = 5000;
            int add = int.MaxValue - 1 - Offer(kind, id).ConvoyOwnedCount;
            if (kind == Armory) Warehouse.AddWeapon(id, add);
            else Warehouse.AddItem(id, add);
            RejectBuy(kind, id, 2);
            Buy(kind, id);
            Assert.AreEqual(int.MaxValue, Offer(kind, id).ConvoyOwnedCount);
            Assert.Greater(Offer(kind, id).TotalArmyOwnedCount, int.MaxValue);
            RejectBuy(kind, id);
        }

        [Test]
        public void Buy_FullMixedBagRejectsBothPersonalDestinationsButCanSendToConvoy()
        {
            StartChapter(3);
            campaign.Gold = 8000;
            Buy(ItemShop, Potion, 1, UnitBag, Hero);
            Buy(Armory, Lance, 1, UnitBag, Hero);
            Assert.AreEqual(5, Unit(Hero).TotalInventoryCount);
            Assert.AreEqual(Sword, Unit(Hero).WeaponIds[0]);
            RejectBuy(Armory, Reaver, 1, UnitBag, Hero);
            RejectBuy(Armory, Reaver, 1, UnitBagAndEquip, Hero);
            RejectBuy(ItemShop, Salve, 1, UnitBag, Hero);
            Buy(Armory, Reaver);
            Buy(ItemShop, Salve);
            Assert.AreEqual(5, Player(Launch(), Hero).Inventory.Count);
        }

        [Test]
        public void Buy_EquipUpdatesMainHandInPrepAndFinalLubanBattle()
        {
            StartChapter(3);
            campaign.Gold = 1800;
            Buy(Armory, Reaver, 1, UnitBagAndEquip, Hero);
            Assert.Zero(shop.Gold);
            CollectionAssert.AreEqual(new[] { Reaver, Sword, RoyalBlade }, Unit(Hero).WeaponIds);
            Assert.IsTrue(Sale(Armory, Reaver, Hero).IsEquipped);
            var unit = Player(Launch(), Hero);
            Assert.AreEqual(Reaver, unit.EquippedWeapon.ConfigWeaponId);
            Assert.IsTrue(unit.CanEquipInventorySlot(unit.EquippedWeaponIndex));
            Assert.AreSame(unit.EquippedWeapon, unit.Inventory[unit.EquippedWeaponIndex].Weapon);
            CollectionAssert.AreEqual(Unit(Hero).WeaponIds,
                unit.Inventory.Where(i => i.Weapon != null).Select(i => i.Weapon.ConfigWeaponId));
        }

        [TestCase(Ranger, 101, Lance, "缺少武器资质")]
        [TestCase(Hero, 102, Lance, "职业不可用")]
        [TestCase(Mage, 103, Reaver, "职业不可用")]
        public void GreyWeapon_CanCarryOrStockButNeverEquip(int owner, int classId, int id, string expectedReason)
        {
            StartChapter(3);
            campaign.Gold = 6000;
            var u = Unit(owner);
            if (u.CurrentClassId != classId) Reclass(owner, classId);
            // Isolate the two independent gates using the very same iron lance.
            if (id == Lance)
            {
                Assert.AreEqual(owner == Hero, u.HasProficiency(WeaponCategoryCfg.Lance));
                Assert.AreEqual(owner == Ranger, Config.Class.Get(classId).EquippableWeapons.Contains(WeaponCategoryCfg.Lance));
            }
            int main = u.WeaponIds[u.EquippedWeaponIndex];
            var preview = PrepShopService.ComputeWeaponEquipPreview(u, Config.Weapon.Get(id));
            Assert.IsFalse(preview.CanEquip);
            Assert.AreEqual(expectedReason, preview.EquipReason);
            RejectBuy(Armory, id, 1, UnitBagAndEquip, owner);
            Buy(Armory, id, 1, UnitBag, owner);
            Assert.AreEqual(main, u.WeaponIds[u.EquippedWeaponIndex]);
            Assert.AreEqual(id, u.WeaponIds.Last());
            Assert.IsFalse(u.TryPromoteWeaponToPrimary(u.WeaponIds.Count - 1));
            if (id == Reaver)
            {
                Assert.Zero(Offer(Armory, id).RemainingStock);
                RejectBuy(Armory, id);
                StartChapter(3);
                campaign.Gold = 1800;
            }
            Buy(Armory, id, 1, Convoy, owner);
        }

        [Test]
        public void GreyLance_CannotBeEquippedInFinalBattleAfterReclass()
        {
            Reclass(Ranger, 101);
            campaign.Gold = 550;
            Buy(Armory, Lance, 1, UnitBag, Ranger);
            var preview = Player(prep.BuildPreviewBattleContext(new BattleMap(12, 10), 7), Ranger);
            var unit = Player(Launch(), Ranger);
            int slot = unit.Inventory.ToList().FindIndex(i => i.Weapon?.ConfigWeaponId == Lance);
            Assert.GreaterOrEqual(slot, 0);
            Assert.IsFalse(preview.CanEquipInventorySlot(slot));
            Assert.IsFalse(unit.TryEquipWeaponAt(slot), "Missing Lance proficiency must survive final deployment.");
            Assert.AreEqual(Sword, unit.EquippedWeapon.ConfigWeaponId);
        }

        [Test]
        public void GreyLance_TradeCannotStripLastSwordAndBreakNextChapter()
        {
            Reclass(Ranger, 101);
            campaign.Gold = 550;
            Buy(Armory, Lance, 1, UnitBag, Ranger);
            Assert.IsTrue(Sale(Armory, Sword, Ranger).IsLocked);
            var battle = Launch();
            var ranger = Player(battle, Ranger);
            var hero = Player(battle, Hero);
            var result = new BattleCommandProcessor(battle).Execute(new TradeItemsCommand(
                ranger.Id, new GridCoord(1, 3), hero.Id, ranger.EquippedWeaponIndex, 4));
            FinishChapterOne(battle);
            Settle(battle);
            OpenNextChapter();
            Assert.DoesNotThrow(() => prep.BuildPreviewBattleContext(ChapterMap(prep.Stage), 7));
            Assert.IsFalse(result.IsSuccess);
            Assert.AreEqual(Sword, Unit(Ranger).WeaponIds[Unit(Ranger).EquippedWeaponIndex]);
        }

        [Test]
        public void GreyFirstSlot_LoadedBagKeepsFirstLegalMainHandOnLaunch()
        {
            Reclass(Ranger, 101);
            SetSavedWeapons(Ranger, Lance, Sword);
            Assert.AreEqual(1, Unit(Ranger).EquippedWeaponIndex);
            Assert.IsTrue(Sale(Armory, Sword, Ranger).IsLocked);
            Assert.IsFalse(Sale(Armory, Lance, Ranger).IsLocked);
            Assert.AreEqual(Sword, PrepShopService.ComputeWeaponEquipPreview(Unit(Ranger), Config.Weapon.Get(Lance)).CurrentWeapon.Id);
            Assert.AreEqual(Sword, Player(Launch(), Ranger).EquippedWeapon.ConfigWeaponId);
        }

        [Test]
        public void Reclass_ForbiddenTomeCannotBreakPrepPreview()
        {
            campaign.Gold = 700;
            Buy(Armory, Fire, 1, UnitBag, Hero);
            Assert.IsTrue(Unit(Hero).IsForbiddenProficiency(WeaponCategoryCfg.Tome));
            string before = Snapshot();
            if (!Unit(Hero).TryReclassTo(103, Warehouse, out _))
                Assert.AreEqual(before, Snapshot());
            // Successful class changes immediately rebuild the prep map.
            Assert.DoesNotThrow(() => prep.BuildPreviewBattleContext(ChapterMap(prep.Stage), 7));
        }

        [Test]
        public void SellAllCompatibleGear_PromotionCannotLeaveLaunchableUnitUnarmed()
        {
            var hero = Unit(Hero);
            hero.AddExp(900, out _);
            Assert.IsTrue(hero.TryLearnProficiencyFromManual(AxeManual, Warehouse, out _));
            foreach (int weapon in new[] { Lance, Axe })
            {
                var stack = Sale(Armory, weapon);
                Sell(Armory, stack, 275, quantity: stack.Quantity);
            }
            string before = Snapshot();
            if (!hero.TryReclassTo(201, Warehouse, out _))
                Assert.AreEqual(before, Snapshot());
            if (prep.CanStartBattle(out string reason))
            {
                Assert.DoesNotThrow(() => Launch(), $"Deployment accepted with weapon index {hero.EquippedWeaponIndex}.");
                Assert.GreaterOrEqual(hero.EquippedWeaponIndex, 0);
            }
            else Assert.IsNotEmpty(reason);
        }

        [Test]
        public void Reclass_ReturningPurchaseToFullConvoyMustNotSpendSealOrLoseGear()
        {
            StartChapter(3);
            var hero = Unit(Hero);
            hero.AddExp(900, out _);
            Assert.IsTrue(hero.TryLearnProficiencyFromManual(AxeManual, Warehouse, out _));
            Warehouse.AddWeapon(Reaver, int.MaxValue - Warehouse.GetWeaponCount(Reaver));
            campaign.Gold = 1800;
            Buy(Armory, Reaver, 1, UnitBagAndEquip, Hero);
            string before = Snapshot();
            bool changed = hero.TryReclassTo(201, Warehouse, out _);
            Assert.AreEqual(int.MaxValue, Warehouse.GetWeaponCount(Reaver));
            Assert.IsFalse(changed);
            Assert.AreEqual(before, Snapshot());
        }

        #endregion

        #region Sales and inventory conservation

        [TestCase(Armory, Sword, 250)]
        [TestCase(ItemShop, Seal, 1000)]
        [TestCase(ItemShop, AxeManual, 600)]
        [TestCase(ItemShop, Salve, 300)]
        public void Sale_HalfPriceEvenIfChapterDoesNotStockIt(PrepShopKind kind, int id, int price)
        {
            var entry = Sale(kind, id);
            int count = entry.Quantity;
            Assert.AreEqual(-1, entry.SlotIndex);
            Sell(kind, entry, price, quantity: count);
            Assert.IsFalse(shop.GetSellableEntries(null, kind).Any(e => e.ConfigId == id));
            Assert.AreEqual(0, kind == Armory ? Warehouse.GetWeaponCount(id) : Warehouse.GetItemCount(id));
        }

        [TestCase(3, 150)]
        [TestCase(2, 100)]
        [TestCase(1, 50)]
        public void Potion_BattleConsumptionDeterminesIndividualSalePrice(int uses, int price)
        {
            var battle = Launch();
            var hero = Player(battle, Hero);
            int slot = hero.Inventory.ToList().FindIndex(i => i.Consumable?.ConfigItemId == Potion);
            var commands = new BattleCommandProcessor(battle);
            for (int i = 3; i > uses; i--)
            {
                hero.ApplyDamage(1);
                Run(commands, new MoveAndUseItemCommand(hero.Id, hero.CurGrid, slot));
                NextTurn(commands);
            }
            FinishChapterOne(battle);
            Settle(battle);
            OpenPrep();
            var entry = Sale(ItemShop, Potion, Hero);
            Assert.AreEqual(uses, entry.RemainingUses);
            Assert.AreEqual(1, entry.Quantity);
            Sell(ItemShop, entry, price, Hero);
            Assert.IsEmpty(Unit(Hero).Consumables);
            Assert.IsEmpty(Unit(Hero).ConsumableItemIds);
        }

        private void LoadPotionStack(int total, params int[] explicitUses)
        {
            var data = JSON.Parse(CampaignSaveSerializer.Serialize(campaign));
            var stack = data["convoy"]["items"].Children.Single(c => c["id"].AsInt == Potion);
            stack["qty"] = total;
            var uses = new JSONArray();
            foreach (int value in explicitUses) uses.Add(value);
            stack["uses"] = uses;
            Load(data);
        }

        [Test]
        public void MixedPotions_SellTwoChargeCopyBehindFullCopyPreservesFullCopy()
        {
            LoadPotionStack(2, 3, 2);
            Assert.AreEqual(150, Sale(ItemShop, Potion, uses: 3).UnitPrice);
            var partial = Sale(ItemShop, Potion, uses: 2);
            Assert.AreEqual(1, partial.Quantity);
            RejectSale(ItemShop, null, partial.EntryIndex, 2);
            Sell(ItemShop, partial, 100);
            Assert.AreEqual(1, Warehouse.GetItemCount(Potion));
            Assert.AreEqual(3, Sale(ItemShop, Potion).RemainingUses);
            Load(CampaignSaveSerializer.Serialize(campaign));
            Assert.IsTrue(Unit(Hero).TryTakeConsumableFromConvoy(Potion, Warehouse, out _));
            Assert.AreEqual(3, Unit(Hero).Consumables.Last().RemainingUses);
            Assert.Zero(Warehouse.GetItemCount(Potion));
        }

        [Test]
        public void MixedPotions_BulkSaleSpansExplicitAndImplicitFullCopiesAndRetainsFifo()
        {
            LoadPotionStack(5, 2, 3, 1, 2);
            campaign.Gold = 1000;
            Buy(ItemShop, Potion);
            var full = Sale(ItemShop, Potion, uses: 3);
            Assert.AreEqual(3, full.Quantity);
            Sell(ItemShop, full, 150, quantity: 3);
            Assert.AreEqual(2, Sale(ItemShop, Potion, uses: 2).Quantity);
            Assert.AreEqual(50, Sale(ItemShop, Potion, uses: 1).UnitPrice);
            Sell(ItemShop, Sale(ItemShop, Potion, uses: 2), 100);
            Assert.AreEqual(2, Warehouse.GetItemCount(Potion));
            var u = Unit(Ranger);
            Assert.IsTrue(u.TryTakeConsumableFromConvoy(Potion, Warehouse, out _));
            Assert.IsTrue(u.TryTakeConsumableFromConvoy(Potion, Warehouse, out _));
            CollectionAssert.AreEqual(new[] { 3, 1, 2 }, u.Consumables.Select(c => c.RemainingUses));
            Sell(ItemShop, Sale(ItemShop, Potion, Ranger, 1), 50, Ranger);
            CollectionAssert.AreEqual(new[] { 3, 2 }, u.Consumables.Select(c => c.RemainingUses));
            CollectionAssert.AreEqual(new[] { Potion, Potion }, u.ConsumableItemIds);
        }

        [TestCase(Musket)]
        [TestCase(RoyalBlade)]
        public void PersonalWeapon_LockedInConvoyAndBagEvenWithSpareSword(int id)
        {
            SetSavedWeapons(Hero, id, Sword);
            foreach (int? owner in new int?[] { null, Hero })
            {
                var entry = Sale(Armory, id, owner);
                Assert.IsTrue(entry.IsLocked);
                Assert.AreEqual("专属禁售", entry.LockReason);
                Assert.Zero(entry.UnitPrice);
                RejectSale(Armory, owner, entry.EntryIndex);
            }
        }

        [Test]
        public void OnlyUsableWeapon_IsLockedWhileGreyCarryAndPotionArePresent()
        {
            campaign.Gold = 1000;
            Buy(Armory, Fire, 1, UnitBag, Ranger);
            var u = Unit(Ranger);
            Assert.AreEqual(3, u.TotalInventoryCount);
            Assert.AreEqual(Potion, u.ConsumableItemIds.Single());
            var main = Sale(Armory, Bow, Ranger);
            Assert.IsTrue(main.IsEquipped);
            Assert.AreEqual("唯一武器", main.LockReason);
            RejectSale(Armory, Ranger, main.EntryIndex);
            var grey = Sale(Armory, Fire, Ranger);
            Assert.IsFalse(grey.IsEquipped);
            Sell(Armory, grey, 350, Ranger);
            CollectionAssert.AreEqual(new[] { Bow }, u.WeaponIds);
            Assert.AreEqual(Bow, Player(Launch(), Ranger).EquippedWeapon.ConfigWeaponId);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SellMainHand_AutoEquipsLegalBackupEvenBehindGreySlot(bool greyBetween)
        {
            campaign.Gold = 2000;
            if (greyBetween) Buy(Armory, Fire, 1, UnitBag, Ranger);
            Buy(Armory, Sword, 1, UnitBag, Ranger);
            var main = Sale(Armory, Bow, Ranger);
            Assert.IsTrue(main.IsEquipped);
            Sell(Armory, main, 300, Ranger);
            var u = Unit(Ranger);
            Assert.AreEqual(Sword, u.WeaponIds[u.EquippedWeaponIndex]);
            Assert.IsFalse(u.WeaponIds.Contains(Bow));
            Assert.AreEqual(greyBetween, u.WeaponIds.Contains(Fire));
            Assert.IsTrue(Sale(Armory, Sword, Ranger).IsLocked);
            var deployed = Player(Launch(), Ranger);
            Assert.AreEqual(Sword, deployed.EquippedWeapon.ConfigWeaponId);
            Assert.IsTrue(deployed.CanEquipInventorySlot(deployed.EquippedWeaponIndex));
        }

        [Test]
        public void SellDuplicateWeapon_RemovesOnlySelectedSlotThenLocksLastCopy()
        {
            campaign.Gold = 600;
            Buy(Armory, Bow, 1, UnitBagAndEquip, Ranger);
            var entries = shop.GetSellableEntries(Ranger, Armory);
            Assert.AreEqual(2, entries.Count);
            Assert.AreEqual(1, entries.Count(e => e.IsEquipped));
            Sell(Armory, entries.Single(e => !e.IsEquipped), 300, Ranger);
            var last = Sale(Armory, Bow, Ranger);
            Assert.IsTrue(last.IsEquipped && last.IsLocked);
            RejectSale(Armory, Ranger, last.EntryIndex);
        }

        [TestCase(0)]
        [TestCase(-1)]
        [TestCase(int.MinValue)]
        [TestCase(3)]
        [TestCase(int.MaxValue)]
        public void Sell_RejectsInvalidStackQuantity(int quantity)
        {
            LoadPotionStack(3, 2, 1, 2);
            RejectSale(ItemShop, null, Sale(ItemShop, Potion, uses: 2).EntryIndex, quantity);
        }

        [Test]
        public void Sell_RejectsInvalidOwnerShopIndexOrBulkBagSale()
        {
            RejectSale(Armory, Unknown, 0);
            RejectSale(ItemShop, 0, 0);
            RejectSale((PrepShopKind)0, Hero, 0);
            RejectSale(Armory, null, -1);
            RejectSale(ItemShop, Hero, shop.GetSellableEntries(Hero, ItemShop).Count);
            RejectSale(Armory, null, int.MaxValue);
            RejectSale(ItemShop, Hero, Sale(ItemShop, Potion, Hero).EntryIndex, 2);
        }

        [TestCase(null)]
        [TestCase(Hero)]
        public void Sell_OverflowRejectsAtomicallyButExactMaximumSucceeds(int? owner)
        {
            campaign.Gold = int.MaxValue - 249;
            var sword = Sale(Armory, Sword, owner);
            RejectSale(Armory, owner, sword.EntryIndex);
            campaign.Gold--;
            Sell(Armory, sword, 250, owner);
            Assert.AreEqual(int.MaxValue, shop.Gold);
            if (owner.HasValue) Assert.AreEqual(RoyalBlade, Unit(Hero).WeaponIds.Single());
            else Assert.AreEqual(sword.Quantity - 1, Warehouse.GetWeaponCount(Sword));
        }

        [Test]
        public void Sell_OverflowOnPartialPotionPreservesExactCharges()
        {
            LoadPotionStack(3, 1, 2);
            campaign.Gold = int.MaxValue - 99;
            RejectSale(ItemShop, null, Sale(ItemShop, Potion, uses: 2).EntryIndex);
            Sell(ItemShop, Sale(ItemShop, Potion, uses: 1), 50);
            Assert.AreEqual(1, Sale(ItemShop, Potion, uses: 2).Quantity);
        }

        [Test]
        public void Sell_BulkIncomeCannotWrapToSmallCredit()
        {
            const int count = 17179870;
            Warehouse.AddWeapon(Sword, count);
            RejectSale(Armory, null, Sale(Armory, Sword).EntryIndex, count);
        }

        [TestCase(Armory, Lance)]
        [TestCase(ItemShop, Potion)]
        public void StorePurchase_FullConvoyCannotSwallowBagSlot(PrepShopKind kind, int id)
        {
            campaign.Gold = 2000;
            int room = int.MaxValue - Offer(kind, id).ConvoyOwnedCount;
            if (kind == Armory) Warehouse.AddWeapon(id, room);
            else Warehouse.AddItem(id, room);
            Buy(kind, id, 1, UnitBag, Hero);
            var u = Unit(Hero);
            var before = Snapshot();
            bool stored = kind == Armory
                ? u.TryStoreWeaponToConvoy(u.WeaponIds.Count - 1, Warehouse, out _)
                : u.TryStoreConsumableToConvoy(u.Consumables.Count - 1, Warehouse, out _);
            Assert.AreEqual(int.MaxValue, Offer(kind, id).ConvoyOwnedCount);
            Assert.IsFalse(stored);
            Assert.AreEqual(before, Snapshot());
        }

        #endregion

        #region Chapter income and settlement

        private static void Run(BattleCommandProcessor commands, IBattleCommand command)
        {
            var result = commands.Execute(command);
            Assert.IsTrue(result.IsSuccess, command.GetType().Name + " " + result.ErrorMessage);
        }

        private static void NextTurn(BattleCommandProcessor commands)
        {
            Run(commands, new EndPhaseCommand());
            Run(commands, new EndPhaseCommand());
        }

        private static void FinishChapterOne(BattleContext battle)
        {
            var boss = battle.Units.AllUnits.Single(u => u.Fac == Faction.Enemy && u.IsBoss);
            boss.ApplyDamage(boss.CurHP);
            Run(new BattleCommandProcessor(battle), new EndPhaseCommand());
            Assert.AreEqual(BattleOutcomeReason.BossDefeated, battle.Turns.CurrentOutcome.Reason);
        }

        private static void VisitMill(BattleContext battle, BattleCommandProcessor commands)
        {
            Run(commands, new MoveAndInteractCommand(Player(battle, Hero).Id, new GridCoord(4, 2), 201));
            Assert.AreEqual(300, battle.MapEvents.Loot.EarnedGold);
        }

        // Set up casualties deterministically. Only the command processor records an
        // outcome, including the real reinforcements, chest/village and objective rules.
        private BattleContext Win()
        {
            var battle = Launch();
            var commands = new BattleCommandProcessor(battle);
            var leader = Player(battle, Hero);
            void Advance(int x, int y)
            {
                Run(commands, new MoveAndWaitCommand(leader.Id, new GridCoord(x, y)));
                NextTurn(commands);
            }
            void ClearEnemies()
            {
                foreach (var enemy in battle.Units.AllUnits.Where(u => u.Fac == Faction.Enemy && u.IsOnBoard))
                    enemy.ApplyDamage(enemy.CurHP);
            }

            switch (battle.Stage.Id)
            {
                case 1:
                    FinishChapterOne(battle);
                    break;
                case 2:
                    VisitMill(battle, commands);
                    NextTurn(commands);
                    NextTurn(commands);
                    Run(commands, new EndPhaseCommand()); // include the turn 3 wave
                    ClearEnemies();
                    Run(commands, new EndPhaseCommand());
                    break;
                case 3:
                    ClearEnemies();
                    Advance(4, 3);
                    Advance(8, 4);
                    Advance(8, 7);
                    Run(commands, new MoveAndInteractCommand(leader.Id, new GridCoord(10, 8), 302));
                    NextTurn(commands);
                    Advance(11, 5);
                    Run(commands, new MoveAndSeizeCommand(leader.Id, new GridCoord(12, 4)));
                    break;
                case 4:
                    for (int turn = 1; turn <= 6; ++turn) NextTurn(commands);
                    break;
                case 5:
                    ClearEnemies();
                    Advance(4, 5);
                    Advance(8, 5);
                    Run(commands, new MoveAndInteractCommand(leader.Id, new GridCoord(10, 7), 502));
                    NextTurn(commands);
                    Advance(11, 4);
                    Run(commands, new MoveAndEscapeCommand(leader.Id, new GridCoord(13, 4)));
                    break;
            }
            Assert.AreEqual(BattleOutcomeType.PlayerVictory, battle.Turns.CurrentOutcome.OutcomeType);
            return battle;
        }

        private BattleSettlementReport Settle(BattleContext battle) =>
            BattleSettlementService.ApplyVictorySettlement(campaign, prep, battle, 0);

        private void ExpectNoSettlement(BattleContext battle, PrepSessionState session)
        {
            string before = Snapshot();
            int gold = campaign.Gold;
            try { BattleSettlementService.ApplyVictorySettlement(campaign, session, battle, 0); }
            catch (InvalidOperationException) { /* Rejection is allowed. */ }
            Assert.AreEqual(gold, campaign.Gold, $"Settling {session.Stage.Id} ({battle.Turns.CurrentOutcome.OutcomeType}) " +
                $"left the campaign on {campaign.CurrentStageId} with {campaign.ShopPurchasedCounts.Count} quota records.");
            Assert.AreEqual(before, Snapshot());
        }

        [TestCase(1, 400, 0)]
        [TestCase(2, 600, 300)]
        [TestCase(3, 800, 400)]
        [TestCase(4, 1000, 0)]
        [TestCase(5, 1200, 600)]
        public void RealVictory_SeparatesMapGoldAndClearRewardExactlyOnce(int chapter, int reward, int loot)
        {
            StartChapter(chapter);
            Assert.AreEqual(500, shop.Gold);
            Assert.AreEqual(reward, prep.Stage.ClearGoldReward);
            Buy(ItemShop, Potion);
            var battle = Win();
            Assert.AreEqual(200, campaign.Gold);
            Assert.AreEqual(loot, battle.MapEvents.Loot.EarnedGold);
            var report = Settle(battle);
            Assert.AreEqual(chapter, report.ClearedStageId);
            Assert.AreEqual(reward, report.ClearGoldReward);
            Assert.AreEqual(loot, report.EarnedGold);
            Assert.AreEqual(200 + reward + loot, report.TotalGold);
            Assert.AreEqual(report.TotalGold, campaign.Gold);
            Assert.AreEqual(chapter < 5 ? chapter + 1 : 0, report.NextStageId);
            ExpectNoSettlement(battle, prep);
        }

        private void OpenNextChapter()
        {
            OpenPrep();
            // Chapter 2 deploys one additional ally. Resize the carried-over deck.
            if (prep.CurrentCustomCardIds.Count != LubanDeckbuilderService.GetRequiredCustomCount(prep.DeployedCount))
            {
                campaign.PresetStore.SavePreset(prep.CommanderId, LubanDeckbuilderService.BuildDefaultCustomDeck(
                    prep.CommanderId, prep.GetDeployedCharacterIdList(), campaign.CampaignXpCap));
                OpenPrep();
            }
        }

        [Test]
        public void Campaign_FourConsecutiveVictoriesRestockBothShopsAndUnlockGoods()
        {
            Sell(ItemShop, Sale(ItemShop, Seal), 1000, quantity: 2);
            Sell(Armory, Sale(Armory, Sword), 250);
            for (int chapter = 1; chapter <= 5; chapter++)
            {
                Assert.AreEqual(chapter, campaign.CurrentStageId);
                Assert.AreEqual(chapter, campaign.ShopStockStageId);
                Assert.IsEmpty(campaign.ShopPurchasedCounts);
                int limit = chapter == 1 ? 1 : chapter == 5 ? 3 : 2;
                Assert.AreEqual(limit, Offer(ItemShop, Salve).RemainingStock);
                foreach (int id in new[] { Seal, BowManual, AxeManual, TomeManual })
                    Assert.AreEqual(chapter >= 2, shop.GetCatalog(ItemShop).Any(e => e.ConfigId == id));
                Assert.AreEqual(chapter >= 3, shop.GetCatalog(Armory).Any(e => e.ConfigId == Reaver));
                if (chapter >= 3) Assert.AreEqual(1, Offer(Armory, Reaver).RemainingStock);
                if (chapter == 5) break;
                Buy(ItemShop, Salve);
                if (chapter >= 3)
                {
                    Buy(Armory, Reaver);
                    Sell(Armory, Sale(Armory, Reaver), 900);
                }
                Assert.IsNotEmpty(campaign.ShopPurchasedCounts);
                var previous = shop;
                int gold = campaign.Gold;
                var report = Settle(Win());
                Assert.AreEqual(gold + report.EarnedGold + report.ClearGoldReward, campaign.Gold);
                Assert.AreEqual(chapter + 1, campaign.ShopStockStageId);
                Assert.IsEmpty(campaign.ShopPurchasedCounts);
                Assert.IsEmpty(previous.GetCatalog(Armory));
                OpenNextChapter();
            }
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, campaign.CompletedStageIds);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PendingMapGold_OngoingOrDefeatedNeverPays(bool defeat)
        {
            StartChapter(2);
            var battle = Launch();
            var commands = new BattleCommandProcessor(battle);
            VisitMill(battle, commands);
            if (defeat)
            {
                var hero = Player(battle, Hero);
                hero.ApplyDamage(hero.CurHP);
                Run(commands, new EndPhaseCommand());
            }
            Assert.AreEqual(defeat ? BattleOutcomeType.PlayerDefeat : BattleOutcomeType.None,
                battle.Turns.CurrentOutcome.OutcomeType);
            ExpectNoSettlement(battle, prep);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WaitingWithLivingBoss_CannotGrantClearGold(bool scenarioMap)
        {
            var battle = prep.BuildFinalBattleContext(new BattleMap(12, 10, scenarioMap), 7);
            var hero = Player(battle, Hero);
            Run(new BattleCommandProcessor(battle), new MoveAndWaitCommand(hero.Id, hero.CurGrid));
            Assert.IsTrue(hero.HasActed);
            Assert.IsTrue(battle.Units.AllUnits.Any(u => u.IsBoss && u.IsOnBoard));
            Assert.AreEqual(BattleOutcomeType.None, battle.Turns.CurrentOutcome.OutcomeType);
            ExpectNoSettlement(battle, prep);
        }

        [Test]
        public void LateVictory_CannotPayAgainOrRollBackChapterThreeStock()
        {
            var oldPrep = prep;
            var late = Win();
            Settle(Win());
            OpenNextChapter();
            Settle(Win());
            OpenNextChapter();
            Assert.AreEqual(3, campaign.CurrentStageId);
            Buy(Armory, Reaver);
            Assert.Zero(Offer(Armory, Reaver).RemainingStock);
            ExpectNoSettlement(late, oldPrep);
        }

        [Test]
        public void ForeignCampaignVictory_CannotCreditAnotherRoster()
        {
            var otherPrep = prep;
            var otherBattle = Win();
            StartChapter(1);
            Buy(Armory, Sword);
            ExpectNoSettlement(otherBattle, otherPrep);
        }

        [Test]
        public void UnboundSkirmishVictory_CannotClaimChapterReward()
        {
            var scene = Launch();
            var skirmish = new BattleContext(scene.Map, scene.Units, new SeededBattleRandom(7),
                new BattleTurnController(scene.Units));
            foreach (var enemy in skirmish.Units.AllUnits.Where(u => u.Fac == Faction.Enemy))
                enemy.ApplyDamage(enemy.CurHP);
            Run(new BattleCommandProcessor(skirmish), new EndPhaseCommand());
            Assert.IsNull(skirmish.Stage);
            Assert.AreEqual(BattleOutcomeType.PlayerVictory, skirmish.Turns.CurrentOutcome.OutcomeType);
            ExpectNoSettlement(skirmish, prep);
        }

        [Test]
        public void SubstituteObjective_KillingBossAloneCannotEarnRoutReward()
        {
            StartChapter(2);
            var chapter = Launch();
            var simulation = new BattleContext(new BattleMap(12, 10), chapter.Units, new SeededBattleRandom(7),
                new BattleTurnController(chapter.Units), new DefeatBossBattleObjective(), stage: prep.Stage);
            var boss = simulation.Units.AllUnits.Single(u => u.IsBoss);
            boss.ApplyDamage(boss.CurHP);
            Run(new BattleCommandProcessor(simulation), new EndPhaseCommand());
            Assert.AreEqual(BattleOutcomeType.PlayerVictory, simulation.Turns.CurrentOutcome.OutcomeType);
            Assert.IsFalse(chapter.Objective.GetProgress(simulation).IsSatisfied);
            int gold = campaign.Gold;
            try { Assert.AreEqual(0, Settle(simulation).ClearGoldReward); }
            catch (InvalidOperationException) { /* Explicit rejection is also safe. */ }
            Assert.AreEqual(gold, campaign.Gold);
        }

        [TestCase(1, 400)]
        [TestCase(2, 900)]
        public void Settlement_OverflowIsAtomicAndRetryAtLimitSucceeds(int chapter, int income)
        {
            StartChapter(chapter);
            campaign.Gold = int.MaxValue;
            Buy(ItemShop, Salve);
            campaign.Gold = int.MaxValue - income + 1;
            var battle = Win();
            var before = Snapshot();
            Assert.Throws<OverflowException>(() => Settle(battle));
            Assert.AreEqual(before, Snapshot());
            campaign.Gold--;
            var report = Settle(battle);
            Assert.AreEqual(int.MaxValue, report.TotalGold);
            Assert.AreEqual(int.MaxValue, campaign.Gold);
        }

        [Test]
        public void Settlement_FullWeaponStackCannotConsumeVictoryOrCreditGold()
        {
            Warehouse.AddWeapon(Axe, int.MaxValue - Warehouse.GetWeaponCount(Axe));
            var battle = Win();
            string before = Snapshot();
            Assert.Throws<OverflowException>(() => Settle(battle));
            Assert.AreEqual(before, Snapshot());
            Assert.IsTrue(Warehouse.TryTakeWeapon(Axe));
            Assert.AreEqual(900, Settle(battle).TotalGold);
            Assert.AreEqual(int.MaxValue, Warehouse.GetWeaponCount(Axe));
        }

        [Test]
        public void Settlement_SamePotionFromChestAndClearMustFitTogether()
        {
            StartChapter(4);
            campaign.Gold = 2000;
            for (int i = 0; i < 3; i++) Buy(ItemShop, Potion, 1, UnitBag, Mage);
            Warehouse.AddItem(Potion, int.MaxValue - 1 - Warehouse.GetItemCount(Potion));
            var battle = Launch();
            var commands = new BattleCommandProcessor(battle);
            Run(commands, new MoveAndInteractCommand(Player(battle, Mage).Id, new GridCoord(3, 1), 402, -1));
            CollectionAssert.AreEqual(new[] { Potion }, battle.MapEvents.Loot.PendingConvoyItems);
            for (int i = 0; i < 6; i++) NextTurn(commands);
            Assert.AreEqual(BattleOutcomeType.PlayerVictory, battle.Turns.CurrentOutcome.OutcomeType);
            string before = Snapshot();
            Assert.Throws<OverflowException>(() => Settle(battle));
            Assert.AreEqual(before, Snapshot());
            Assert.IsTrue(Warehouse.TryTakeItem(Potion));
            Assert.AreEqual(2100, Settle(battle).TotalGold);
            Assert.AreEqual(int.MaxValue, Warehouse.GetItemCount(Potion));
        }

        #endregion

        #region Equipment preview and item applicability

        private static void Compare(string stat, ShopStatComparison actual, int current, int preview)
        {
            Assert.AreEqual(current, actual.Current, stat + " current");
            Assert.AreEqual(preview, actual.Preview, stat + " preview");
            Assert.AreEqual(preview - current, actual.Delta, stat + " delta");
        }

        private static void CompareLabel(ShopLabelComparison actual, string current, string preview)
        {
            Assert.AreEqual(current, actual.Current);
            Assert.AreEqual(preview, actual.Preview);
            Assert.AreEqual(current != preview, actual.Changed);
            Assert.AreEqual(current == preview ? "" : $"{current} → {preview}", actual.Delta);
        }

        // Only two units, plain ground, matching weapon categories. Keep conditional
        // combat modifiers separate from the displayed raw stats.
        private static CombatForecastResult Forecast(BattleUnit attacker, out BattleUnit enemy)
        {
            var weapon = attacker.EquippedWeapon;
            var grid = new GridCoord(attacker.CurGrid.x + weapon.MinRange, attacker.CurGrid.y);
            enemy = new BattleUnit(new UnitId(99), Faction.Enemy, "Target", 1,
                new UnitClassProfile("Target", weapon.Category, 0),
                new WeaponProfile("Counter", weapon.Category, weapon.DamageType, 4, 70, 15, 1, 2),
                UnitStats.Create(70, 7, 3, 7, 2, 5, 10, 2), grid);
            var map = new BattleMap(12, 10);
            var units = new BattleUnitController();
            Assert.AreSame(attacker, units.AddUnit(attacker, map));
            Assert.AreSame(enemy, units.AddUnit(enemy, map));
            var duel = new BattleContext(map, units, new SeededBattleRandom(7), new BattleTurnController(units));
            Assert.IsTrue(CombatForecastQuery.TryCalculate(duel, attacker, enemy, attacker.CurGrid, out var result));
            Assert.AreEqual(WeaponTriangleOutcome.Neutral, result.AttackerTriangleOutcome);
            Assert.IsTrue(result.CanCounter);
            return result;
        }

        private static void CheckPanel(BattleUnit unit, StatBlock9Runtime stats, int trauma, int plainBonus)
        {
            var w = Config.Weapon.Get(unit.EquippedWeapon.ConfigWeaponId);
            bool magic = w.DamageType == DamageTypeCfg.Magical;
            Assert.AreEqual(magic ? DamageType.Magical : DamageType.Physical, unit.EquippedWeapon.DamageType);
            Assert.AreEqual(trauma, unit.GetStatusSum(UnitStatusType.AllStatsDelta));
            int average = (stats.Dex + stats.Lck) / 2;
            int atk = Math.Max(0, (magic ? stats.Matk : stats.Patk) + w.Might + trauma);
            int hit = Math.Max(0, w.Hit + (magic ? average : stats.Dex) + trauma);
            int crit = Math.Max(0, w.Crit + average + trauma);
            int speed = Math.Max(0, stats.Spd - Math.Max(0, w.Weight - stats.Build) + trauma);
            int dodge = Math.Max(0, stats.Lck + trauma);
            Assert.AreEqual(atk, unit.GetAttackPower(null));
            Assert.AreEqual(hit, unit.GetPanelHit());
            Assert.AreEqual(crit, unit.GetPanelCrit());
            Assert.AreEqual(speed, unit.GetAttackSpeed());
            Assert.AreEqual(dodge, unit.GetCritAvoid());
            Assert.AreEqual(speed + w.Avoid, unit.GetPanelAvoid(DamageType.Physical));

            var result = Forecast(unit, out var enemy);
            var type = unit.EquippedWeapon.DamageType;
            Assert.AreEqual(atk + plainBonus, result.AttackerCalculationBasis.AttackPowerWithFlatMods);
            Assert.AreEqual(Math.Max(0, atk + plainBonus - enemy.GetEffectiveDefense(type)), result.AttackerForecast.Damage);
            Assert.AreEqual(Math.Clamp(hit - enemy.GetPanelAvoid(type), 0, 100), result.AttackerForecast.HitChance);
            Assert.AreEqual(Math.Clamp(crit - enemy.GetCritAvoid(), 0, 100), result.AttackerForecast.CritChance);
            Assert.AreEqual(speed - enemy.GetAttackSpeed() >= CombatForecastQuery.FollowUpSpeedThreshold,
                result.AttackerForecast.CanFollowUp);
            Assert.AreEqual(enemy.GetPanelHit() - unit.GetPanelAvoid(type), result.DefenderForecast.HitChance);
            Assert.AreEqual(Math.Max(0, enemy.GetPanelCrit() - dodge), result.DefenderForecast.CritChance);
        }

        private void CheckPreview(int owner, int candidate, bool injured, int plainBonus = 0)
        {
            var u = Unit(owner);
            u.SetTrauma(injured);
            campaign.Gold = 5000;
            var current = Player(Launch(), owner);
            string before = Snapshot();
            var p = PrepShopService.ComputeWeaponEquipPreview(u, Config.Weapon.Get(candidate));
            Assert.AreEqual(before, Snapshot());
            Assert.IsTrue(p.CanEquip, p.EquipReason);
            Assert.IsTrue(p.HasCurrentWeapon);
            Assert.AreEqual(current.EquippedWeapon.ConfigWeaponId, p.CurrentWeapon.Id);
            Buy(Armory, candidate, 1, UnitBagAndEquip, owner);
            var next = Player(Launch(), owner);
            Assert.AreEqual(candidate, next.EquippedWeapon.ConfigWeaponId);
            Assert.AreEqual(u.CurrentClassId, next.ClassConfigId);
            CollectionAssert.AreEqual(u.EquippedCrossClassPassiveIds, next.EquippedPassiveIds);
            CheckPanel(current, u.CurrentStats, injured ? -2 : 0, plainBonus);
            CheckPanel(next, u.CurrentStats, injured ? -2 : 0, plainBonus);
            Compare("Atk", p.Atk, current.GetAttackPower(null), next.GetAttackPower(null));
            Compare("Hit", p.Hit, current.GetPanelHit(), next.GetPanelHit());
            Compare("Crit", p.Crit, current.GetPanelCrit(), next.GetPanelCrit());
            Compare("AS", p.AttackSpeed, current.GetAttackSpeed(), next.GetAttackSpeed());
            Compare("Ddg", p.Dodge, current.GetCritAvoid(), next.GetCritAvoid());
            Compare("Weight", p.Weight, current.EquippedWeapon.Weight, next.EquippedWeapon.Weight);
            // Same incoming type as the unit detail panel and the mirror counterattack.
            Compare("Avo", p.Avoid, current.GetPanelAvoid(current.EquippedWeapon.DamageType),
                next.GetPanelAvoid(next.EquippedWeapon.DamageType));
        }

        [TestCase(Hero, Lance, false)]
        [TestCase(Hero, Lance, true)]
        [TestCase(Gunner, Sword, false)]
        [TestCase(Ranger, Reaver, false)]
        [TestCase(Ranger, Reaver, true)]
        public void PhysicalPreview_MatchesActualEquipmentAndForecast(int owner, int candidate, bool injured)
        {
            StartChapter(3);
            if (owner == Hero) Assert.IsTrue(Unit(Hero).TryPromoteWeaponToPrimary(1));
            if (owner == Ranger)
            {
                Assert.AreEqual(Unit(owner).CurrentStats.Build, Config.Weapon.Get(Bow).Weight);
                Assert.Greater(Config.Weapon.Get(candidate).Weight, Unit(owner).CurrentStats.Build);
            }
            CheckPreview(owner, candidate, injured);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FirePreview_MatchesMagePanelAndMagicCounter(bool injured)
        {
            Assert.AreNotEqual(Unit(Mage).CurrentStats.Patk, Unit(Mage).CurrentStats.Matk);
            CheckPreview(Mage, Fire, injured);
        }

        [Test]
        public void HybridPreview_SwordToFireSwitchesToMagicStats()
        {
            // A save with Sword learned by the mage permits the real advanced class 205.
            var data = JSON.Parse(CampaignSaveSerializer.Serialize(campaign));
            var mage = data["characters"].Children.Single(c => c["characterId"].AsInt == Mage);
            mage["profs"].Add((int)WeaponCategoryCfg.Sword);
            Load(data);
            Unit(Mage).AddExp(900, out _);
            Reclass(Mage, 205);
            Buy(Armory, Sword, 1, UnitBagAndEquip, Mage);
            var p = PrepShopService.ComputeWeaponEquipPreview(Unit(Mage), Config.Weapon.Get(Fire));
            CompareLabel(p.RangeLabel, "1", "1-2");
            Assert.AreNotEqual(0, p.Atk.Delta);
            CheckPreview(Mage, Fire, true);
        }

        [Test]
        public void CrossClassMastery_PlainTerrainBonusIsAppliedOnceInForecast()
        {
            StartChapter(3);
            Reclass(Hero, 105);
            Unit(Hero).AddClassMasteryExp(60);
            Reclass(Hero, 102);
            Assert.IsTrue(Unit(Hero).TryToggleCrossClassPassive(12, out string reason), reason);
            CollectionAssert.Contains(Unit(Hero).EquippedCrossClassPassiveIds, 12);
            CheckPreview(Hero, Reaver, true, plainBonus: 3);
        }

        [Test]
        public void Preview_EffectivenessRangeAndGreyCandidateAreReadOnly()
        {
            string before = Snapshot();
            var p = PrepShopService.ComputeWeaponEquipPreview(Unit(Ranger), Config.Weapon.Get(RoyalBlade));
            Assert.IsFalse(p.CanEquip);
            Assert.AreEqual("专属限定", p.EquipReason);
            CompareLabel(p.RangeLabel, "2", "1");
            CompareLabel(p.EffLabel, "飞行×3", "重甲×2");
            Compare("Avo", p.Avoid, 10, 15);
            var same = PrepShopService.ComputeWeaponEquipPreview(Unit(Gunner), Config.Weapon.Get(Crossbow));
            CompareLabel(same.RangeLabel, "1-2", "1-2");
            CompareLabel(same.EffLabel, "—", "—");
            Assert.AreEqual(before, Snapshot());
        }

        private void CheckItem(int owner, int id, bool canUse, string status, int count = 0)
        {
            var before = Snapshot();
            var result = PrepShopService.ComputeItemApplicability(Unit(owner), Config.Item.Get(id));
            Assert.AreEqual(canUse, result.CanUse, status);
            Assert.AreEqual(status, result.Status);
            Assert.AreEqual(count, result.CarriedCount);
            Assert.AreEqual(before, Snapshot());
        }

        [Test]
        public void Salve_TracksTraumaAndActualCure()
        {
            CheckItem(Hero, Salve, false, "健康");
            Unit(Hero).SetTrauma(true);
            CheckItem(Hero, Salve, true, "创伤中");
            Assert.IsTrue(Unit(Hero).TryCureTraumaWithItem(Salve, Warehouse, out _));
            CheckItem(Hero, Salve, false, "健康");
        }

        [Test]
        public void Manual_AgreesWithLearningAlreadyKnownAndForbidden()
        {
            CheckItem(Hero, AxeManual, true, "可学习");
            Assert.IsTrue(Unit(Hero).TryLearnProficiencyFromManual(AxeManual, Warehouse, out _));
            CheckItem(Hero, AxeManual, false, "已掌握");
            CheckItem(Ranger, BowManual, false, "已掌握");
            CheckItem(Hero, TomeManual, false, "禁修");
            string before = Snapshot();
            Assert.IsFalse(Unit(Ranger).TryLearnProficiencyFromManual(BowManual, Warehouse, out _));
            Assert.IsFalse(Unit(Hero).TryLearnProficiencyFromManual(TomeManual, Warehouse, out _));
            Assert.AreEqual(before, Snapshot());
        }

        [Test]
        public void Seal_DistinguishesLevelProficiencyAndRealPromotion()
        {
            Unit(Hero).AddExp(899, out _);
            CheckItem(Hero, Seal, false, "等级不足");
            Unit(Hero).AddExp(1, out _);
            CheckItem(Hero, Seal, false, "资质不足");
            Assert.IsTrue(Unit(Hero).TryLearnProficiencyFromManual(AxeManual, Warehouse, out _));
            CheckItem(Hero, Seal, true, "当前可晋升");
            Assert.IsTrue(Unit(Hero).EvaluateReclass(201, Warehouse).CanReclass);
            Reclass(Hero, 201);
            CheckItem(Hero, Seal, false, "资质不足");
        }

        [Test]
        public void Potion_CountsOnlyCarriedBottlesAndTracksBagSales()
        {
            CheckItem(Hero, Potion, true, "随身伤药 ×1", 1);
            Sell(ItemShop, Sale(ItemShop, Potion, Hero), 150, Hero);
            CheckItem(Hero, Potion, true, "随身伤药 ×0");
            Buy(ItemShop, Potion, 1, UnitBag, Hero);
            Buy(ItemShop, Potion, 1, UnitBag, Hero);
            CheckItem(Hero, Potion, true, "随身伤药 ×2", 2);
            CheckItem(Ranger, Potion, true, "随身伤药 ×1", 1);
        }

        [TestCase(Seal)]
        [TestCase(AxeManual)]
        [TestCase(Salve)]
        public void PrepOnlyPurchase_SurvivesDeploymentWithoutBecomingBattleMedicine(int id)
        {
            StartChapter(2);
            campaign.Gold = 3000;
            Buy(ItemShop, id, 1, UnitBag, Hero);
            var battle = Win();
            var hero = Player(battle, Hero);
            var entry = hero.Inventory.Single(i => i.Consumable?.ConfigItemId == id);
            Assert.AreEqual(ConsumableEffectKind.CarryOnly, entry.Consumable.EffectKind);
            Settle(battle);
            OpenNextChapter();
            Assert.AreEqual(1, Unit(Hero).ConsumableItemIds.Count(c => c == id));
            Sell(ItemShop, Sale(ItemShop, id, Hero), Config.Item.Get(id).Price / 2, Hero);
            CollectionAssert.AreEqual(new[] { Potion }, Unit(Hero).ConsumableItemIds);
        }

        #endregion
    }
}
