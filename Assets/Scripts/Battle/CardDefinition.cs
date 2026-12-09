using FE.Core;
using UnityEngine;

namespace FE.Battle
{
    [CreateAssetMenu(
        fileName = "Card",
        menuName = "FE/Battle/Card Definition")]
    public class CardDefinition : ScriptableObject
    {
        [SerializeField] private string cardId = "new_card";
        [SerializeField] private string displayName = "新卡牌";
        [SerializeField, TextArea] private string description = string.Empty;
        [SerializeField] private Sprite icon;
        [SerializeField, Min(0)] private int energyCost = 1;
        [SerializeField] private CardCastMode castMode = CardCastMode.CommanderTactic;
        [SerializeField] private CardTargetKind targetKind = CardTargetKind.Tile;
        [SerializeField] private CardEffectKind effectKind = CardEffectKind.SetTerrain;
        [SerializeField, Min(0)] private int power;
        [SerializeField, Min(0)] private int minRange;
        [SerializeField, Min(0)] private int maxRange;
        [SerializeField] private TerrainType targetTerrain = TerrainType.Plain;
        [Tooltip("持续回合数；0 表示永久持续，默认 1 回合")]
        [SerializeField, Min(0)] private int durationTurns = 1;
        [Tooltip("范围半径（曼哈顿距离）；0 表示单体技能")]
        [SerializeField, Min(0)] private int aoeRadius;

        public string CardId => cardId;
        public string DisplayName => displayName;
        public string Description => description;
        public Sprite Icon => icon;
        public int EnergyCost => energyCost;
        public CardCastMode CastMode => castMode;
        public CardTargetKind TargetKind => targetKind;
        public CardEffectKind EffectKind => effectKind;
        public int Power => power;
        public int MinRange => minRange;
        public int MaxRange => maxRange;
        public TerrainType TargetTerrain => targetTerrain;
        public int DurationTurns => durationTurns;
        public int AoeRadius => aoeRadius;

        public CardProfile CreateProfile()
        {
            return new CardProfile(
                cardId,
                displayName,
                description,
                energyCost,
                castMode,
                targetKind,
                effectKind,
                power,
                minRange,
                maxRange,
                targetTerrain,
                durationTurns,
                aoeRadius);
        }

        private void OnValidate()
        {
            if (string.IsNullOrWhiteSpace(cardId))
            {
                Debug.LogWarning(
                    $"{name}: cardId cannot be empty.",
                    this);
            }

            if (string.IsNullOrWhiteSpace(displayName))
            {
                Debug.LogWarning(
                    $"{name}: displayName cannot be empty.",
                    this);
            }

            if (maxRange < minRange)
            {
                Debug.LogWarning(
                    $"{name}: maxRange cannot be smaller than minRange.",
                    this);
            }

            if (castMode == CardCastMode.UnitSkill && maxRange == 0)
            {
                Debug.LogWarning(
                    $"{name}: UnitSkill cards normally require maxRange > 0.",
                    this);
            }

            if (effectKind == CardEffectKind.SetTerrain &&
                targetKind != CardTargetKind.Tile)
            {
                Debug.LogWarning(
                    $"{name}: SetTerrain effect requires Tile target kind.",
                    this);
            }

            if (effectKind == CardEffectKind.MagicDamageNoCounter &&
                castMode != CardCastMode.UnitSkill)
            {
                Debug.LogWarning(
                    $"{name}: MagicDamageNoCounter requires UnitSkill cast mode.",
                    this);
            }
        }
    }
}
