using System;
using System.Collections.Generic;

namespace FE.Core
{
    /// <summary>
    /// Applies an already-validated card play (legacy or composable) to the battle context.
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
            BattleUnit explicitTargetUnit = target.TargetUnitId.HasValue
                ? context.Units.GetUnitById(target.TargetUnitId.Value)
                : null;

            GridCoord? targetGrid = target.TargetGrid ?? explicitTargetUnit?.CurGrid;
            TerrainType? previousTerrain = null;
            TerrainType? newTerrain = null;
            int appliedAmount = 0;
            int shieldAbsorbed = 0;
            bool targetDefeated = false;
            int energyGained = 0;
            bool dealtUnitSkillDamage = false;
            int totalSkillExpGain = 0;
            List<BattleUnit> defeatedCarriers = null;
            int totalSkillMasteryGain = 0;
            int skillKills = 0;
            bool allowUnitSkillExp = profile.CastMode == CardCastMode.UnitSkill &&
                                     caster != null &&
                                     caster.IsOnBoard &&
                                     caster.Fac == Faction.Player &&
                                     caster.HasBattleProgression;

            var unitHits = new List<CardUnitHitResult>();
            List<GridCoord> affectedGrids = ResolveAffectedGrids(
                context,
                profile,
                caster,
                explicitTargetUnit,
                target);

            GridCoord? castOrigin = target.CasterDestination ?? caster?.CurGrid;

            for (int atomIndex = 0; atomIndex < profile.Effects.Count; atomIndex++)
            {
                CardEffectAtom atom = profile.Effects[atomIndex];
                switch (atom.Kind)
                {
                    case CardEffectAtomKind.PlaceOverlay:
                    {
                        GridCoord grid = target.TargetGrid.Value;
                        previousTerrain ??= context.Map.GetTerrainType(grid);
                        context.Map.SetOverlay(
                            grid,
                            atom.OverlayType,
                            Faction.Player,
                            atom.DurationTurns,
                            atom.Power,
                            atom.SecondaryPower);
                        newTerrain = context.Map.GetTerrainType(grid);
                        break;
                    }

                    case CardEffectAtomKind.ReplaceBaseTerrain:
                    {
                        GridCoord grid = target.TargetGrid.Value;
                        previousTerrain ??= context.Map.GetTerrainType(grid);
                        context.Map.SetTerrain(
                            grid,
                            atom.TerrainType,
                            atom.DurationTurns);
                        newTerrain = context.Map.GetTerrainType(grid);
                        break;
                    }

                    case CardEffectAtomKind.DealPhysicalDamage:
                    case CardEffectAtomKind.DealMagicalDamage:
                    {
                        List<BattleUnit> targets = ResolveTargetUnits(
                            context,
                            profile,
                            atom,
                            explicitTargetUnit,
                            affectedGrids,
                            Faction.Enemy);

                        for (int i = 0; i < targets.Count; i++)
                        {
                            BattleUnit victim = targets[i];
                            if (victim.IsBoss)
                                context.MapEvents.Trigger(Config.StageDialogueTriggerCfg.BossFirstCombat, victim.CharacterConfigId);

                            int rawDamage = profile.EffectKind == CardEffectKind.MagicDamageNoCounter
                                ? CardTargetQuery.PreviewMagicSkillDamage(
                                    context,
                                    profile,
                                    caster,
                                    victim,
                                    castOrigin)
                                : CardTargetQuery.PreviewSkillDamage(
                                    context,
                                    atom,
                                    caster,
                                    victim,
                                    castOrigin);

                            victim.ApplyDamageDetailed(
                                rawDamage,
                                out int hpDamage,
                                out int absorbed, deferLoot: true);
                            EnemyAiAggro.OnHit(context, victim);
                            bool defeated = victim.IsDead;

                            if (defeated)
                            {
                                if (victim.StolenChestId.HasValue)
                                    (defeatedCarriers ??= new List<BattleUnit>()).Add(victim);
                                context.Units.RemoveFromBoard(victim);
                                energyGained += context.Energy.Gain(
                                    context.Energy.Rules.KillBonusGain);
                                targetDefeated = true;
                            }

                            appliedAmount += hpDamage;
                            shieldAbsorbed += absorbed;
                            if (allowUnitSkillExp)
                            {
                                BattleExpCalculator.CalculateCombatGain(
                                    caster,
                                    victim,
                                    hpDamage,
                                    defeated,
                                    out int dmgExp,
                                    out int dmgMastery);
                                totalSkillExpGain += dmgExp;
                                totalSkillMasteryGain += dmgMastery;
                                if (defeated) skillKills++;
                            }
                            unitHits.Add(new CardUnitHitResult(
                                victim.Id,
                                victim.CurGrid,
                                damageDealt: hpDamage,
                                shieldAbsorbed: absorbed,
                                defeated: defeated));
                        }

                        if (targets.Count > 0)
                        {
                            dealtUnitSkillDamage = true;
                            context.Cards.NotifyMoraleEarned();
                        }

                        break;
                    }

                    case CardEffectAtomKind.Heal:
                    {
                        List<BattleUnit> targets = atom.TargetCaster && caster != null
                            ? new List<BattleUnit> { caster }
                            : ResolveTargetUnits(
                                context,
                                profile,
                                atom,
                                explicitTargetUnit,
                                affectedGrids,
                                Faction.Player);

                        for (int i = 0; i < targets.Count; i++)
                        {
                            BattleUnit ally = targets[i];
                            int healed = ally.Heal(atom.Power);
                            appliedAmount += healed;
                            if (allowUnitSkillExp && healed > 0)
                            {
                                BattleExpCalculator.CalculateUnitHealGain(
                                    caster,
                                    ally,
                                    healed,
                                    out int healExp,
                                    out int healMastery);
                                totalSkillExpGain += healExp;
                                totalSkillMasteryGain += healMastery;
                            }
                            unitHits.Add(new CardUnitHitResult(
                                ally.Id,
                                ally.CurGrid,
                                healApplied: healed));
                        }

                        break;
                    }

                    case CardEffectAtomKind.ApplyStatus:
                    {
                        Faction defaultFaction =
                            profile.TargetKind == CardTargetKind.AllyUnit || atom.TargetAllAllies
                                ? Faction.Player
                                : (profile.TargetKind == CardTargetKind.Self && profile.CastMode == CardCastMode.UnitSkill
                                    ? Faction.Enemy
                                    : Faction.Enemy);

                        List<BattleUnit> targets = atom.TargetCaster && caster != null
                            ? new List<BattleUnit> { caster }
                            : ResolveTargetUnits(
                                context,
                                profile,
                                atom,
                                explicitTargetUnit,
                                affectedGrids,
                                defaultFaction,
                                caster);

                        for (int i = 0; i < targets.Count; i++)
                        {
                            BattleUnit recipient = targets[i];
                            int shieldBefore = recipient.Shield;
                            recipient.AddStatus(new UnitStatusInstance(
                                atom.StatusType,
                                atom.Power,
                                atom.DurationTurns,
                                atom.StatusScope,
                                atom.StatusStackMode,
                                atom.StatusSourceId));

                            if (atomIndex == 0)
                            {
                                appliedAmount += atom.Power;
                            }

                            unitHits.Add(new CardUnitHitResult(
                                recipient.Id,
                                recipient.CurGrid,
                                appliedStatus: atom.StatusType,
                                statusAmount: atom.StatusType == UnitStatusType.Shield
                                    ? recipient.Shield - shieldBefore : atom.Power));
                        }

                        break;
                    }

                    case CardEffectAtomKind.ClearSelf:
                        break;

                    default:
                        throw new InvalidOperationException(
                            $"Unsupported card effect atom kind {atom.Kind}.");
                }
            }

            if (dealtUnitSkillDamage && caster != null)
            {
                caster.ConsumeNextStrikeDamageBonus();
            }

            if (allowUnitSkillExp && (totalSkillExpGain > 0 || totalSkillMasteryGain > 0))
            {
                int cappedExp = Math.Min(100, totalSkillExpGain);
                int cappedMastery = Math.Min(40, totalSkillMasteryGain);
                BattleProgressionGainEvent gainEvt = caster.ApplyBattleProgressionGain(
                    cappedExp,
                    cappedMastery,
                    isKill: skillKills > 0);
                // If multiple enemies died from one AoE skill, account for extra kills
                for (int k = 1; k < skillKills; k++)
                {
                    caster.ApplyBattleProgressionGain(0, 0, isKill: true);
                }
                context.RecordProgressionGain(gainEvt);
            }

            if (defeatedCarriers != null)
                foreach (var carrier in defeatedCarriers)
                    MapInteractableQuery.RecoverStolenChest(context, carrier, caster);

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
                target.CasterDestination,
                unitHits,
                affectedGrids);
        }

        private static List<GridCoord> ResolveAffectedGrids(
            BattleContext context,
            CardProfile profile,
            BattleUnit caster,
            BattleUnit explicitTargetUnit,
            CardPlayTarget target)
        {
            GridCoord? castOrigin = target.CasterDestination ?? caster?.CurGrid;
            if (profile.AreaShape.Kind == CardAreaShapeKind.DirectionalPattern ||
                profile.AreaShape.Kind == CardAreaShapeKind.SelfCenteredDiamond)
            {
                GridCoord origin = castOrigin ?? target.TargetGrid ?? default;
                return context.Map.IsInside(origin) || target.AnchorOverride.HasValue
                    ? profile.AreaShape.ResolveAffectedGrids(
                        context.Map,
                        origin,
                        target.Direction,
                        target.AnchorOverride,
                        profile.AoeRadius)
                    : new List<GridCoord>();
            }

            GridCoord? focus = target.TargetGrid ?? explicitTargetUnit?.CurGrid;
            if (focus.HasValue && context.Map.IsInside(focus.Value))
            {
                return profile.AreaShape.ResolveAffectedGrids(
                    context.Map,
                    focus.Value,
                    target.Direction,
                    target.AnchorOverride,
                    profile.AoeRadius);
            }

            return new List<GridCoord>();
        }

        private static List<BattleUnit> ResolveTargetUnits(
            BattleContext context,
            CardProfile profile,
            CardEffectAtom atom,
            BattleUnit explicitTargetUnit,
            List<GridCoord> affectedGrids,
            Faction targetFaction,
            BattleUnit caster = null)
        {
            var targets = new List<BattleUnit>();
            if (atom.TargetAllAllies)
            {
                foreach (BattleUnit unit in context.Units.AllUnits)
                {
                    if (unit.IsOnBoard && unit.Fac == Faction.Player)
                    {
                        targets.Add(unit);
                    }
                }

                return targets;
            }

            if (profile.TargetKind == CardTargetKind.Self &&
                profile.AreaShape.Kind == CardAreaShapeKind.SingleTarget &&
                caster != null &&
                caster.IsOnBoard)
            {
                targets.Add(caster);
                return targets;
            }

            if (profile.AreaShape.Kind == CardAreaShapeKind.SingleTarget &&
                profile.AoeRadius <= 0)
            {
                if (explicitTargetUnit != null && explicitTargetUnit.IsOnBoard)
                {
                    targets.Add(explicitTargetUnit);
                }

                return targets;
            }

            for (int i = 0; i < affectedGrids.Count; i++)
            {
                BattleUnit unit = context.Units.GetUnitByGrid(affectedGrids[i]);
                if (unit != null && unit.IsOnBoard && unit.Fac == targetFaction)
                {
                    targets.Add(unit);
                }
            }

            return targets;
        }
    }
}
