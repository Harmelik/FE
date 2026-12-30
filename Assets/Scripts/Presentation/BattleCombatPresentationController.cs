using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using FE.Core;
using UnityEngine;

namespace FE.Presentation
{
    /// <summary>
    /// Route C Combat Presentation Orchestrator:
    /// - HD-2D in-place camera zoom + cinematic letterbox + camera shake
    /// - Symmetric DD2 / Fire Emblem compact Clash HP bar with delayed white damage trail
    /// - Diagonal Crit Cut-In banner
    /// - Melee lunge + dual-layer slash VFX vs Ranged recoil + parabolic/linear projectile VFX
    /// - Hitstop (WaitForSecondsRealtime, never mutates global Time.timeScale), dodge slip, Break shatter, defeat dissolve
    /// - Uses BattlePresentationSettings (0.8x baseline = official 1x, 2x toggle, Cinema/Fast toggle)
    /// </summary>
    public class BattleCombatPresentationController : MonoBehaviour
    {
        [SerializeField] private BattlePopTextController popTextController;
        [SerializeField, Min(0f)] private float popupHeightOffset = 0.42f;

        private BattleCameraController cameraController;
        private BattlePixelVfxPlayer pixelVfxPlayer;
        private BattleAudioPlayer audioPlayer;
        private BattleClashHudView clashHudView;
        private BattleCritCutInView critCutInView;
        private BattleLevelUpToastView levelUpToastView;
        internal bool IsPresentingCombat => activeCombatantA != null;
        private BattleUnitView activeCombatantA;
        private BattleUnitView activeCombatantB;

        public void BindPresentationSystems(
            BattleCameraController camera,
            BattlePixelVfxPlayer vfx,
            BattleAudioPlayer audio,
            BattleClashHudView clashHud,
            BattleCritCutInView critCutIn,
            BattleLevelUpToastView levelUpToast = null)
        {
            cameraController = camera;
            pixelVfxPlayer = vfx;
            audioPlayer = audio;
            clashHudView = clashHud;
            critCutInView = critCutIn;
            levelUpToastView = levelUpToast;
            pixelVfxPlayer?.BindAudioPlayer(audioPlayer);
        }

        public void BeginDeferringProgression() => levelUpToastView?.SetCombatDeferred(true);
        public void EndDeferringProgression() => levelUpToastView?.SetCombatDeferred(false);

        public void ResetPresentationState()
        {
            StopAllCoroutines();
            RestoreCombatantHealthBars(activeCombatantA, activeCombatantB, forceShowEvenIfDead: true);
            activeCombatantA = null;
            activeCombatantB = null;
            clashHudView?.HideImmediate();
            critCutInView?.HideImmediate();
            popTextController?.ClearActive();
            pixelVfxPlayer?.ClearAllActive();
            audioPlayer?.StopAll();
            cameraController?.ForceExitCombatFocus();
            levelUpToastView?.SetCombatDeferred(false);
            levelUpToastView?.HideImmediate();
        }

        public IEnumerator PlayCombatRoutine(
            BattleUnitView attackerView,
            BattleUnitView defenderView,
            CombatAttackResult? result,
            Action onComplete)
        {
            if (attackerView == null || defenderView == null || result is not {} attackResult)
            {
                levelUpToastView?.SetCombatDeferred(false);
                onComplete?.Invoke();
                yield return null;
                yield break;
            }

            activeCombatantA = attackerView;
            activeCombatantB = defenderView;
            attackerView.SetCombatHealthBarHidden(true);
            defenderView.SetCombatHealthBarHidden(true);

            BattleUnit attackerUnit = attackerView.BoundUnit;
            BattleUnit defenderUnit = defenderView.BoundUnit;
            bool attackerIsLeft = attackerUnit == null || attackerUnit.Fac == Faction.Player || (defenderUnit != null && defenderUnit.Fac != Faction.Player);
            BattleUnitView leftView = attackerIsLeft ? attackerView : defenderView;
            BattleUnitView rightView = attackerIsLeft ? defenderView : attackerView;
            BattleUnit leftUnit = leftView.BoundUnit;
            BattleUnit rightUnit = rightView.BoundUnit;

            bool cinema = BattlePresentationSettings.IsCinemaMode;
            int dist = Mathf.Abs(attackResult.AttackerGrid.x - attackResult.DefenderGrid.x) +
                       Mathf.Abs(attackResult.AttackerGrid.y - attackResult.DefenderGrid.y);
            bool isRangedDistance = dist >= 2;

            IReadOnlyList<CombatStrikeResult> strikes = attackResult.Strikes;
            bool hasStrikes = strikes != null && strikes.Count > 0;

            // Reconstruct pre-combat HP & shield from strikes so Clash bars roll cleanly in real time
            ReconstructStartVitals(
                attackResult,
                attackerUnit,
                defenderUnit,
                out int atkStartHp,
                out int atkStartShield,
                out int defStartHp,
                out int defStartShield);

            int curAtkHp = atkStartHp;
            int curAtkShield = atkStartShield;
            int curDefHp = defStartHp;
            int curDefShield = defStartShield;

            string centerBadge = ResolveCenterBadge(attackResult, dist);
            if (clashHudView != null && leftUnit != null && rightUnit != null)
            {
                ComputeDisplayStats(
                    strikes,
                    attackResult,
                    isForAttacker: true,
                    out int atkDmg,
                    out int atkHit,
                    out int atkCrit);
                ComputeDisplayStats(
                    strikes,
                    attackResult,
                    isForAttacker: false,
                    out int defDmg,
                    out int defHit,
                    out int defCrit);

                string atkTri = ResolveTriangleLabel(attackerUnit?.EquippedWeapon, defenderUnit?.EquippedWeapon);
                string defTri = ResolveTriangleLabel(defenderUnit?.EquippedWeapon, attackerUnit?.EquippedWeapon);

                clashHudView.ShowClash(
                    leftUnit,
                    attackerIsLeft ? curAtkHp : curDefHp,
                    attackerIsLeft ? curAtkShield : curDefShield,
                    attackerIsLeft ? atkDmg : defDmg,
                    attackerIsLeft ? atkHit : defHit,
                    attackerIsLeft ? atkCrit : defCrit,
                    attackerIsLeft ? atkTri : defTri,
                    rightUnit,
                    attackerIsLeft ? curDefHp : curAtkHp,
                    attackerIsLeft ? curDefShield : curAtkShield,
                    attackerIsLeft ? defDmg : atkDmg,
                    attackerIsLeft ? defHit : atkHit,
                    attackerIsLeft ? defCrit : atkCrit,
                    attackerIsLeft ? defTri : atkTri,
                    centerBadge,
                    showLetterbox: cinema);
            }

            if (cinema)
            {
                cameraController?.EnterCombatFocus(
                    attackerView.transform.position,
                    defenderView.transform.position,
                    zoomRatio: 0.78f);
                yield return new WaitForSecondsRealtime(BattlePresentationSettings.ScaleDuration(0.28f));
            }
            else
            {
                yield return new WaitForSecondsRealtime(BattlePresentationSettings.ScaleDuration(0.10f));
            }

            if (hasStrikes)
            {
                for (int i = 0; i < strikes.Count; i++)
                {
                    CombatStrikeResult strike = strikes[i];
                    BattleUnitView strikerView = strike.IsCounterattack ? defenderView : attackerView;
                    BattleUnitView targetView = strike.IsCounterattack ? attackerView : defenderView;
                    BattleUnit strikerUnit = strikerView.BoundUnit;
                    GridCoord targetGrid = strike.IsCounterattack ? attackResult.AttackerGrid : attackResult.DefenderGrid;
                    GridCoord originGrid = strike.IsCounterattack ? attackResult.DefenderGrid : attackResult.AttackerGrid;
                    bool strikerIsPlayer = strikerUnit != null && strikerUnit.Fac == Faction.Player;
                    bool strikerIsOnLeft = ReferenceEquals(strikerView, leftView);
                    bool targetIsOnLeft = ReferenceEquals(targetView, leftView);

                    // Update beat pill
                    if (strike.IsFollowUp)
                    {
                        clashHudView?.SetBeatLabel(
                            strikerIsPlayer ? "追击 · 连击 ×2" : "敌方追击 ×2",
                            strike.IsCounterattack ? ClashBeatStyle.EnemyCounter : ClashBeatStyle.FollowUp);
                    }
                    else if (strike.IsCounterattack)
                    {
                        clashHudView?.SetBeatLabel(
                            strikerIsPlayer ? "我方反击" : "敌方反击",
                            strikerIsPlayer ? ClashBeatStyle.AllyAttack : ClashBeatStyle.EnemyCounter);
                    }
                    else
                    {
                        clashHudView?.SetBeatLabel(
                            strikerIsPlayer ? (isRangedDistance ? "远程先攻" : "我方先攻") : "敌方先攻",
                            strikerIsPlayer ? ClashBeatStyle.AllyAttack : ClashBeatStyle.EnemyCounter);
                    }

                    // Diagonal Crit Cut-In
                    if (strike.IsCrit && cinema && critCutInView != null)
                    {
                        string wpnName = strikerUnit?.EquippedWeapon != null ? strikerUnit.EquippedWeapon.DisplayName : "必杀一击";
                        string sub = $"{(strikerUnit != null ? strikerUnit.DisplayName : string.Empty)} · {wpnName}";
                        yield return critCutInView.PlayCutInRoutine(strikerUnit, "CRITICAL!", sub, isEnemy: !strikerIsPlayer);
                    }

                    bool useRanged = isRangedDistance || IsRangedWeapon(strikerUnit?.EquippedWeapon);
                    Vector3 strikeStart = strikerView.CombatVisualCenterWorldPosition;
                    Vector3 targetCenter = targetView.CombatVisualCenterWorldPosition;

                    if (useRanged)
                    {
                        strikerView.PlayRangedAttackPose(targetGrid, BattlePresentationSettings.ScaleDuration(0.14f));
                        if (pixelVfxPlayer != null)
                        {
                            WeaponCategory wpnCat = strikerUnit?.EquippedWeapon != null
                                ? strikerUnit.EquippedWeapon.Category
                                : WeaponCategory.Bow;
                            bool isMagic = wpnCat == WeaponCategory.Tome;
                            bool isCrossbow = wpnCat == WeaponCategory.Crossbow;
                            string projKey = isMagic ? "vfx_proj_magic" : "vfx_proj_arrow";
                            float arc = isCrossbow ? 0f : (isMagic ? 0.04f : 0.36f);
                            float projDur = BattlePresentationSettings.ScaleDuration(isCrossbow ? 0.18f : 0.24f);
                            yield return pixelVfxPlayer.PlayProjectileRoutine(
                                projKey,
                                strikeStart,
                                targetCenter,
                                projDur,
                                arcHeight: arc,
                                scale: 0.92f,
                                playSfx: true);
                        }
                        else
                        {
                            yield return new WaitForSecondsRealtime(BattlePresentationSettings.ScaleDuration(0.18f));
                        }
                    }
                    else
                    {
                        Tween lunge = strikerView.PlayActionLunge(targetGrid, BattlePresentationSettings.ScaleDuration(0.15f));
                        if (lunge != null)
                        {
                            yield return lunge.WaitForCompletion();
                        }

                        Color? slashTint = strikerIsPlayer ? (Color?)null : new Color(1f, 0.48f, 0.54f, 1f);
                        ComputeMeleeSlashTransform(
                            strikeStart,
                            targetCenter,
                            fallbackRight: strikerIsOnLeft,
                            out Vector3 slashPos,
                            out bool slashFlipX,
                            out float slashZDeg);
                        pixelVfxPlayer?.PlayAt(
                            "vfx_slash_melee",
                            slashPos,
                            scale: 1.12f,
                            flipX: slashFlipX,
                            tint: slashTint,
                            playSfx: !strike.IsCrit,
                            speedMultiplier: 1.05f,
                            zRotationDegrees: slashZDeg,
                            startFrame: 6);
                    }

                    if (strike.Hit)
                    {
                        bool brokeThisStrike = i == 0 && attackResult.DefenderBroken && !strike.IsCounterattack;

                        // Update simulated Clash vitals
                        if (strike.IsCounterattack)
                        {
                            curAtkHp = strike.TargetRemainingHp;
                            curAtkShield = Mathf.Max(0, curAtkShield - strike.ShieldAbsorbed);
                            if (strike.LifestealHeal > 0 && defenderUnit != null)
                            {
                                curDefHp = Mathf.Min(defenderUnit.BaseStats.MaxHP, curDefHp + strike.LifestealHeal);
                            }
                        }
                        else
                        {
                            curDefHp = strike.TargetRemainingHp;
                            curDefShield = Mathf.Max(0, curDefShield - strike.ShieldAbsorbed);
                            if (strike.LifestealHeal > 0 && attackerUnit != null)
                            {
                                curAtkHp = Mathf.Min(attackerUnit.BaseStats.MaxHP, curAtkHp + strike.LifestealHeal);
                            }
                        }

                        clashHudView?.UpdateFighterVitals(
                            targetIsOnLeft,
                            strike.IsCounterattack ? curAtkHp : curDefHp,
                            strike.IsCounterattack ? curAtkShield : curDefShield);
                        if (strike.LifestealHeal > 0)
                        {
                            clashHudView?.UpdateFighterVitals(
                                strikerIsOnLeft,
                                strike.IsCounterattack ? curDefHp : curAtkHp,
                                strike.IsCounterattack ? curDefShield : curAtkShield);
                        }

                        // VFX impact layer
                        if (brokeThisStrike)
                        {
                            pixelVfxPlayer?.PlayAt("vfx_break_shatter", targetCenter, scale: 1.42f, flipX: false, playSfx: true);
                        }
                        else if (strike.IsCrit)
                        {
                            pixelVfxPlayer?.PlayAt("vfx_hit_crit", targetCenter, scale: 1.42f, flipX: false, playSfx: true);
                        }
                        else if (useRanged)
                        {
                            pixelVfxPlayer?.PlayAt("vfx_hit_crit", targetCenter, scale: 0.98f, flipX: false, playSfx: false);
                        }

                        // Passive procs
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
                                        procOwnerView.CombatVisualCenterWorldPosition + Vector3.up * 0.10f,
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

                        if (brokeThisStrike)
                        {
                            ShowCardFeedback(
                                targetView.CombatVisualCenterWorldPosition + Vector3.up * 0.14f,
                                "BREAK!",
                                new Color(1f, 0.45f, 0.25f, 1f));
                        }

                        // Camera shake + Hitstop
                        bool heavy = strike.IsCrit || brokeThisStrike || strike.TargetDefeated;
                        cameraController?.PlayCameraShake(
                            heavy ? 0.22f : 0.10f,
                            BattlePresentationSettings.ScaleDuration(heavy ? 0.24f : 0.14f));
                        float hitstop = BattlePresentationSettings.ScaleDuration(
                            strike.IsCrit ? 0.085f : (strike.TargetDefeated ? 0.095f : 0.042f));
                        Tween hitTween = targetView.PlayHitReaction(
                            BattlePresentationSettings.ScaleDuration(heavy ? 0.19f : 0.14f),
                            heavy ? 0.12f : 0.08f);
                        yield return new WaitForSecondsRealtime(hitstop);
                        if (hitTween != null)
                        {
                            yield return hitTween.WaitForCompletion();
                        }
                    }
                    else
                    {
                        ShowCombatFeedback(targetView, false, 0, strike.IsCounterattack, false);
                        yield return targetView.PlayDodgeSlip(originGrid, BattlePresentationSettings.ScaleDuration(0.22f)).WaitForCompletion();
                    }

                    if (!useRanged)
                    {
                        yield return strikerView.PlayReturnToGrid(originGrid, BattlePresentationSettings.ScaleDuration(0.16f)).WaitForCompletion();
                    }

                    if (strike.TargetDefeated)
                    {
                        yield return targetView.PlayDefeat(BattlePresentationSettings.ScaleDuration(0.32f)).WaitForCompletion();
                        yield return new WaitForSecondsRealtime(BattlePresentationSettings.ScaleDuration(0.18f));
                        break;
                    }

                    // Show brief Break-skips-counter notice when follow-up continues after Break
                    if (i == 0 && attackResult.DefenderBroken && !strike.IsCounterattack && strikes.Count > 1)
                    {
                        clashHudView?.SetBeatLabel("敌方已破防 · 无法反击", ClashBeatStyle.FollowUp);
                        yield return new WaitForSecondsRealtime(BattlePresentationSettings.ScaleDuration(0.26f));
                    }
                    else if (i < strikes.Count - 1)
                    {
                        yield return new WaitForSecondsRealtime(BattlePresentationSettings.ScaleDuration(0.15f));
                    }
                }

                ShowPostCombatEvents(attackResult, attackerView, defenderView);
                yield return new WaitForSecondsRealtime(BattlePresentationSettings.ScaleDuration(0.30f));
                clashHudView?.HideClash();
                cameraController?.ExitCombatFocus();
                RestoreCombatantHealthBars(attackerView, defenderView, forceShowEvenIfDead: false);
                activeCombatantA = null;
                activeCombatantB = null;
                if (levelUpToastView != null && levelUpToastView.IsBusyOrPending)
                {
                    yield return new WaitForSecondsRealtime(BattlePresentationSettings.ScaleDuration(0.24f));
                    yield return levelUpToastView.FlushAndWaitForCurrentSequenceRoutine(lowerPostCombatAnchor: true);
                }
                else
                {
                    levelUpToastView?.SetCombatDeferred(false);
                }
                onComplete?.Invoke();
                yield break;
            }

            // Legacy fallback when Strikes list is absent
            yield return attackerView.PlayActionLunge(attackResult.DefenderGrid, BattlePresentationSettings.ScaleDuration(0.14f)).WaitForCompletion();
            if (attackResult.AttackerHit)
            {
                ComputeMeleeSlashTransform(
                    attackerView.CombatVisualCenterWorldPosition,
                    defenderView.CombatVisualCenterWorldPosition,
                    fallbackRight: attackerIsLeft,
                    out Vector3 legacySlashPos,
                    out bool legacySlashFlipX,
                    out float legacySlashZDeg);
                pixelVfxPlayer?.PlayAt(
                    "vfx_slash_melee",
                    legacySlashPos,
                    1.12f,
                    flipX: legacySlashFlipX,
                    speedMultiplier: 1.05f,
                    zRotationDegrees: legacySlashZDeg,
                    startFrame: 6);
                ShowCombatFeedback(defenderView, true, attackResult.AttackerDamage, false, attackResult.AttackerCritted);
                if (attackResult.DefenderBroken)
                {
                    pixelVfxPlayer?.PlayAt("vfx_break_shatter", defenderView.CombatVisualCenterWorldPosition, 1.42f);
                    ShowCardFeedback(defenderView.CombatVisualCenterWorldPosition + Vector3.up * 0.14f, "BREAK!", new Color(1f, 0.78f, 0.22f, 1f));
                }
                yield return defenderView.PlayHitReaction().WaitForCompletion();
            }
            else
            {
                ShowCombatFeedback(defenderView, false, 0, false, false);
                yield return defenderView.PlayDodgeSlip(attackResult.AttackerGrid, BattlePresentationSettings.ScaleDuration(0.20f)).WaitForCompletion();
            }
            yield return attackerView.PlayReturnToGrid(attackResult.AttackerGrid, BattlePresentationSettings.ScaleDuration(0.16f)).WaitForCompletion();
            if (attackResult.DefenderDefeated)
            {
                yield return defenderView.PlayDefeat(BattlePresentationSettings.ScaleDuration(0.30f)).WaitForCompletion();
            }
            else if (attackResult.Countered)
            {
                yield return defenderView.PlayActionLunge(attackResult.AttackerGrid, BattlePresentationSettings.ScaleDuration(0.14f)).WaitForCompletion();
                if (attackResult.DefenderHit)
                {
                    ShowCombatFeedback(attackerView, true, attackResult.DefenderDamage, true, attackResult.DefenderCritted);
                    yield return attackerView.PlayHitReaction().WaitForCompletion();
                }
                else
                {
                    ShowCombatFeedback(attackerView, false, 0, true, false);
                }
                yield return defenderView.PlayReturnToGrid(attackResult.DefenderGrid, BattlePresentationSettings.ScaleDuration(0.16f)).WaitForCompletion();
                if (attackResult.AttackerDefeated)
                {
                    yield return attackerView.PlayDefeat(BattlePresentationSettings.ScaleDuration(0.30f)).WaitForCompletion();
                }
            }

            clashHudView?.HideClash();
            cameraController?.ExitCombatFocus();
            RestoreCombatantHealthBars(attackerView, defenderView, forceShowEvenIfDead: false);
            activeCombatantA = null;
            activeCombatantB = null;
            if (levelUpToastView != null && levelUpToastView.IsBusyOrPending)
            {
                yield return new WaitForSecondsRealtime(BattlePresentationSettings.ScaleDuration(0.24f));
                yield return levelUpToastView.FlushAndWaitForCurrentSequenceRoutine(lowerPostCombatAnchor: true);
            }
            else
            {
                levelUpToastView?.SetCombatDeferred(false);
            }
            onComplete?.Invoke();
        }

        private static void RestoreCombatantHealthBars(
            BattleUnitView a,
            BattleUnitView b,
            bool forceShowEvenIfDead)
        {
            RestoreSingleCombatantHealthBar(a, forceShowEvenIfDead);
            RestoreSingleCombatantHealthBar(b, forceShowEvenIfDead);
        }

        private static void RestoreSingleCombatantHealthBar(
            BattleUnitView view,
            bool forceShowEvenIfDead)
        {
            if (view == null)
            {
                return;
            }

            if (forceShowEvenIfDead || view.BoundUnit == null || !view.BoundUnit.IsDead)
            {
                view.SetCombatHealthBarHidden(false);
                view.RefreshHealth();
            }
        }

        private static void ComputeMeleeSlashTransform(
            Vector3 strikerCenter,
            Vector3 targetCenter,
            bool fallbackRight,
            out Vector3 spawnPos,
            out bool flipX,
            out float zAngleDeg)
        {
            Camera cam = Camera.main;
            Vector2 dir;
            if (cam != null)
            {
                Vector3 screenFrom = cam.WorldToScreenPoint(strikerCenter);
                Vector3 screenTo = cam.WorldToScreenPoint(targetCenter);
                dir = new Vector2(screenTo.x - screenFrom.x, screenTo.y - screenFrom.y);
            }
            else
            {
                Vector3 worldDelta = targetCenter - strikerCenter;
                dir = new Vector2(worldDelta.x, worldDelta.y);
            }

            if (dir.sqrMagnitude < 1f)
            {
                dir = fallbackRight ? Vector2.right : Vector2.left;
            }

            float attackDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            zAngleDeg = attackDeg - 90f;
            if (Mathf.Abs(dir.y) > Mathf.Abs(dir.x) * 1.35f)
            {
                zAngleDeg += dir.y >= 0f ? 32f : -32f;
            }
            flipX = dir.x >= 0f;
            spawnPos = Vector3.Lerp(targetCenter, strikerCenter, 0.14f) - Vector3.up * 0.05f;
        }

        private static bool IsRangedWeapon(WeaponProfile weapon)
        {
            if (weapon == null)
            {
                return false;
            }

            return weapon.Category == WeaponCategory.Bow ||
                   weapon.Category == WeaponCategory.Crossbow ||
                   weapon.Category == WeaponCategory.Tome ||
                   weapon.MaxRange >= 2;
        }

        private static string ResolveCenterBadge(CombatAttackResult res, int dist)
        {
            if (res.AttackerCritted || res.DefenderCritted) return "必杀";
            if (res.DefenderBroken) return "破防";
            if (res.AttackerFollowedUp || res.DefenderFollowedUp) return "×2";
            if (dist >= 2) return $"射{dist}";
            return "×1";
        }

        private static string ResolveTriangleLabel(WeaponProfile own, WeaponProfile foe)
        {
            if (own == null || foe == null) return string.Empty;
            WeaponTriangleResult res = WeaponTriangleResolver.Evaluate(own, foe);
            if (res.AttackerOutcome == WeaponTriangleOutcome.Advantage) return "克制 ▲";
            if (res.AttackerOutcome == WeaponTriangleOutcome.Disadvantage) return "被克 ▼";
            return string.Empty;
        }

        private static void ComputeDisplayStats(
            IReadOnlyList<CombatStrikeResult> strikes,
            CombatAttackResult fallback,
            bool isForAttacker,
            out int dmg,
            out int hit,
            out int crit)
        {
            if (strikes != null)
            {
                for (int i = 0; i < strikes.Count; i++)
                {
                    bool match = isForAttacker ? !strikes[i].IsCounterattack : strikes[i].IsCounterattack;
                    if (match)
                    {
                        dmg = strikes[i].Damage;
                        hit = strikes[i].HitChance;
                        crit = strikes[i].CritChance;
                        return;
                    }
                }
            }

            if (isForAttacker)
            {
                dmg = fallback.AttackerDamage;
                hit = fallback.AttackerHitChance;
                crit = -1;
            }
            else if (fallback.Countered)
            {
                dmg = fallback.DefenderDamage;
                hit = fallback.DefenderHitChance;
                crit = -1;
            }
            else
            {
                dmg = -1;
                hit = -1;
                crit = -1;
            }
        }

        private static void ReconstructStartVitals(
            CombatAttackResult result,
            BattleUnit attacker,
            BattleUnit defender,
            out int atkStartHp,
            out int atkStartShield,
            out int defStartHp,
            out int defStartShield)
        {
            int atkMax = attacker != null ? attacker.BaseStats.MaxHP : 1;
            int defMax = defender != null ? defender.BaseStats.MaxHP : 1;
            atkStartHp = attacker != null ? attacker.CurHP : atkMax;
            defStartHp = defender != null ? defender.CurHP : defMax;
            atkStartShield = attacker != null ? attacker.Shield : 0;
            defStartShield = defender != null ? defender.Shield : 0;

            if (result.Strikes == null || result.Strikes.Count == 0)
            {
                return;
            }

            for (int i = result.Strikes.Count - 1; i >= 0; i--)
            {
                CombatStrikeResult s = result.Strikes[i];
                if (s.IsCounterattack)
                {
                    atkStartHp = Mathf.Clamp(atkStartHp + s.Damage - s.LethalHealAmount, 0, atkMax);
                    atkStartShield += s.ShieldAbsorbed;
                    defStartHp = Mathf.Clamp(defStartHp - s.LifestealHeal, 0, defMax);
                }
                else
                {
                    defStartHp = Mathf.Clamp(defStartHp + s.Damage - s.LethalHealAmount, 0, defMax);
                    defStartShield += s.ShieldAbsorbed;
                    atkStartHp = Mathf.Clamp(atkStartHp - s.LifestealHeal, 0, atkMax);
                }
            }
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
                bool hasBuffStatus = false;
                for (int i = 0; i < playResult.UnitHits.Count; i++)
                {
                    if (playResult.UnitHits[i].DamageDealt > 0 ||
                        playResult.UnitHits[i].ShieldAbsorbed > 0)
                    {
                        hasDamageOrShield = true;
                    }
                    if (playResult.UnitHits[i].AppliedStatus.HasValue)
                    {
                        hasBuffStatus = true;
                    }
                }

                GridCoord lungeGrid = playResult.TargetGrid ?? playResult.UnitHits[0].Grid;
                bool casterIsRanged = IsRangedWeapon(casterView?.BoundUnit?.EquippedWeapon);
                bool didMeleeLunge = false;
                if (hasDamageOrShield && casterView != null)
                {
                    Vector3 casterCenter = casterView.CombatVisualCenterWorldPosition;
                    if (targetView != null && pixelVfxPlayer != null && casterIsRanged)
                    {
                        yield return pixelVfxPlayer.PlayProjectileRoutine(
                            "vfx_proj_magic",
                            casterCenter,
                            targetView.CombatVisualCenterWorldPosition,
                            BattlePresentationSettings.ScaleDuration(0.24f),
                            arcHeight: 0.12f,
                            scale: 0.92f,
                            playSfx: true);
                    }
                    else
                    {
                        Tween lungeTween = casterView.PlayActionLunge(lungeGrid, BattlePresentationSettings.ScaleDuration(0.14f));
                        if (lungeTween != null)
                        {
                            didMeleeLunge = true;
                            yield return lungeTween.WaitForCompletion();
                        }

                        Vector3 impactPos = targetView != null
                            ? targetView.CombatVisualCenterWorldPosition
                            : casterCenter;
                        pixelVfxPlayer?.PlayAt("vfx_break_shatter", impactPos, scale: 1.45f, playSfx: true);
                    }
                }
                else if (hasBuffStatus && casterView != null)
                {
                    pixelVfxPlayer?.PlayAt("vfx_buff_shield", casterView.CombatVisualCenterWorldPosition, scale: 1.38f, playSfx: true);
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

                    Vector3 hitCenter = hitView.CombatVisualCenterWorldPosition;

                    if (hit.DamageDealt > 0)
                    {
                        pixelVfxPlayer?.PlayAt("vfx_hit_crit", hitCenter, scale: 1.22f, playSfx: i == 0 && casterIsRanged);
                        ShowCombatFeedback(hitView, true, hit.DamageDealt, false);
                        hitView.RefreshHealth();
                        lastHitTween = hitView.PlayHitReaction(BattlePresentationSettings.ScaleDuration(0.16f), 0.10f);
                    }
                    else if (hit.ShieldAbsorbed > 0)
                    {
                        ShowCardFeedback(
                            hitCenter,
                            "护盾格挡",
                            new Color(0.58f, 0.94f, 1f, 1f));
                        hitView.RefreshHealth();
                        lastHitTween = hitView.PlayHitReaction();
                    }
                    else if (hit.HealApplied > 0)
                    {
                        pixelVfxPlayer?.PlayAt("vfx_buff_shield", hitCenter, scale: 1.28f, tint: new Color(0.50f, 1f, 0.68f, 1f), playSfx: i == 0);
                        ShowCardFeedback(
                            hitCenter,
                            $"+{hit.HealApplied} HP",
                            new Color(0.38f, 0.96f, 0.54f, 1f));
                        hitView.RefreshHealth();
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
                        hitView.RefreshHealth();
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

                if (hasDamageOrShield)
                {
                    cameraController?.PlayCameraShake(0.16f, BattlePresentationSettings.ScaleDuration(0.20f));
                    yield return new WaitForSecondsRealtime(BattlePresentationSettings.ScaleDuration(0.055f));
                }
                else if (hasBuffStatus)
                {
                    yield return new WaitForSecondsRealtime(BattlePresentationSettings.ScaleDuration(0.48f));
                }

                if (lastHitTween != null)
                {
                    yield return lastHitTween.WaitForCompletion();
                }

                if (didMeleeLunge && casterView != null)
                {
                    yield return casterView.PlayReturnToGrid(casterDestination, BattlePresentationSettings.ScaleDuration(0.16f)).WaitForCompletion();
                }

                for (int i = 0; i < defeatedViews.Count; i++)
                {
                    yield return defeatedViews[i].PlayDefeat(BattlePresentationSettings.ScaleDuration(0.32f)).WaitForCompletion();
                }

                if (levelUpToastView != null && levelUpToastView.IsBusyOrPending)
                {
                    yield return new WaitForSecondsRealtime(BattlePresentationSettings.ScaleDuration(0.30f));
                    yield return levelUpToastView.FlushAndWaitForCurrentSequenceRoutine(lowerPostCombatAnchor: true);
                }
                else
                {
                    levelUpToastView?.SetCombatDeferred(false);
                }
                onComplete?.Invoke();
                yield break;
            }

            if (targetView == null)
            {
                if (levelUpToastView != null && levelUpToastView.IsBusyOrPending)
                {
                    yield return levelUpToastView.FlushAndWaitForCurrentSequenceRoutine(lowerPostCombatAnchor: true);
                }
                else
                {
                    levelUpToastView?.SetCombatDeferred(false);
                }
                onComplete?.Invoke();
                yield break;
            }

            if (casterView != null && ReferenceEquals(casterView, targetView))
            {
                pixelVfxPlayer?.PlayAt("vfx_buff_shield", targetView.CombatVisualCenterWorldPosition, scale: 1.38f, playSfx: true);
                ShowCardFeedback(
                    targetView.CombatVisualCenterWorldPosition,
                    playResult.CardName,
                    new Color(0.46f, 0.88f, 1f, 1f));
                targetView.RefreshHealth();
                yield return new WaitForSecondsRealtime(BattlePresentationSettings.ScaleDuration(0.45f));
                if (levelUpToastView != null && levelUpToastView.IsBusyOrPending)
                {
                    yield return new WaitForSecondsRealtime(BattlePresentationSettings.ScaleDuration(0.30f));
                    yield return levelUpToastView.FlushAndWaitForCurrentSequenceRoutine(lowerPostCombatAnchor: true);
                }
                else
                {
                    levelUpToastView?.SetCombatDeferred(false);
                }
                onComplete?.Invoke();
                yield break;
            }

            if (casterView != null && playResult.TargetGrid.HasValue)
            {
                yield return casterView
                    .PlayActionLunge(playResult.TargetGrid.Value, BattlePresentationSettings.ScaleDuration(0.14f))
                    .WaitForCompletion();
            }

            if (playResult.AppliedAmount > 0)
            {
                pixelVfxPlayer?.PlayAt("vfx_hit_crit", targetView.CombatVisualCenterWorldPosition, scale: 1.22f);
                ShowCombatFeedback(targetView, true, playResult.AppliedAmount, false);
                targetView.RefreshHealth();
            }
            else if (playResult.ShieldAbsorbed > 0)
            {
                ShowCardFeedback(
                    targetView.CombatVisualCenterWorldPosition,
                    "护盾格挡",
                    new Color(0.58f, 0.94f, 1f, 1f));
                targetView.RefreshHealth();
            }

            yield return targetView.PlayHitReaction().WaitForCompletion();

            if (casterView != null)
            {
                yield return casterView
                    .PlayReturnToGrid(casterDestination, BattlePresentationSettings.ScaleDuration(0.16f))
                    .WaitForCompletion();
            }

            if (playResult.TargetDefeated)
            {
                yield return targetView.PlayDefeat(BattlePresentationSettings.ScaleDuration(0.32f)).WaitForCompletion();
            }

            if (levelUpToastView != null && levelUpToastView.IsBusyOrPending)
            {
                yield return new WaitForSecondsRealtime(BattlePresentationSettings.ScaleDuration(0.30f));
                yield return levelUpToastView.FlushAndWaitForCurrentSequenceRoutine(lowerPostCombatAnchor: true);
            }
            else
            {
                levelUpToastView?.SetCombatDeferred(false);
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
                targetView.CombatVisualCenterWorldPosition +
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
