using FE.Core.Config;

namespace FE.Core
{
    public enum PrepShopKind { Armory = 1, ItemShop = 2 }
    public enum PrepShopAction { Buy = 1, Sell = 2 }
    public enum ShopBuyDestination { Convoy = 1, UnitBag = 2, UnitBagAndEquip = 3 }

    public abstract class ShopEntry
    {
        public WeaponConfig Weapon { get; }
        public ItemConfig Item { get; }
        public ShopGoodsKindCfg GoodsKind => Weapon != null ? ShopGoodsKindCfg.Weapon : ShopGoodsKindCfg.Item;
        public int ConfigId => Weapon?.Id ?? Item.Id;
        public string Name => Weapon?.Name ?? Item.Name;
        public int UnitPrice { get; }

        internal ShopEntry(WeaponConfig weapon, ItemConfig item, int price)
        {
            Weapon = weapon;
            Item = item;
            UnitPrice = price;
        }
    }

    public sealed class ShopCatalogEntry : ShopEntry
    {
        public int MaxStock { get; }
        public int RemainingStock { get; }
        public int ConvoyOwnedCount { get; }
        public long TotalArmyOwnedCount { get; }

        internal ShopCatalogEntry(WeaponConfig weapon, ItemConfig item, int stock, int remaining,
            int convoyCount, long armyCount) : base(weapon, item, weapon?.Price ?? item.Price)
        {
            MaxStock = stock;
            RemainingStock = remaining;
            ConvoyOwnedCount = convoyCount;
            TotalArmyOwnedCount = armyCount;
        }
    }

    public sealed class ShopSellableEntry : ShopEntry
    {
        /// <summary>传给 TrySell 的本次清单索引，交易后应刷新清单。</summary>
        public int EntryIndex { get; }
        /// <summary>角色 WeaponIds 或 Consumables 中的索引，运输队为 -1。</summary>
        public int SlotIndex { get; }
        public int Quantity { get; }
        public int RemainingUses { get; }
        public bool IsEquipped { get; }
        public string LockReason { get; }
        public bool IsLocked => LockReason.Length != 0;

        internal ShopSellableEntry(WeaponConfig weapon, ItemConfig item, int price, int index, int slot,
            int quantity, int uses, bool equipped, string reason) : base(weapon, item, price)
        {
            EntryIndex = index;
            SlotIndex = slot;
            Quantity = quantity;
            RemainingUses = uses;
            IsEquipped = equipped;
            LockReason = reason;
        }
    }

    public readonly struct ShopStatComparison
    {
        public int Current { get; }
        public int Preview { get; }
        public int Delta => Preview - Current;

        internal ShopStatComparison(int current, int preview)
        {
            Current = current;
            Preview = preview;
        }
    }

    public readonly struct ShopLabelComparison
    {
        public string Current { get; }
        public string Preview { get; }
        public bool Changed => Current != Preview;
        public string Delta => Changed ? $"{Current} → {Preview}" : string.Empty;

        internal ShopLabelComparison(string current, string preview)
        {
            Current = current;
            Preview = preview;
        }
    }

    public sealed class WeaponEquipPreview
    {
        public bool CanEquip { get; }
        public string EquipReason { get; }
        public WeaponConfig CurrentWeapon { get; }
        public bool HasCurrentWeapon => CurrentWeapon != null;
        public ShopStatComparison Atk { get; }
        public ShopStatComparison Hit { get; }
        public ShopStatComparison Crit { get; }
        public ShopStatComparison AttackSpeed { get; }
        public ShopStatComparison Avoid { get; }
        public ShopStatComparison Dodge { get; }
        public ShopLabelComparison EffLabel { get; }
        public ShopLabelComparison RangeLabel { get; }
        public ShopStatComparison Weight { get; }

        internal WeaponEquipPreview(CharacterProgressionState unit, WeaponConfig current, WeaponConfig candidate,
            BattleUnit panel)
        {
            CanEquip = unit.CanEquipWeapon(candidate, out string reason);
            EquipReason = reason;
            CurrentWeapon = current;
            WeaponProfile before = current == null ? null : LubanBattleFactory.CreateWeaponProfile(current);
            WeaponProfile after = panel.EquippedWeapon;
            Atk = new(before == null ? 0 : panel.GetAttackPower(null, before), panel.GetAttackPower(null, after));
            Hit = new(before == null ? 0 : panel.GetPanelHit(before), panel.GetPanelHit(after));
            Crit = new(before == null ? 0 : panel.GetPanelCrit(before), panel.GetPanelCrit(after));
            AttackSpeed = new(before == null ? 0 : panel.GetAttackSpeed(before), panel.GetAttackSpeed(after));
            Avoid = new(before == null ? 0 : panel.GetPanelAvoid(DamageType.Physical, null, before),
                panel.GetPanelAvoid(DamageType.Physical, null, after));
            Dodge = new(before == null ? 0 : panel.GetCritAvoid(), panel.GetCritAvoid());
            Weight = new(before?.Weight ?? 0, after.Weight);
            EffLabel = new(Effectiveness(current), Effectiveness(candidate));
            RangeLabel = new(Range(before), Range(after));
        }

        private static string Range(WeaponProfile weapon) => weapon == null ? "—" :
            weapon.MinRange == weapon.MaxRange ? weapon.MinRange.ToString() : $"{weapon.MinRange}-{weapon.MaxRange}";

        private static string Effectiveness(WeaponConfig weapon)
        {
            if (weapon == null || weapon.EffectiveMoves.Count == 0) return "—";
            var labels = weapon.EffectiveMoves.ConvertAll(move => move switch
            {
                MovementTypeCfg.Foot => "步行",
                MovementTypeCfg.Cavalry => "骑马",
                MovementTypeCfg.Flying => "飞行",
                MovementTypeCfg.Armored => "重甲",
                _ => move.ToString()
            });
            return string.Join("/", labels) + $"×{weapon.EffectiveMult}";
        }
    }

    public readonly struct ItemApplicability
    {
        public bool CanUse { get; }
        public string Status { get; }
        public int CarriedCount { get; }

        internal ItemApplicability(bool canUse, string status, int carriedCount)
        {
            CanUse = canUse;
            Status = status;
            CarriedCount = carriedCount;
        }
    }
}
