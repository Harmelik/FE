using System;
using System.Collections.Generic;
using System.Linq;
using FE.Core.Config;
using Data = FE.Core.Config.Config;

namespace FE.Core
{
    /// <summary>绑定同一战役、关卡和阵容，成功交易后刷新备战校验。</summary>
    public sealed class PrepShopSession
    {
        private readonly PrepSessionState prep;
        private readonly CampaignProgressState campaign;
        public int Gold => campaign.Gold;
        private bool IsCurrent => prep.Stage.Id == campaign.CurrentStageId;

        internal PrepShopSession(PrepSessionState prep, CampaignProgressState campaign)
        {
            this.prep = prep;
            this.campaign = campaign;
        }

        public IReadOnlyList<ShopCatalogEntry> GetCatalog(PrepShopKind shopKind) => IsCurrent
            ? PrepShopService.GetCatalog(campaign, prep.Stage, shopKind) : Array.Empty<ShopCatalogEntry>();

        public IReadOnlyList<ShopSellableEntry> GetSellableEntries(int? characterId, PrepShopKind shopKind) => IsCurrent
            ? PrepShopService.GetSellableEntries(campaign, characterId, shopKind) : Array.Empty<ShopSellableEntry>();

        public bool TryBuy(PrepShopKind shopKind, int configId, int quantity, ShopBuyDestination destination,
            int? targetCharacterId, out string message)
        {
            if (!PrepShopService.TryBuy(campaign, prep.Stage, shopKind, configId, quantity, destination,
                targetCharacterId, out message)) return false;
            prep.Revalidate();
            return true;
        }

        public bool TrySell(PrepShopKind shopKind, int? sourceCharacterId, int entryIndex, int quantity, out string message)
        {
            message = "备战章节已变更。";
            if (!IsCurrent || !PrepShopService.TrySell(campaign, shopKind, sourceCharacterId,
                entryIndex, quantity, out message)) return false;
            prep.Revalidate();
            return true;
        }
    }

    public static class PrepShopService
    {
        private static string StockKey(PrepShopKind shop, int id) =>
            shop == PrepShopKind.Armory ? $"W:{id}" : $"I:{id}";

        private static bool Restricted(WeaponConfig weapon, ItemConfig item) =>
            (weapon?.Price ?? item.Price) <= 0 || weapon?.ExclusiveCharacterIds.Count > 0;

        public static IReadOnlyList<ShopCatalogEntry> GetCatalog(
            CampaignProgressState campaign, StageConfig stage, PrepShopKind shopKind)
        {
            var entries = new List<ShopCatalogEntry>();
            if (campaign == null || stage == null) return entries;

            var roster = campaign.RosterState;
            var seen = new HashSet<int>();
            foreach (var row in stage.ShopStocks)
            {
                if (row == null || row.ConfigId <= 0 || row.Stock == 0 || row.Stock < -1) continue;
                int id = row.ConfigId;
                WeaponConfig weapon = null;
                ItemConfig item = null;
                if (shopKind == PrepShopKind.Armory && row.GoodsKind == ShopGoodsKindCfg.Weapon)
                {
                    if (!Data.Weapon.TryGet(id, out weapon)) continue;
                }
                else if (shopKind == PrepShopKind.ItemShop && row.GoodsKind == ShopGoodsKindCfg.Item)
                {
                    if (!Data.Item.TryGet(id, out item)) continue;
                }
                else continue;
                if (Restricted(weapon, item) || !seen.Add(id)) continue;

                int purchased = 0;
                if (campaign.ShopStockStageId == stage.Id)
                    campaign.ShopPurchasedCounts.TryGetValue(StockKey(shopKind, id), out purchased);
                int remaining = row.Stock == -1 ? -1 : Math.Max(0, row.Stock - Math.Max(0, purchased));
                int convoy = weapon != null ? roster.Convoy.GetWeaponCount(id) : roster.Convoy.GetItemCount(id);
                long army = convoy;
                foreach (var unit in roster.Characters.Values)
                    army += (weapon != null ? unit.WeaponIds : unit.ConsumableItemIds).Count(x => x == id);
                entries.Add(new ShopCatalogEntry(weapon, item, row.Stock, remaining, convoy, army));
            }
            return entries;
        }

        private static int SellPrice(WeaponConfig weapon, ItemConfig item, int uses)
        {
            if (Restricted(weapon, item)) return 0;
            int rate = Math.Clamp(Data.GlobalConst?.ShopSellRatePercent ?? 50, 0, 100);
            long scaled = (long)(weapon?.Price ?? item.Price) * rate;
            if (item != null && item.UsableInBattle && item.MaxUses > 0)
            {
                // Divide only after weighting. The quotient/remainder split also
                // keeps int.MaxValue prices and charge counts within Int64.
                int remaining = Math.Clamp(uses, 0, item.MaxUses);
                scaled = scaled / item.MaxUses * remaining + scaled % item.MaxUses * remaining / item.MaxUses;
            }
            return (int)(scaled / 100);
        }

        public static IReadOnlyList<ShopSellableEntry> GetSellableEntries(
            CampaignProgressState campaign, int? characterId, PrepShopKind shopKind)
        {
            var entries = new List<ShopSellableEntry>();
            if (campaign == null) return entries;
            var roster = campaign.RosterState;
            CharacterProgressionState unit = null;
            if (characterId.HasValue && (characterId.Value <= 0 ||
                !roster.Characters.TryGetValue(characterId.Value, out unit))) return entries;

            void Add(WeaponConfig weapon, ItemConfig item, int quantity, int uses,
                int slot = -1, bool equipped = false, bool onlyWeapon = false)
            {
                string reason = Restricted(weapon, item) ? "专属禁售" : onlyWeapon ? "唯一武器" : string.Empty;
                entries.Add(new ShopSellableEntry(weapon, item, SellPrice(weapon, item, uses),
                    entries.Count, slot, quantity, uses, equipped, reason));
            }

            if (unit == null)
            {
                var convoy = roster.Convoy;
                if (shopKind == PrepShopKind.Armory)
                {
                    foreach (var pair in convoy.GetWeaponEntries())
                        if (Data.Weapon.TryGet(pair.Key, out var weapon)) Add(weapon, null, pair.Value, 0);
                }
                else if (shopKind == PrepShopKind.ItemShop)
                {
                    foreach (var pair in convoy.GetItemEntries())
                    {
                        if (!Data.Item.TryGet(pair.Key, out var item)) continue;
                        foreach (var stack in convoy.GetItemStacks(item.Id, Math.Max(1, item.MaxUses)))
                            Add(null, item, stack.Value, stack.Key);
                    }
                }
            }
            else if (shopKind == PrepShopKind.Armory)
            {
                var weapons = unit.WeaponIds;
                int primary = unit.EquippedWeaponIndex;
                bool only = weapons.Count(unit.CanEquipWeaponId) == 1;
                for (int i = 0; i < weapons.Count; i++)
                    if (Data.Weapon.TryGet(weapons[i], out var weapon))
                        Add(weapon, null, 1, 0, i, i == primary, only && i == primary);
            }
            else if (shopKind == PrepShopKind.ItemShop)
            {
                var items = unit.Consumables;
                for (int i = 0; i < items.Count; i++)
                    if (Data.Item.TryGet(items[i].ItemId, out var item))
                        Add(null, item, 1, items[i].RemainingUses, i);
            }
            return entries;
        }

        public static WeaponEquipPreview ComputeWeaponEquipPreview(CharacterProgressionState unit, WeaponConfig candidate)
        {
            if (unit == null) throw new ArgumentNullException(nameof(unit));
            if (candidate == null) throw new ArgumentNullException(nameof(candidate));
            int index = unit.EquippedWeaponIndex;
            var current = index < 0 ? null : Data.Weapon.Get(unit.WeaponIds[index]);
            // A detached panel can measure even a greyed-out candidate. Actual
            // eligibility is always checked against the original progression state.
            var profile = LubanBattleFactory.CreateWeaponProfile(candidate);
            var panel = new BattleUnit(default, Faction.Player, candidate.Name, unit.Level,
                new UnitClassProfile("试装", profile.Category, 0), profile, unit.CurrentStats.ToUnitStats(), default);
            if (unit.HasTrauma) LubanBattleFactory.ApplyTrauma(panel);
            return new WeaponEquipPreview(unit, current, candidate, panel);
        }

        public static ItemApplicability ComputeItemApplicability(CharacterProgressionState unit, ItemConfig item)
        {
            if (unit == null || item == null) return new(false, "无效角色或道具", 0);
            int count = unit.ConsumableItemIds.Count(id => id == item.Id);
            switch (item.ItemType)
            {
                case ItemType.TraumaCure:
                    return new(unit.HasTrauma, unit.HasTrauma ? "创伤中" : "健康", count);
                case ItemType.ProfManual:
                    if (!Enum.TryParse(item.StrParam, true, out WeaponCategoryCfg category) ||
                        !Enum.IsDefined(typeof(WeaponCategoryCfg), category)) return new(false, "无效教材", count);
                    if (unit.HasProficiency(category)) return new(false, "已掌握", count);
                    if (unit.IsForbiddenProficiency(category)) return new(false, "禁修", count);
                    return new(true, "可学习", count);
                case ItemType.ClassSeal:
                    bool hasTarget = false, meetsLevel = false;
                    foreach (var target in Data.Class.List)
                    {
                        if (target.ReqSealItemId != item.Id || target.Id == unit.CurrentClassId) continue;
                        var check = unit.EvaluateReclass(target.Id, null);
                        hasTarget = true;
                        meetsLevel |= check.MeetsLevel;
                        if (check.MeetsLevel && check.MeetsProficiencies) return new(true, "当前可晋升", count);
                    }
                    return new(false, !hasTarget ? "无可晋升职业" : meetsLevel ? "资质不足" : "等级不足", count);
                default:
                    return new(item.UsableInBattle, $"随身{item.Name} ×{count}", count);
            }
        }

        public static bool TryBuy(CampaignProgressState campaign, StageConfig stage, PrepShopKind shopKind,
            int configId, int quantity, ShopBuyDestination destination, int? targetCharacterId, out string message)
        {
            if (campaign == null || stage == null || stage.Id != campaign.CurrentStageId)
                return Fail("当前战役与商店章节不符。", out message);
            if (quantity < 1) return Fail("购买数量至少为 1。", out message);
            var entry = GetCatalog(campaign, stage, shopKind).FirstOrDefault(e => e.ConfigId == configId);
            if (entry == null) return Fail("本店没有此商品。", out message);
            if (entry.RemainingStock >= 0 && quantity > entry.RemainingStock)
                return Fail("本章剩余库存不足。", out message);
            long cost = (long)entry.UnitPrice * quantity;
            if (cost > campaign.Gold) return Fail("军费不足。", out message);

            CharacterProgressionState unit = null;
            bool equip = destination == ShopBuyDestination.UnitBagAndEquip;
            if (destination == ShopBuyDestination.Convoy)
            {
                if (targetCharacterId.HasValue && !campaign.RosterState.Characters.ContainsKey(targetCharacterId.Value))
                    return Fail("未找到目标角色。", out message);
                if ((long)entry.ConvoyOwnedCount + quantity > int.MaxValue)
                    return Fail("运输队中该商品数量已达上限。", out message);
            }
            else if (destination == ShopBuyDestination.UnitBag || equip)
            {
                if (quantity != 1) return Fail("随身背包每次只能购买 1 件。", out message);
                if (targetCharacterId.GetValueOrDefault() <= 0 ||
                    !campaign.RosterState.Characters.TryGetValue(targetCharacterId.Value, out unit))
                    return Fail("未找到目标角色。", out message);
                if (unit.TotalInventoryCount >= BattleUnit.MaxInventoryCapacity)
                    return Fail("角色背包已满。", out message);
                if (equip && entry.Weapon == null) return Fail("只有武器可以立即装备。", out message);
                if (equip && !unit.CanEquipWeapon(entry.Weapon, out string reason))
                    return Fail($"无法装备《{entry.Name}》：{reason}。", out message);
            }
            else return Fail("无效的购买去向。", out message);

            if (unit == null)
            {
                var convoy = campaign.RosterState.Convoy;
                if (entry.Weapon != null) convoy.AddWeapon(configId, quantity);
                else convoy.AddItem(configId, quantity);
            }
            else if (entry.Weapon != null) unit.AddPurchasedWeapon(configId, equip);
            else unit.AddPurchasedItem(entry.Item);

            if (entry.MaxStock > 0)
                campaign.ShopPurchasedCounts[StockKey(shopKind, configId)] =
                    entry.MaxStock - entry.RemainingStock + quantity;
            campaign.Gold -= (int)cost;
            message = $"已购买《{entry.Name}》×{quantity}，花费 {cost}G。";
            return true;
        }

        public static bool TrySell(CampaignProgressState campaign, PrepShopKind shopKind,
            int? sourceCharacterId, int entryIndex, int quantity, out string message)
        {
            var entries = GetSellableEntries(campaign, sourceCharacterId, shopKind);
            if (entryIndex < 0 || entryIndex >= entries.Count) return Fail("无效的出售条目。", out message);
            var entry = entries[entryIndex];
            if (entry.IsLocked) return Fail(entry.LockReason, out message);
            if (quantity < 1 || quantity > entry.Quantity) return Fail("出售数量无效。", out message);
            long income = (long)entry.UnitPrice * quantity;
            long balance = campaign.Gold + income;
            if (balance > int.MaxValue) return Fail("交易后军费将超出上限。", out message);

            if (sourceCharacterId.HasValue)
            {
                var unit = campaign.RosterState.Characters[sourceCharacterId.Value];
                if (entry.Weapon != null) unit.RemoveWeaponAt(entry.SlotIndex);
                else unit.RemoveItemAt(entry.SlotIndex);
            }
            else
            {
                var convoy = campaign.RosterState.Convoy;
                bool removed = entry.Weapon != null
                    ? convoy.TryTakeWeapon(entry.ConfigId, quantity)
                    : convoy.TryTakeItemStack(entry.ConfigId, Math.Max(1, entry.Item.MaxUses), entry.RemainingUses, quantity);
                if (!removed) return Fail("运输队库存不足。", out message);
            }
            campaign.Gold = (int)balance;
            message = $"已出售《{entry.Name}》×{quantity}，获得 {income}G。";
            return true;
        }

        private static bool Fail(string reason, out string message)
        {
            message = reason;
            return false;
        }
    }
}
