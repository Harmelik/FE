using System.Collections.Generic;
using FE.Core;
using UnityEngine;

namespace FE.Battle
{
    [CreateAssetMenu(
        fileName = "UnitClass",
        menuName = "FE/Battle/Unit Class Definition")]
    public class UnitClassDefinition : ScriptableObject
    {
        [SerializeField] private string displayName = "新职业";

        [SerializeField]
        private WeaponCategory equippableWeaponCategories =
            WeaponCategory.Sword;

        [SerializeField, Min(0)] private int movement = 4;
        [SerializeField] private MovementType movementType =
            MovementType.Foot;
        [SerializeField] private List<int> classPassiveIds = new List<int>();

        public string DisplayName => displayName;
        public WeaponCategory EquippableWeaponCategories =>
            equippableWeaponCategories;
        public int Movement => movement;
        public MovementType MovementType => movementType;
        public IReadOnlyList<int> ClassPassiveIds => classPassiveIds;

        public UnitClassProfile CreateProfile()
        {
            return new UnitClassProfile(
                displayName,
                equippableWeaponCategories,
                movement,
                movementType,
                immuneToBreak: false,
                classPassiveIds: classPassiveIds);
        }

        private void OnValidate()
        {
            if (equippableWeaponCategories == WeaponCategory.None)
            {
                Debug.LogWarning(
                    $"{name}: a unit class must allow at least one weapon category.",
                    this);
            }
        }
    }
}
