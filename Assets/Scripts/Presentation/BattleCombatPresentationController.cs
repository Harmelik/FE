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
                        if (strike.Damage > 0)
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
                        onComplete?.Invoke();
                        yield break;
                    }
                }

                onComplete?.Invoke();
                yield break;
            }

            yield return attackerView.PlayActionLunge(attackResult.DefenderGrid).WaitForCompletion();

            if (attackResult.AttackerHit)
            {
                ShowCombatFeedback(defenderView, true, attackResult.AttackerDamage, false, attackResult.AttackerCritted);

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
                GridCoord lungeGrid = playResult.TargetGrid ?? playResult.UnitHits[0].Grid;
                if (casterView != null)
                {
                    yield return casterView
                        .PlayActionLunge(lungeGrid)
                        .WaitForCompletion();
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
                    }
                    else if (hit.ShieldAbsorbed > 0)
                    {
                        ShowCardFeedback(
                            hitView.transform.position,
                            "护盾格挡",
                            new Color(0.58f, 0.94f, 1f, 1f));
                    }

                    lastHitTween = hitView.PlayHitReaction();
                    if (hit.Defeated)
                    {
                        defeatedViews.Add(hitView);
                    }
                }

                if (lastHitTween != null)
                {
                    yield return lastHitTween.WaitForCompletion();
                }

                if (casterView != null)
                {
                    yield return casterView
                        .PlayReturnToGrid(casterDestination)
                        .WaitForCompletion();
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

