using DG.Tweening;
using FE.Core;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// Updates a prefab-authored world-space health bar with shield display
    /// and Fire Emblem-style cross-flashing preview segments.
    /// </summary>
    public class BattleUnitHealthBarView : MonoBehaviour
    {
        [SerializeField] private Image fillImage;
        [SerializeField] private Image shieldFillImage;
        [SerializeField] private Image previewFillImage;
        [SerializeField] private Color damagePreviewColor =
            new Color(1f, 0.78f, 0.24f, 0.92f);
        [SerializeField] private Color healPreviewColor =
            new Color(0.35f, 1f, 0.52f, 0.92f);
        [SerializeField] private Color shieldPreviewColor =
            new Color(0.58f, 0.94f, 1f, 0.92f);
        [SerializeField, Min(0.1f)] private float flashHalfPeriod = 0.38f;

        private Tween previewTween;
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

            int shieldAbsorbed = Mathf.Min(Mathf.Max(0, currentShield), incomingRawDamage);
            int hpDamage = Mathf.Max(0, incomingRawDamage - shieldAbsorbed);
            int projectedHp = Mathf.Max(0, currentHp - hpDamage);

            float currentRatio = Mathf.Clamp01(currentHp / (float)maxHp);
            float projectedRatio = Mathf.Clamp01(projectedHp / (float)maxHp);

            if (hpDamage > 0 && previewFillImage != null)
            {
                StartSegmentFlash(projectedRatio, currentRatio, damagePreviewColor);
            }
            else if (shieldAbsorbed > 0 && shieldFillImage != null)
            {
                StartShieldPulse(currentShield);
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

            if (maxHp <= 0 || shieldAmount <= 0 || shieldFillImage == null)
            {
                return;
            }

            cachedCurrentHp = Mathf.Max(0, currentHp);
            cachedMaxHp = Mathf.Max(0, maxHp);
            cachedShield = Mathf.Max(0, currentShield);

            int projectedShield = cachedShield + shieldAmount;
            StartShieldPulse(projectedShield);
        }

        public void ClearPreview()
        {
            previewTween?.Kill();
            previewTween = null;

            if (previewFillImage != null)
            {
                previewFillImage.enabled = false;
            }

            ApplyShieldFill(cachedShield, 1f);
        }

        public static Color GetFactionColor(Faction faction)
        {
            return faction == Faction.Player
                ? new Color(0.16f, 0.62f, 1f, 1f)
                : new Color(1f, 0.18f, 0.12f, 1f);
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

            previewTween = shieldFillImage
                .DOFade(0.25f, flashHalfPeriod)
                .SetLoops(-1, LoopType.Yoyo)
                .SetEase(Ease.InOutSine)
                .SetUpdate(true);
        }

        private void ApplyShieldFill(int shieldAmount, float alpha)
        {
            if (shieldFillImage == null)
            {
                return;
            }

            bool hasShield = cachedMaxHp > 0 && shieldAmount > 0;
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
        }

        private void OnDestroy()
        {
            previewTween?.Kill();
            previewTween = null;
        }
    }
}
