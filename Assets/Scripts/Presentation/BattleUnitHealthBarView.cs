using DG.Tweening;
using FE.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// Updates a prefab-authored health bar with a Slay the Spire-style shield badge
    /// and Fire Emblem-style cross-flashing preview segments.
    /// </summary>
    public class BattleUnitHealthBarView : MonoBehaviour
    {
        [SerializeField] private Image fillImage;
        [SerializeField] private Image shieldFillImage;
        [SerializeField] private Image previewFillImage;
        [Header("StS Shield Badge")]
        [SerializeField] private GameObject shieldBadgeRoot;
        [SerializeField] private Image shieldBadgeImage;
        [SerializeField] private TMP_Text shieldValueText;
        [SerializeField] private Image shieldFrameImage;
        [SerializeField] private Color damagePreviewColor =
            new Color(1f, 0.78f, 0.24f, 0.92f);
        [SerializeField] private Color healPreviewColor =
            new Color(0.35f, 1f, 0.52f, 0.92f);
        [SerializeField] private Color shieldPreviewColor =
            new Color(0.58f, 0.94f, 1f, 0.92f);
        [SerializeField] private Color shieldBreakPreviewColor =
            new Color(1f, 0.42f, 0.34f, 0.96f);
        [SerializeField, Min(0.1f)] private float flashHalfPeriod = 0.38f;

        private Tween previewTween;
        private Tween shieldTween;
        private int cachedCurrentHp;
        private int cachedMaxHp;
        private int cachedShield;

        private void Awake()
        {
            ResolveReferences();
            ClearPreview();
        }

        public void Init(Faction faction)
        {
            ResolveReferences();

            if (fillImage != null)
            {
                fillImage.color = GetFactionColor(faction);
            }

            ClearPreview();
        }

        public void SetHealth(int currentHp, int maxHp, int shield = 0)
        {
            ResolveReferences();
            cachedCurrentHp = Mathf.Max(0, currentHp);
            cachedMaxHp = Mathf.Max(0, maxHp);
            cachedShield = Mathf.Max(0, shield);

            if (fillImage != null)
            {
                fillImage.fillAmount = cachedMaxHp <= 0
                    ? 0f
                    : Mathf.Clamp01(cachedCurrentHp / (float)cachedMaxHp);
            }

            ApplyShieldFill(cachedShield, 1f);
        }

        public void ShowDamagePreview(
            int currentHp,
            int maxHp,
            int currentShield,
            int incomingRawDamage)
        {
            ResolveReferences();
            ClearPreview();

            if (maxHp <= 0 || incomingRawDamage <= 0)
            {
                return;
            }

            int clampedShield = Mathf.Max(0, currentShield);
            int shieldAbsorbed = Mathf.Min(clampedShield, incomingRawDamage);
            int remainingShield = clampedShield - shieldAbsorbed;
            int hpDamage = Mathf.Max(0, incomingRawDamage - shieldAbsorbed);
            int projectedHp = Mathf.Max(0, currentHp - hpDamage);

            float currentRatio = Mathf.Clamp01(currentHp / (float)maxHp);
            float projectedRatio = Mathf.Clamp01(projectedHp / (float)maxHp);

            if (shieldAbsorbed > 0)
            {
                if (shieldBadgeRoot != null)
                {
                    StartShieldBadgePulse(
                        remainingShield,
                        remainingShield == 0 ? shieldBreakPreviewColor : shieldPreviewColor);
                }
                else if (shieldFillImage != null)
                {
                    StartShieldPulse(remainingShield);
                }
            }

            if (hpDamage > 0 && previewFillImage != null)
            {
                StartSegmentFlash(projectedRatio, currentRatio, damagePreviewColor);
            }
        }

        public void ShowHealPreview(int currentHp, int maxHp, int healAmount)
        {
            ResolveReferences();
            ClearPreview();

            if (maxHp <= 0 || healAmount <= 0 || previewFillImage == null)
            {
                return;
            }

            float currentRatio = Mathf.Clamp01(currentHp / (float)maxHp);
            int projectedHp = Mathf.Min(maxHp, currentHp + healAmount);
            float projectedRatio = Mathf.Clamp01(projectedHp / (float)maxHp);

            if (projectedRatio > currentRatio)
            {
                StartSegmentFlash(currentRatio, projectedRatio, healPreviewColor);
            }
        }

        public void ShowShieldPreview(
            int currentHp,
            int maxHp,
            int currentShield,
            int shieldAmount)
        {
            ResolveReferences();
            ClearPreview();

            if (maxHp <= 0 || shieldAmount <= 0)
            {
                return;
            }

            cachedCurrentHp = Mathf.Max(0, currentHp);
            cachedMaxHp = Mathf.Max(0, maxHp);
            cachedShield = Mathf.Max(0, currentShield);

            int projectedShield = cachedShield + shieldAmount;
            if (shieldBadgeRoot != null)
            {
                StartShieldBadgePulse(projectedShield, shieldPreviewColor);
            }
            else if (shieldFillImage != null)
            {
                StartShieldPulse(projectedShield);
            }
        }

        public void ClearPreview()
        {
            previewTween?.Kill();
            previewTween = null;
            shieldTween?.Kill();
            shieldTween = null;

            if (previewFillImage != null)
            {
                previewFillImage.enabled = false;
            }

            ApplyShieldDisplay(cachedShield, 1f);
        }

        public static Color GetFactionColor(Faction faction)
        {
            return faction == Faction.Player
                ? new Color(0.20f, 0.66f, 1.0f, 1f)
                : new Color(0.95f, 0.24f, 0.20f, 1f);
        }

        private void StartSegmentFlash(
            float startRatio,
            float endRatio,
            Color color)
        {
            RectTransform rect = previewFillImage.rectTransform;
            rect.anchorMin = new Vector2(Mathf.Clamp01(startRatio), 0f);
            rect.anchorMax = new Vector2(Mathf.Clamp01(endRatio), 1f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            previewFillImage.color = color;
            previewFillImage.enabled = true;
            previewTween = previewFillImage
                .DOFade(0.12f, flashHalfPeriod)
                .SetLoops(-1, LoopType.Yoyo)
                .SetEase(Ease.InOutSine)
                .SetUpdate(true);
        }

        private void StartShieldPulse(int displayedShield)
        {
            ApplyShieldFill(displayedShield, shieldPreviewColor.a);
            if (!shieldFillImage.enabled)
            {
                return;
            }

            shieldTween = shieldFillImage
                .DOFade(0.25f, flashHalfPeriod)
                .SetLoops(-1, LoopType.Yoyo)
                .SetEase(Ease.InOutSine)
                .SetUpdate(true);
        }

        private void StartShieldBadgePulse(int displayedShield, Color flashTint)
        {
            if (shieldBadgeRoot == null)
            {
                return;
            }

            shieldBadgeRoot.SetActive(true);
            if (shieldValueText != null)
            {
                shieldValueText.text = Mathf.Max(0, displayedShield).ToString();
            }

            if (shieldFrameImage != null)
            {
                shieldFrameImage.enabled = displayedShield > 0;
            }

            if (shieldBadgeImage != null)
            {
                shieldBadgeImage.color = Color.white;
                shieldTween = shieldBadgeImage
                    .DOColor(flashTint, flashHalfPeriod)
                    .SetLoops(-1, LoopType.Yoyo)
                    .SetEase(Ease.InOutSine)
                    .SetUpdate(true);
            }
        }

        private void ApplyShieldFill(int shieldAmount, float alpha)
        {
            ApplyShieldDisplay(shieldAmount, alpha);
        }

        private void ApplyShieldDisplay(int shieldAmount, float alpha)
        {
            bool hasShield = cachedMaxHp > 0 && shieldAmount > 0;

            if (shieldBadgeRoot != null)
            {
                shieldBadgeRoot.SetActive(hasShield);
                if (shieldBadgeImage != null)
                {
                    Color badgeColor = Color.white;
                    badgeColor.a = alpha;
                    shieldBadgeImage.color = badgeColor;
                }

                if (shieldValueText != null)
                {
                    shieldValueText.text = hasShield ? shieldAmount.ToString() : string.Empty;
                }

                if (shieldFrameImage != null)
                {
                    shieldFrameImage.enabled = hasShield;
                }

                if (shieldFillImage != null)
                {
                    shieldFillImage.enabled = false;
                    shieldFillImage.fillAmount = 0f;
                }

                return;
            }

            if (shieldFillImage == null)
            {
                return;
            }

            shieldFillImage.enabled = hasShield;
            if (!hasShield)
            {
                shieldFillImage.fillAmount = 0f;
                return;
            }

            shieldFillImage.fillAmount = Mathf.Clamp01(
                shieldAmount / (float)cachedMaxHp);
            Color color = shieldPreviewColor;
            color.a = alpha;
            shieldFillImage.color = color;
        }

        private void ResolveReferences()
        {
            if (fillImage == null)
            {
                Transform fill = transform.Find("Fill");
                if (fill != null)
                {
                    fillImage = fill.GetComponent<Image>();
                }
            }

            if (shieldFillImage == null)
            {
                Transform shield = transform.Find("ShieldFill");
                if (shield != null)
                {
                    shieldFillImage = shield.GetComponent<Image>();
                }
            }

            if (previewFillImage == null)
            {
                Transform preview = transform.Find("Fill/PreviewFill");
                if (preview != null)
                {
                    previewFillImage = preview.GetComponent<Image>();
                }
            }

            if (shieldBadgeRoot == null)
            {
                Transform badge = transform.Find("ShieldBadge");
                if (badge != null)
                {
                    shieldBadgeRoot = badge.gameObject;
                }
            }

            if (shieldBadgeImage == null && shieldBadgeRoot != null)
            {
                shieldBadgeImage = shieldBadgeRoot.GetComponent<Image>();
            }

            if (shieldValueText == null && shieldBadgeRoot != null)
            {
                shieldValueText = shieldBadgeRoot.GetComponentInChildren<TMP_Text>(true);
            }

            if (shieldFrameImage == null)
            {
                Transform frame = transform.Find("ShieldFrame");
                if (frame != null)
                {
                    shieldFrameImage = frame.GetComponent<Image>();
                }
            }
        }

        private void OnDestroy()
        {
            previewTween?.Kill();
            previewTween = null;
            shieldTween?.Kill();
            shieldTween = null;
        }
    }
}
