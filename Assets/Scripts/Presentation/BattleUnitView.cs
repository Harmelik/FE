using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using FE.Battle;
using FE.Core;
using UnityEngine;

namespace FE.Presentation
{
    /// <summary>
    /// 
    /// </summary>
    public class BattleUnitView : MonoBehaviour
    {
        private BattleUnit battleUnit;
        private GridGeometry gg;
        private GridMapView gridMapView;
        [SerializeField] private MeshRenderer mesh;
        [SerializeField] private Transform modelRoot;
        [SerializeField] private BattleUnitWorldHudView worldHudView;
        [SerializeField] private Material playerMaterial;
        [SerializeField] private Material enemyMaterial;
        [SerializeField] private float offsetY;
        [SerializeField, Min(0f)] private float threatAnchorHeight = 0.75f;
        [Header("HD-2D Billboard Sprite")]
        [SerializeField] private bool useHd2dSpritePresentation = true;
        [SerializeField] private HD2DUnitSpriteSet spriteSetOverride;
        private Sequence previewTween;
        private Tween combatTween;
        private Vector3 defaultScale;
        private MaterialPropertyBlock propertyBlock;
        private Color baseMaterialColor;
        private BattleUnitHealthBarView overlayHealthBar;
        private HD2DUnitSpritePresenter spritePresenter;

        public HD2DUnitSpritePresenter SpritePresenter => spritePresenter;
        public BattleUnit BoundUnit => battleUnit;
        public bool IsHealthBarHiddenForCombat { get; private set; }

        public Vector3 CombatVisualCenterWorldPosition
        {
            get
            {
                if (spritePresenter != null &&
                    spritePresenter.SpriteRenderer != null &&
                    spritePresenter.SpriteRenderer.bounds.size.sqrMagnitude > 0.001f)
                {
                    return spritePresenter.SpriteRenderer.bounds.center;
                }

                return transform.position;
            }
        }

        public Vector3 HealthBarAnchorWorldPosition =>
            new Vector3(transform.position.x, transform.position.y - 0.58f, transform.position.z);

        public void SetCombatHealthBarHidden(bool hidden)
        {
            IsHealthBarHiddenForCombat = hidden;
            bool shouldShow = !hidden && gameObject.activeInHierarchy;
            if (overlayHealthBar != null)
            {
                overlayHealthBar.gameObject.SetActive(shouldShow);
            }
            else if (worldHudView != null)
            {
                worldHudView.gameObject.SetActive(shouldShow);
            }
        }

        public void BindOverlayHealthBar(BattleUnitHealthBarView bar)
        {
            overlayHealthBar = bar;
            if (worldHudView != null && bar != null)
            {
                worldHudView.gameObject.SetActive(false);
            }

            RefreshHealth();
        }

        public void Init(
            BattleUnit unit,
            GridGeometry gg,
            GridMapView gridMapView)
        {
            if(unit == null || gg == null || gridMapView == null) return;
            battleUnit = unit;
            this.gg = gg;
            this.gridMapView = gridMapView;
            modelRoot ??= transform;
            defaultScale = modelRoot.localScale;
            worldHudView?.Bind(unit, Camera.main);

            switch (battleUnit.Fac)
            {
                case Faction.Player:
                {
                        mesh.sharedMaterial = playerMaterial;
                } break;
                case Faction.Enemy:
                {
                        mesh.sharedMaterial = enemyMaterial;
                } break;
            }

            baseMaterialColor = mesh != null && mesh.sharedMaterial != null
                ? mesh.sharedMaterial.color
                : Color.white;
            transform.position = GetUnitWorldPosition(battleUnit.CurGrid);
            ConfigureHd2dSpriteIfEnabled();
            RefreshHealth();
        }

        private void ConfigureHd2dSpriteIfEnabled()
        {
            if (!useHd2dSpritePresentation || battleUnit == null)
            {
                return;
            }

            if (spritePresenter == null)
            {
                Transform existing = transform.Find("HD2DSpriteRoot");
                GameObject spriteGo = existing != null
                    ? existing.gameObject
                    : new GameObject("HD2DSpriteRoot");
                if (existing == null)
                {
                    spriteGo.transform.SetParent(transform, false);
                }

                spritePresenter = spriteGo.GetComponent<HD2DUnitSpritePresenter>();
                if (spritePresenter == null)
                {
                    spritePresenter = spriteGo.AddComponent<HD2DUnitSpritePresenter>();
                }
            }

            spritePresenter.Bind(battleUnit, offsetY, spriteSetOverride);
            if (mesh != null)
            {
                mesh.enabled = false;
            }
        }

        public Vector3 ThreatAnchorPosition =>
            transform.position +
            Vector3.up * threatAnchorHeight;

        public void MoveToPreviewPosition(GridCoord grid)
        {
            previewTween?.Kill();

            Vector3 destination = GetUnitWorldPosition(grid);
            UpdateFacingToward(destination - transform.position);
            spritePresenter?.SetMoving(true);

            previewTween = DOTween.Sequence();

            previewTween.Append(
                DOTween.To(
                    () => transform.position,
                    value => transform.position = value,
                    destination,
                    0.2f));

            previewTween.OnComplete(() => spritePresenter?.SetMoving(false));
            previewTween.Play();
        }

        public void MoveToPreviewPositionByPath(
            IReadOnlyList<GridCoord> path)
        {
            MoveToPreviewPositionByPath(path, null);
        }

        public void MoveToPreviewPositionByPath(
            IReadOnlyList<GridCoord> path, Action onComplete)
        {
            previewTween?.Kill();
            previewTween = null;

            if (path == null || path.Count == 0)
            {
                onComplete?.Invoke();
                return;
            }

            if (path.Count == 1)
            {
                transform.position =
                    GetUnitWorldPosition(path[0]);
                onComplete?.Invoke();
                return;
            }

            Sequence sequence = DOTween.Sequence();
            previewTween = sequence;
            spritePresenter?.SetMoving(true);

            Vector3 prevPos = transform.position;
            foreach (GridCoord grid in path)
            {
                Vector3 nextPos = GetUnitWorldPosition(grid);
                Vector3 stepDir = nextPos - prevPos;
                if (stepDir.sqrMagnitude > 0.0001f)
                {
                    sequence.AppendCallback(() => UpdateFacingToward(stepDir));
                }

                sequence.Append(
                    DOTween.To(
                        () => transform.position,
                        value => transform.position = value,
                        nextPos,
                        0.06f));
                prevPos = nextPos;
            }

            sequence.OnComplete(() =>
            {
                spritePresenter?.SetMoving(false);
                if (ReferenceEquals(previewTween, sequence))
                {
                    previewTween = null;
                }

                onComplete?.Invoke();
            }).Play();
        }

        public IEnumerator MoveToPositionByPathRoutine(
            IReadOnlyList<GridCoord> path,
            float stepDuration = 0.06f)
        {
            previewTween?.Kill();
            previewTween = null;

            if (path == null || path.Count == 0)
            {
                yield break;
            }

            if (path.Count == 1)
            {
                transform.position =
                    GetUnitWorldPosition(path[0]);
                yield break;
            }

            float safeStepDuration = Mathf.Max(0.02f, stepDuration);
            Sequence sequence = DOTween.Sequence();
            previewTween = sequence;
            spritePresenter?.SetMoving(true);

            Vector3 prevPos = transform.position;
            for (int i = 1; i < path.Count; i++)
            {
                GridCoord destination = path[i];
                Vector3 nextPos = GetUnitWorldPosition(destination);
                Vector3 stepDir = nextPos - prevPos;
                if (stepDir.sqrMagnitude > 0.0001f)
                {
                    sequence.AppendCallback(() => UpdateFacingToward(stepDir));
                }

                sequence.Append(
                    DOTween.To(
                        () => transform.position,
                        value => transform.position = value,
                        nextPos,
                        safeStepDuration));
                prevPos = nextPos;
            }

            yield return sequence
                .Play()
                .WaitForCompletion();

            spritePresenter?.SetMoving(false);
            if (ReferenceEquals(previewTween, sequence))
            {
                previewTween = null;
            }
        }

        public void RefreshToDefaultPosition()
        {
            previewTween?.Kill();
            previewTween = null;

            combatTween?.Kill();
            combatTween = null;

            transform.position = GetUnitWorldPosition(battleUnit.CurGrid);
            if (modelRoot != null)
            {
                modelRoot.localScale = defaultScale;
            }

            spritePresenter?.SetMoving(false);
            spritePresenter?.ResetScale();
        }

        private void UpdateFacingToward(Vector3 worldDelta)
        {
            if (spritePresenter != null &&
                (worldDelta.x * worldDelta.x + worldDelta.z * worldDelta.z) > 0.0001f)
            {
                spritePresenter.SetLogicalFacing(worldDelta);
            }
        }


        public Tween PlayActionLunge(GridCoord targetGrid)
        {
            return PlayActionLunge(targetGrid, 0.14f);
        }

        public Tween PlayActionLunge(GridCoord targetGrid, float duration)
        {
            CancelCombatAnimation();

            Vector3 targetWorldPosition =
                GetUnitWorldPosition(targetGrid);
            Vector3 direction =
                targetWorldPosition - transform.position;
            direction.y = 0f;

            if (direction.sqrMagnitude <= 0.0001f)
            {
                return null;
            }

            Vector3 dirNorm = direction.normalized;
            UpdateFacingToward(dirNorm);
            Vector3 startPos = transform.position;
            float total = Mathf.Max(0.06f, duration);
            Sequence seq = DOTween.Sequence().SetUpdate(true);
            seq.Append(transform.DOMove(startPos - dirNorm * 0.08f, total * 0.28f).SetEase(Ease.OutQuad));
            seq.Append(transform.DOMove(startPos + dirNorm * 0.30f, total * 0.72f).SetEase(Ease.InQuad));
            combatTween = seq;
            return combatTween;
        }

        public Tween PlayRangedAttackPose(GridCoord targetGrid, float duration = 0.16f)
        {
            CancelCombatAnimation();
            Vector3 targetWorldPosition = GetUnitWorldPosition(targetGrid);
            Vector3 direction = targetWorldPosition - transform.position;
            direction.y = 0f;
            Vector3 dirNorm = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.right;
            UpdateFacingToward(dirNorm);

            Vector3 startPos = transform.position;
            float total = Mathf.Max(0.06f, duration);
            Sequence seq = DOTween.Sequence().SetUpdate(true);
            seq.Append(transform.DOMove(startPos - dirNorm * 0.10f, total * 0.45f).SetEase(Ease.OutQuad));
            seq.Append(transform.DOMove(startPos, total * 0.55f).SetEase(Ease.OutBack));
            combatTween = seq;
            return combatTween;
        }

        public Tween PlayDodgeSlip(GridCoord attackerGrid, float duration = 0.22f)
        {
            CancelCombatAnimation();
            Vector3 attackerPos = GetUnitWorldPosition(attackerGrid);
            Vector3 away = transform.position - attackerPos;
            away.y = 0f;
            Vector3 dirNorm = away.sqrMagnitude > 0.0001f ? away.normalized : Vector3.right;
            Vector3 side = new Vector3(-dirNorm.z, 0f, dirNorm.x) * 0.18f + dirNorm * 0.12f;

            Vector3 startPos = transform.position;
            float total = Mathf.Max(0.10f, duration);
            Sequence seq = DOTween.Sequence().SetUpdate(true);
            seq.Append(transform.DOMove(startPos + side, total * 0.35f).SetEase(Ease.OutCubic));
            seq.AppendInterval(total * 0.25f);
            seq.Append(transform.DOMove(startPos, total * 0.40f).SetEase(Ease.OutQuad));
            combatTween = seq;
            return combatTween;
        }

        public Tween PlayHitReaction()
        {
            return PlayHitReaction(0.16f, 0.09f);
        }

        public Tween PlayHitReaction(float duration, float strength)
        {
            CancelCombatAnimation();
            spritePresenter?.TriggerHitFlash(Mathf.Max(0.08f, duration * 1.15f));
            combatTween = transform
                .DOShakePosition(
                    Mathf.Max(0.06f, duration),
                    Mathf.Max(0.03f, strength),
                    8,
                    45f,
                    false,
                    true)
                .SetEase(Ease.OutQuad)
                .SetUpdate(true);
            return combatTween;
        }

        public Tween PlayReturnToGrid(GridCoord originGrid)
        {
            return PlayReturnToGrid(originGrid, 0.16f);
        }

        public Tween PlayReturnToGrid(GridCoord originGrid, float duration)
        {
            CancelCombatAnimation();

            combatTween = transform
                .DOMove(
                    GetUnitWorldPosition(originGrid),
                    Mathf.Max(0.06f, duration))
                .SetEase(Ease.OutQuad)
                .SetUpdate(true);
            return combatTween;
        }

        public Tween PlayDefeat()
        {
            return PlayDefeat(0.32f);
        }

        public Tween PlayDefeat(float duration)
        {
            CancelCombatAnimation();
            spritePresenter?.TriggerHitFlash(Mathf.Max(0.14f, duration * 0.65f));
            Transform scaleTarget = spritePresenter != null
                ? spritePresenter.transform
                : modelRoot;
            float total = Mathf.Max(0.12f, duration);
            Sequence seq = DOTween.Sequence().SetUpdate(true);
            seq.AppendInterval(total * 0.25f);
            seq.Append(scaleTarget.DOScale(0f, total * 0.75f).SetEase(Ease.InBack));
            combatTween = seq;
            return combatTween;
        }

        public void CancelCombatAnimation()
        {
            combatTween?.Kill();
            combatTween = null;
        }

        private Vector3 GetUnitWorldPosition(GridCoord grid)
        {
            return gridMapView.GetWorldPosition(
                grid,
                offsetY);
        }

        public void SetGrayed(bool isGrayed)
        {
            spritePresenter?.SetGrayed(isGrayed);
            if (mesh == null || mesh.sharedMaterial == null)
            {
                return;
            }

            propertyBlock ??= new MaterialPropertyBlock();
            mesh.GetPropertyBlock(propertyBlock);
            propertyBlock.SetColor(
                "_Color",
                isGrayed
                    ? Color.Lerp(baseMaterialColor, Color.gray, 0.7f)
                    : baseMaterialColor);
            mesh.SetPropertyBlock(propertyBlock);
        }

        public void RefreshHealth()
        {
            if (spritePresenter != null && battleUnit != null)
            {
                WeaponCategory cat = battleUnit.EquippedWeapon != null
                    ? battleUnit.EquippedWeapon.Category
                    : WeaponCategory.Sword;
                spritePresenter.RefreshWeaponVisual(cat);
            }

            if (overlayHealthBar != null && battleUnit != null)
            {
                overlayHealthBar.SetUnitIdentity(
                    battleUnit.EquippedWeapon,
                    battleUnit.IsCommander || battleUnit.IsBoss,
                    battleUnit.Fac);
                overlayHealthBar.SetHealth(
                    battleUnit.CurHP,
                    battleUnit.BaseStats.MaxHP,
                    battleUnit.Shield);
                overlayHealthBar.SetStatuses(battleUnit.Statuses);
                return;
            }

            worldHudView?.RefreshHealth();
        }

        public void ShowBreakPreview(bool willBreak)
        {
            overlayHealthBar?.ShowBreakPreview(willBreak);
        }

        public void ShowDamagePreview(int incomingRawDamage)
        {
            if (overlayHealthBar != null && battleUnit != null)
            {
                overlayHealthBar.ShowDamagePreview(
                    battleUnit.CurHP,
                    battleUnit.BaseStats.MaxHP,
                    battleUnit.Shield,
                    incomingRawDamage);
                return;
            }

            worldHudView?.ShowDamagePreview(incomingRawDamage);
        }

        public void ShowHealPreview(int healAmount)
        {
            if (overlayHealthBar != null && battleUnit != null)
            {
                overlayHealthBar.ShowHealPreview(
                    battleUnit.CurHP,
                    battleUnit.BaseStats.MaxHP,
                    healAmount);
                return;
            }

            worldHudView?.ShowHealPreview(healAmount);
        }

        public void ShowShieldPreview(int shieldAmount, int healAmount = 0)
        {
            if (overlayHealthBar != null && battleUnit != null)
            {
                overlayHealthBar.ShowShieldPreview(
                    battleUnit.CurHP,
                    battleUnit.BaseStats.MaxHP,
                    battleUnit.Shield,
                    shieldAmount, healAmount);
                return;
            }

            worldHudView?.ShowShieldPreview(shieldAmount, healAmount);
        }

        public void ClearHealthPreview()
        {
            if (overlayHealthBar != null)
            {
                overlayHealthBar.ClearPreview();
                return;
            }

            worldHudView?.ClearHealthPreview();
        }

        private void OnDestroy()
        {
            previewTween?.Kill();
            previewTween = null;

            combatTween?.Kill();
            combatTween = null;
        }
    }
}

