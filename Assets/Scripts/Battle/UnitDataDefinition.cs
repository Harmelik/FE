using System.Collections.Generic;
using FE.Core;
using UnityEngine;

namespace FE.Battle
{
    /// <summary>
    /// 
    /// </summary>
    [CreateAssetMenu(
    fileName = "BattleUnitConfig",
    menuName = "FE/Battle/Battle Unit Definition")]
    public class UnitDataDefinition : ScriptableObject
    {
        [SerializeField] private string displayName;
        [SerializeField, Min(1)] private int level = 1;
        [SerializeField] private UnitClassDefinition unitClass;
        [SerializeField] private WeaponDefinition equippedWeapon;
        [SerializeField] private List<WeaponDefinition> additionalWeapons = new List<WeaponDefinition>();
        [SerializeField] private List<ConsumableDefinition> startingConsumables = new List<ConsumableDefinition>();
        [Header("Passives (Passive.xlsx IDs)")]
        [SerializeField] private List<int> personalPassiveIds = new List<int>();
        [SerializeField] private List<int> equippedPassiveIds = new List<int>();
        [SerializeField, Min(1)] private int maxHP = 25;
        [SerializeField, Min(0)] private int pAtk = 10;
        [SerializeField, Min(0)] private int phyDef = 3;
        [SerializeField, Min(0)] private int mAtk = 10;
        [SerializeField, Min(0)] private int magicDef = 3;
        [SerializeField, Min(0)] private int speed = 8;
        [SerializeField, Min(0)] private int dexterity = 8;
        [SerializeField, Min(0)] private int luck = 6;
#pragma warning disable CS0414
        [SerializeField, Min(0), HideInInspector] private int hit = 80;
        [SerializeField, Min(0), HideInInspector] private int avoid = 0;
#pragma warning restore CS0414

        public string DisplayName => displayName;
        public int Level => level;
        public UnitClassDefinition UnitClass => unitClass;
        public WeaponDefinition EquippedWeapon => equippedWeapon;
        public IReadOnlyList<WeaponDefinition> AdditionalWeapons => additionalWeapons;
        public IReadOnlyList<ConsumableDefinition> StartingConsumables => startingConsumables;
        public IReadOnlyList<int> PersonalPassiveIds => personalPassiveIds;
        public IReadOnlyList<int> EquippedPassiveIds => equippedPassiveIds;
        public int Speed => speed;
        public int Dexterity => dexterity;
        public int Luck => luck;

        public UnitStats CreateStats()
        {
            return UnitStats.Create(
                maxHP: maxHP,
                patk: pAtk,
                phyDef: phyDef,
                matk: mAtk,
                magicDef: magicDef,
                speed: speed,
                dexterity: dexterity,
                luck: luck);
        }

        public List<InventoryItemEntry> CreateInitialInventory(WeaponProfile primaryWeapon)
        {
            var entries = new List<InventoryItemEntry>(BattleUnit.MaxInventoryCapacity);
            if (primaryWeapon != null)
            {
                entries.Add(InventoryItemEntry.FromWeapon(primaryWeapon));
            }

            if (additionalWeapons != null)
            {
                for (int i = 0; i < additionalWeapons.Count && entries.Count < BattleUnit.MaxInventoryCapacity; i++)
                {
                    WeaponDefinition extraWeapon = additionalWeapons[i];
                    if (extraWeapon != null)
                    {
                        entries.Add(InventoryItemEntry.FromWeapon(extraWeapon.CreateProfile()));
                    }
                }
            }

            if (startingConsumables != null)
            {
                for (int i = 0; i < startingConsumables.Count && entries.Count < BattleUnit.MaxInventoryCapacity; i++)
                {
                    ConsumableDefinition consumable = startingConsumables[i];
                    if (consumable != null)
                    {
                        entries.Add(InventoryItemEntry.FromConsumable(consumable.CreateProfile()));
                    }
                }
            }

            return entries;
        }

        private void OnValidate()
        {
            if (unitClass == null)
            {
                Debug.LogWarning(
                    $"{name}: unitClass is not assigned.",
                    this);
            }

            if (equippedWeapon == null)
            {
                Debug.LogWarning(
                    $"{name}: equippedWeapon is not assigned.",
                    this);
            }

            if (unitClass != null &&
                equippedWeapon != null &&
                (unitClass.EquippableWeaponCategories &
                 equippedWeapon.Category) != equippedWeapon.Category)
            {
                Debug.LogWarning(
                    $"{name}: {unitClass.DisplayName} cannot equip " +
                    $"{equippedWeapon.DisplayName}.",
                    this);
            }

            int totalCount = equippedWeapon != null ? 1 : 0;
            if (unitClass != null && additionalWeapons != null)
            {
                for (int i = 0; i < additionalWeapons.Count; i++)
                {
                    WeaponDefinition extra = additionalWeapons[i];
                    if (extra == null)
                    {
                        continue;
                    }

                    totalCount++;
                    if ((unitClass.EquippableWeaponCategories & extra.Category) != extra.Category)
                    {
                        Debug.LogWarning(
                            $"{name}: {unitClass.DisplayName} cannot equip additional weapon {extra.DisplayName}.",
                            this);
                    }
                }
            }
            else if (additionalWeapons != null)
            {
                for (int i = 0; i < additionalWeapons.Count; i++)
                {
                    if (additionalWeapons[i] != null) totalCount++;
                }
            }

            if (startingConsumables != null)
            {
                for (int i = 0; i < startingConsumables.Count; i++)
                {
                    if (startingConsumables[i] != null) totalCount++;
                }
            }

            if (totalCount > BattleUnit.MaxInventoryCapacity)
            {
                Debug.LogWarning(
                    $"{name}: starting inventory has {totalCount} items, exceeding capacity {BattleUnit.MaxInventoryCapacity}; extra items will be truncated.",
                    this);
            }

            if (equippedPassiveIds != null &&
                equippedPassiveIds.Count > BattleUnit.DefaultMaxEquippedPassives)
            {
                Debug.LogWarning(
                    $"{name}: equippedPassiveIds has {equippedPassiveIds.Count} entries, exceeding default cap {BattleUnit.DefaultMaxEquippedPassives}.",
                    this);
            }
        }
    }
}

