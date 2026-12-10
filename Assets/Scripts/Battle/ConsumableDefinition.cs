using FE.Core;
using UnityEngine;

namespace FE.Battle
{
    [CreateAssetMenu(
        fileName = "Consumable",
        menuName = "FE/Battle/Consumable Definition")]
    public class ConsumableDefinition : ScriptableObject
    {
        [SerializeField] private string itemId = "vulnerary";
        [SerializeField] private string displayName = "伤药";
        [SerializeField, TextArea] private string description = "回复10点生命值";
        [SerializeField] private ConsumableEffectKind effectKind = ConsumableEffectKind.HealSelf;
        [SerializeField, Min(1)] private int power = 10;
        [SerializeField, Min(1)] private int maxUses = 3;

        public string ItemId => itemId;
        public string DisplayName => displayName;
        public string Description => description;
        public ConsumableEffectKind EffectKind => effectKind;
        public int Power => power;
        public int MaxUses => maxUses;

        public ConsumableProfile CreateProfile()
        {
            return new ConsumableProfile(
                itemId,
                displayName,
                description,
                effectKind,
                power,
                maxUses);
        }

        private void OnValidate()
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                itemId = name;
            }

            if (string.IsNullOrWhiteSpace(displayName))
            {
                Debug.LogWarning(
                    $"{name}: displayName is not assigned.",
                    this);
            }
        }
    }
}
