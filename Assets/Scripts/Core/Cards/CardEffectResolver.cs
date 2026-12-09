using System;

namespace FE.Core
{
    /// <summary>
    /// Applies an already-validated card play to the battle context.
    /// </summary>
    public static class CardEffectResolver
    {
        public static CardPlayResult Resolve(
            BattleContext context,
            CardInstance card,
            CardPlayTarget target,
            int energySpent)
        {
            if (context == null || card == null)
            {
                throw new ArgumentNullException(
                    nameof(context),
                    "Context and card instance are required.");
            }

            CardProfile profile = card.Profile;
            BattleUnit caster = target.CasterUnitId.HasValue
                ? context.Units.GetUnitById(target.CasterUnitId.Value)
                : null;
            BattleUnit targetUnit = target.TargetUnitId.HasValue
                ? context.Units.GetUnitById(target.TargetUnitId.Value)
                : null;
            GridCoord? targetGrid = target.TargetGrid ?? targetUnit?.CurGrid;

            TerrainType? previousTerrain = null;
            TerrainType? newTerrain = null;
            int appliedAmount = 0;
            int shieldAbsorbed = 0;
            bool targetDefeated = false;
            int energyGained = 0;

            switch (profile.EffectKind)
            {
                case CardEffectKind.SetTerrain:
                {
                    GridCoord grid = target.TargetGrid.Value;
                    previousTerrain = context.Map.GetTerrainType(grid);
                    newTerrain = profile.TargetTerrain;
                    context.Map.SetTerrain(
                        grid,
                        profile.TargetTerrain,
                        profile.DurationTurns);
                    break;
                }

                case CardEffectKind.GrantShield:
                {
                    targetUnit.AddShield(profile.Power, profile.DurationTurns);
                    appliedAmount = profile.Power;
                    break;
                }

                case CardEffectKind.GrantTurnMovement:
                {
                    targetUnit.AddTurnMovementBonus(
                        profile.Power,
                        profile.DurationTurns);
                    appliedAmount = profile.Power;
                    break;
                }

                case CardEffectKind.MagicDamageNoCounter:
                {
                    int rawDamage = CardTargetQuery.PreviewMagicSkillDamage(
                        context,
                        profile,
                        caster,
                        targetUnit,
                        target.CasterDestination);
                    targetUnit.ApplyDamageDetailed(
                        rawDamage,
                        out appliedAmount,
                        out shieldAbsorbed);
                    targetDefeated = targetUnit.IsDead;

                    if (targetDefeated)
                    {
                        context.Units.RemoveFromBoard(targetUnit);
                        energyGained = context.Energy.Gain(
                            context.Energy.Rules.KillBonusGain);
                    }

                    break;
                }

                default:
                    throw new InvalidOperationException(
                        $"Unsupported card effect kind {profile.EffectKind}.");
            }

            if (profile.CastMode == CardCastMode.UnitSkill && caster != null)
            {
                caster.MarkActed();
            }

            return new CardPlayResult(
                card.InstanceId,
                profile.CardId,
                profile.DisplayName,
                profile.CastMode,
                profile.EffectKind,
                energySpent,
                energyGained,
                target.CasterUnitId,
                target.TargetUnitId,
                targetGrid,
                previousTerrain,
                newTerrain,
                appliedAmount,
                shieldAbsorbed,
                targetDefeated,
                target.CasterDestination);
        }
    }
}
