using System;

namespace FE.Core
{
    public enum BattleItemKind
    {
        Weapon,
        Consumable
    }

    public enum ConsumableEffectKind
    {
        HealSelf,
        CarryOnly
    }

    /// <summary>
    /// Pure C# runtime snapshot of a consumable item definition.
    /// </summary>
    public sealed class ConsumableProfile
    {
        public string ItemId { get; }
        public int ConfigItemId { get; }
        public string DisplayName { get; }
        public string Description { get; }
        public ConsumableEffectKind EffectKind { get; }
        public int Power { get; }
        public int MaxUses { get; }

        public ConsumableProfile(
            string itemId,
            string displayName,
            string description,
            ConsumableEffectKind effectKind,
            int power,
            int maxUses,
            int configItemId = 0)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                throw new ArgumentException(
                    "Consumable itemId cannot be empty.",
                    nameof(itemId));
            }

            if (string.IsNullOrWhiteSpace(displayName))
            {
                throw new ArgumentException(
                    "Consumable displayName cannot be empty.",
                    nameof(displayName));
            }

            if (power <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(power),
                    power,
                    "Consumable power must be positive.");
            }

            if (maxUses <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxUses),
                    maxUses,
                    "Consumable maxUses must be positive.");
            }

            ItemId = itemId;
            ConfigItemId = configItemId;
            DisplayName = displayName;
            Description = description ?? string.Empty;
            EffectKind = effectKind;
            Power = power;
            MaxUses = maxUses;
        }
    }

    public readonly struct InventoryItemEntry
    {
        public BattleItemKind Kind { get; }
        public WeaponProfile Weapon { get; }
        public ConsumableProfile Consumable { get; }
        public int RemainingUses { get; }

        public string DisplayName =>
            Kind == BattleItemKind.Weapon
                ? Weapon.DisplayName
                : Consumable.DisplayName;

        private InventoryItemEntry(
            BattleItemKind kind,
            WeaponProfile weapon,
            ConsumableProfile consumable,
            int remainingUses)
        {
            Kind = kind;
            Weapon = weapon;
            Consumable = consumable;
            RemainingUses = remainingUses;
        }

        public static InventoryItemEntry FromWeapon(WeaponProfile weapon)
        {
            if (weapon == null)
            {
                throw new ArgumentNullException(nameof(weapon));
            }

            return new InventoryItemEntry(
                BattleItemKind.Weapon,
                weapon,
                null,
                0);
        }

        public static InventoryItemEntry FromConsumable(
            ConsumableProfile consumable,
            int? remainingUses = null)
        {
            if (consumable == null)
            {
                throw new ArgumentNullException(nameof(consumable));
            }

            int uses = remainingUses ?? consumable.MaxUses;
            if (uses < 1 || uses > consumable.MaxUses)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(remainingUses),
                    uses,
                    $"Remaining uses must be between 1 and {consumable.MaxUses}.");
            }

            return new InventoryItemEntry(
                BattleItemKind.Consumable,
                null,
                consumable,
                uses);
        }

        public InventoryItemEntry WithRemainingUses(int remainingUses)
        {
            if (Kind != BattleItemKind.Consumable || Consumable == null)
            {
                throw new InvalidOperationException(
                    "Only consumable inventory entries track remaining uses.");
            }

            return FromConsumable(Consumable, remainingUses);
        }
    }

    public readonly struct UseConsumableResult
    {
        public UnitId UnitId { get; }
        public GridCoord Destination { get; }
        public string ItemName { get; }
        public int HealAmount { get; }
        public int RemainingUses { get; }
        public bool ItemDepleted => RemainingUses <= 0;

        public UseConsumableResult(
            UnitId unitId,
            GridCoord destination,
            string itemName,
            int healAmount,
            int remainingUses)
        {
            UnitId = unitId;
            Destination = destination;
            ItemName = itemName ?? string.Empty;
            HealAmount = healAmount;
            RemainingUses = remainingUses;
        }
    }
}
