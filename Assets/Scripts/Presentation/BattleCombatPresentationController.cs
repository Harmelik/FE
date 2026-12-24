using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using FE.Core;
using UnityEngine;

namespace FE.Presentation
{
    /// <summary>
    /// 
    /// </summary>
    public class BattleCombatPresentationController : MonoBehaviour
    {
        [SerializeField] private BattlePopTextController popTextController;
        [SerializeField, Min(0f)] private float popupHeightOffset = 0.8f;
        public IEnumerator PlayCombatRoutine(BattleUnitView attackerView, BattleUnitView defenderView,
        CombatAttackResult? result, Action onComplete)
        {
            if (attackerView == null || defenderView == null || result is not {} attackResult)
            {
                onComplete?.Invoke();
                yield return null;
                yield break;
            }

            IReadOnlyList<CombatStrikeResult> strikes = attackResult.Strikes;
            if (strikes != null && strikes.Count > 0)
            {
                for (int i = 0; i < strikes.Count; i++)
                {
                    CombatStrikeResult strike = strikes[i];
                    BattleUnitView strikerView = strike.IsCounterattack ? defenderView : attackerView;
                    BattleUnitView targetView = strike.IsCounterattack ? attackerView : defenderView;
                    GridCoord targetGrid = strike.IsCounterattack ? attackResult.AttackerGrid : attackResult.DefenderGrid;
                    GridCoord originGrid = strike.IsCounterattack ? attackResult.DefenderGrid : attackResult.AttackerGrid;

                    yield return strikerView.PlayActionLunge(targetGrid).WaitForCompletion();

                    if (strike.Hit)
                    {
                        if (strike.TriggeredPassives != null && strike.TriggeredPassives.Count > 0)
                        {
                            for (int p = 0; p < strike.TriggeredPassives.Count; p++)
                            {
                                PassiveTriggerRecord proc = strike.TriggeredPassives[p];
                                BattleUnitView procOwnerView = proc.UnitId == attackResult.AttackerId ? attackerView : defenderView;
                                if (procOwnerView != null && !string.IsNullOrEmpty(proc.PassiveName))
                                {
                                    Color procColor = strike.LethalEvaded
                                        ? new Color(1f, 0.88f, 0.24f, 1f)
                                        : (proc.IsDefenseProc
                                            ? new Color(0.50f, 0.90f, 1f, 1f)
                                            : new Color(1f, 0.80f, 0.26f, 1f));
                                    ShowCardFeedback(
                                        procOwnerView.transform.position + Vector3.up * 0.24f,
                                        proc.PassiveName + "!",
                                        procColor);
                                }
                            }
                        }

                        if (strike.LethalEvaded)
                        {
                            if (strike.LethalHealAmount > 0)
                            {
                                ShowCardFeedback(
                                    targetView.transform.position + Vector3.up * 0.14f,
                                    "+" + strike.LethalHealAmount,
                                    new Color(0.45f, 0.96f, 0.55f, 1f));
                            }
                        }
                        else if (strike.Damage > 0)
                        {
                            ShowCombatFeedback(
                                targetView,
                                true,
                                strike.Damage,
                                strike.IsCounterattack,
                                strike.IsCrit);
                        }
                        else if (strike.ShieldAbsorbed > 0)
                        {
                            ShowCardFeedback(
                                targetView.transform.position,
                                strike.IsCrit ? "暴击护盾格挡!" : "护盾格挡",
                                new Color(0.58f, 0.94f, 1f, 1f));
                        }
                        else
                        {
                            ShowCombatFeedback(
                                targetView,
                                true,
                                0,
                                strike.IsCounterattack,
                                strike.IsCrit);
                        }

                        if (strike.LifestealHeal > 0)
                        {
                            ShowCardFeedback(
                                strikerView.transform.position + Vector3.up * 0.16f,
                                "+" + strike.LifestealHeal,
                                new Color(0.45f, 0.96f, 0.55f, 1f));
                        }

                        if (i == 0 && attackResult.DefenderBroken)
                        {
                            ShowCardFeedback(
                                targetView.transform.position + Vector3.up * 0.28f,
                                "BREAK!",
                                new Color(1f, 0.78f, 0.22f, 1f));
                        }

                        yield return targetView.PlayHitReaction().WaitForCompletion();
                    }
                    else
                    {
                        ShowCombatFeedback(targetView, false, 0, strike.IsCounterattack, false);
                    }

                    yield return strikerView.PlayReturnToGrid(originGrid).WaitForCompletion();

                    if (strike.TargetDefeated)
                    {
                        yield return targetView.PlayDefeat().WaitForCompletion();
                        ShowPostCombatEvents(attackResult, attackerView, defenderView);
                        onComplete?.Invoke();
                        yield break;
                    }
                }

                ShowPostCombatEvents(attackResult, attackerView, defenderView);
                onComplete?.Invoke();
                yield break;
            }

            yield return attackerView.PlayActionLunge(attackResult.DefenderGrid).WaitForCompletion();

            if (attackResult.AttackerHit)
            {
                ShowCombatFeedback(defenderView, true, attackResult.AttackerDamage, false, attackResult.AttackerCritted);
                if (attackResult.DefenderBroken)
                {
                    ShowCardFeedback(
                        defenderView.transform.position + Vector3.up * 0.28f,
                        "BREAK!",
                        new Color(1f, 0.78f, 0.22f, 1f));
                }

                yield return defenderView.PlayHitReaction().WaitForCompletion();
            }
            else
            {
                ShowCombatFeedback(defenderView, false, 0, false, false);
            }

            yield return attackerView.PlayReturnToGrid(attackResult.AttackerGrid).WaitForCompletion();

            if (attackResult.DefenderDefeated)
            {
                yield return defenderView.PlayDefeat().WaitForCompletion();
                onComplete?.Invoke();
                yield break;
            }

            if (!attackResult.Countered)
            {
                onComplete?.Invoke();
                yield break;
            }

            yield return defenderView.PlayActionLunge(attackResult.AttackerGrid).WaitForCompletion();
            if (attackResult.DefenderHit)
            {
                ShowCombatFeedback(attackerView, true, attackResult.DefenderDamage, true, attackResult.DefenderCritted);

                yield return attackerView.PlayHitReaction().WaitForCompletion();
            }
            else
            {
                ShowCombatFeedback(attackerView, false, 0, true, false);
            }

            yield return defenderView.PlayReturnToGrid(attackResult.DefenderGrid).WaitForCompletion();

            if (attackResult.AttackerDefeated)
            {
                yield return attackerView.PlayDefeat().WaitForCompletion();
            }

            onComplete?.Invoke();
        }

        public void ShowCardFeedback(
            Vector3 worldPosition,
            string label,
            Color color)
        {
            popTextController?.ShowStatus(
                worldPosition + Vector3.up * popupHeightOffset,
                label,
                color);
        }

        private void ShowPostCombatEvents(
            CombatAttackResult attackResult,
            BattleUnitView attackerView,
            BattleUnitView defenderView)
        {
            if (attackResult.PostCombatEvents == null || attackResult.PostCombatEvents.Count == 0)
            {
                return;
            }

            for (int i = 0; i < attackResult.PostCombatEvents.Count; i++)
            {
                PassiveCombatEvent evt = attackResult.PostCombatEvents[i];
                BattleUnitView view = null;
                if (evt.UnitId == attackResult.AttackerId)
                {
                    view = attackerView;
                }
                else if (evt.UnitId == attackResult.DefenderId)
                {
                    view = defenderView;
                }

                if (view != null && !string.IsNullOrEmpty(evt.Label))
                {
                    Color color = evt.IsBuff
                        ? new Color(0.55f, 0.96f, 0.62f, 1f)
                        : new Color(0.95f, 0.50f, 0.92f, 1f);
                    ShowCardFeedback(view.transform.position + Vector3.up * (0.18f + i * 0.14f), evt.Label, color);
                }
            }
        }

        public IEnumerator PlayCardSkillRoutine(
            BattleUnitView casterView,
            BattleUnitView targetView,
            CardPlayResult playResult,
            GridCoord casterDestination,
            Action onComplete,
            BattleUnitsViewController unitsViewController = null)
        {
            if (playResult.UnitHits != null &&
                playResult.UnitHits.Count > 0 &&
                unitsViewController != null)
            {
                bool hasDamageOrShield = false;
                for (int i = 0; i < playResult.UnitHits.Count; i++)
                {
                    if (playResult.UnitHits[i].DamageDealt > 0 ||
                        playResult.UnitHits[i].ShieldAbsorbed > 0)
                    {
                        hasDamageOrShield = true;
                        break;
                    }
                }

                GridCoord lungeGrid = playResult.TargetGrid ?? playResult.UnitHits[0].Grid;
                if (hasDamageOrShield && casterView != null)
                {
                    Tween lungeTween = casterView.PlayActionLunge(lungeGrid);
                    if (lungeTween != null)
                    {
                        yield return lungeTween.WaitForCompletion();
                    }
                }

                var defeatedViews = new List<BattleUnitView>();
                Tween lastHitTween = null;

                for (int i = 0; i < playResult.UnitHits.Count; i++)
                {
                    CardUnitHitResult hit = playResult.UnitHits[i];
                    if (!unitsViewController.TryGetUnitViewById(hit.UnitId, out BattleUnitView hitView) ||
                        hitView == null)
                    {
                        continue;
                    }

                    if (hit.DamageDealt > 0)
                    {
                        ShowCombatFeedback(hitView, true, hit.DamageDealt, false);
                        lastHitTween = hitView.PlayHitReaction();
                    }
                    else if (hit.ShieldAbsorbed > 0)
                    {
                        ShowCardFeedback(
                            hitView.transform.position,
                            "护盾格挡",
                            new Color(0.58f, 0.94f, 1f, 1f));
                        lastHitTween = hitView.PlayHitReaction();
                    }
                    else if (hit.HealApplied > 0)
                    {
                        ShowCardFeedback(
                            hitView.transform.position,
                            $"+{hit.HealApplied} HP",
                            new Color(0.38f, 0.96f, 0.54f, 1f));
                    }
                    else if (hit.AppliedStatus.HasValue)
                    {
                        string statusLabel = hit.AppliedStatus.Value switch
                        {
                            UnitStatusType.Shield => "获得护盾",
                            UnitStatusType.PhyDefDelta => "物防提升",
                            UnitStatusType.MagicDefDelta => "魔防提升",
                            UnitStatusType.PAtkDelta => "物攻提升",
                            UnitStatusType.MAtkDelta => "魔攻提升",
                            UnitStatusType.MovementDelta => "移动提升",
                            UnitStatusType.AllStatsDelta => "全属性提升",
                            UnitStatusType.NextStrikeDamageBonus => "蓄力增伤",
                            _ => playResult.CardName
                        };
                        ShowCardFeedback(
                            hitView.transform.position + Vector3.up * (i * 0.28f),
                            statusLabel,
                            new Color(0.46f, 0.88f, 1f, 1f));
                    }
                    else if (!hasDamageOrShield)
                    {
                        ShowCardFeedback(
                            hitView.transform.position,
                            "生命已满",
                            new Color(0.68f, 0.96f, 0.78f, 1f));
                    }

                    if (hit.Defeated)
                    {
                        defeatedViews.Add(hitView);
                    }
                }

                if (lastHitTween != null)
                {
                    yield return lastHitTween.WaitForCompletion();
                }

                if (hasDamageOrShield && casterView != null)
                {
                    Tween returnTween = casterView.PlayReturnToGrid(casterDestination);
                    if (returnTween != null)
                    {
                        yield return returnTween.WaitForCompletion();
                    }
                }

                for (int i = 0; i < defeatedViews.Count; i++)
                {
                    yield return defeatedViews[i].PlayDefeat().WaitForCompletion();
                }

                onComplete?.Invoke();
                yield break;
            }

            if (targetView == null)
            {
                onComplete?.Invoke();
                yield break;
            }

            if (casterView != null && ReferenceEquals(casterView, targetView))
            {
                ShowCardFeedback(
                    targetView.transform.position,
                    playResult.CardName,
                    new Color(0.46f, 0.88f, 1f, 1f));
                yield return new WaitForSeconds(0.25f);
                onComplete?.Invoke();
                yield break;
            }

            if (casterView != null && playResult.TargetGrid.HasValue)
            {
                yield return casterView
                    .PlayActionLunge(playResult.TargetGrid.Value)
                    .WaitForCompletion();
            }

            if (playResult.AppliedAmount > 0)
            {
                ShowCombatFeedback(targetView, true, playResult.AppliedAmount, false);
            }
            else if (playResult.ShieldAbsorbed > 0)
            {
                ShowCardFeedback(
                    targetView.transform.position,
                    "护盾格挡",
                    new Color(0.58f, 0.94f, 1f, 1f));
            }

            yield return targetView.PlayHitReaction().WaitForCompletion();

            if (casterView != null)
            {
                yield return casterView
                    .PlayReturnToGrid(casterDestination)
                    .WaitForCompletion();
            }

            if (playResult.TargetDefeated)
            {
                yield return targetView.PlayDefeat().WaitForCompletion();
            }

            onComplete?.Invoke();
        }

        private void ShowCombatFeedback(
            BattleUnitView targetView,
            bool hit,
            int damage,
            bool isCounterattack,
            bool isCrit = false)
        {
            if (targetView == null || popTextController == null)
            {
                return;
            }

            Vector3 popupPosition =
                targetView.transform.position +
                Vector3.up * popupHeightOffset;

            if (!hit)
            {
                popTextController.ShowMiss(
                    popupPosition,
                    isCounterattack);
                return;
            }

            if (isCrit)
            {
                popTextController.ShowCritDamage(
                    popupPosition,
                    damage,
                    isCounterattack);
            }
            else
            {
                popTextController.ShowDamage(
                    popupPosition,
                    damage,
                    isCounterattack);
            }
        }
    }
}

