using System.Collections.Generic;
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

        private const int MaxDisplayedStatusBadges = 3;
        private const float StatusBadgeSize = 14f;
        private static Sprite cachedCircleBadgeSprite;

        private struct StatusBadgeSlot
        {
            public GameObject Root;
            public Image Background;
            public TMP_Text GlyphText;
        }

        private readonly List<StatusBadgeSlot> statusBadgeSlots = new();
        private readonly List<string> visibleStatusLabels = new();
        private RectTransform statusBadgeRow;
        private Tween previewTween;
        private Tween shieldTween;
        private int cachedCurrentHp;
        private int cachedMaxHp;
        private int cachedShield;

        public int VisibleStatusBadgeCount { get; private set; }
        public IReadOnlyList<string> VisibleStatusLabels => visibleStatusLabels;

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

        public void SetStatuses(IReadOnlyList<UnitStatusInstance> statuses)
        {
            ResolveReferences();
            visibleStatusLabels.Clear();
            VisibleStatusBadgeCount = 0;

            if (statuses == null || statuses.Count == 0)
            {
                if (statusBadgeRow != null)
                {
                    statusBadgeRow.gameObject.SetActive(false);
                }

                return;
            }

            var badges = new List<(string glyph, Color color)>();
            var seenGlyphs = new HashSet<string>();

            for (int i = 0; i < statuses.Count; i++)
            {
                if (!TryMapStatusBadge(statuses[i], out string glyph, out Color color))
                {
                    continue;
                }

                if (seenGlyphs.Add(glyph))
                {
                    badges.Add((glyph, color));
                }
            }

            if (badges.Count == 0)
            {
                if (statusBadgeRow != null)
                {
                    statusBadgeRow.gameObject.SetActive(false);
                }

                return;
            }

            EnsureStatusBadgeRow();
            statusBadgeRow.gameObject.SetActive(true);

            bool hasOverflow = badges.Count > MaxDisplayedStatusBadges;
            int visibleDirectCount = hasOverflow ? MaxDisplayedStatusBadges : badges.Count;
            int slotCount = hasOverflow ? MaxDisplayedStatusBadges + 1 : visibleDirectCount;
            EnsureStatusBadgeSlotCount(slotCount);

            for (int i = 0; i < statusBadgeSlots.Count; i++)
            {
                StatusBadgeSlot slot = statusBadgeSlots[i];
                if (i < visibleDirectCount)
                {
                    slot.Root.SetActive(true);
                    slot.Background.color = badges[i].color;
                    slot.GlyphText.text = badges[i].glyph;
                    slot.GlyphText.fontSize = 9.5f;
                    visibleStatusLabels.Add(badges[i].glyph);
                }
                else if (hasOverflow && i == MaxDisplayedStatusBadges)
                {
                    int overflow = badges.Count - MaxDisplayedStatusBadges;
                    string overflowLabel = $"+{overflow}";
                    slot.Root.SetActive(true);
                    slot.Background.color = new Color(0.23f, 0.26f, 0.32f, 1f);
                    slot.GlyphText.text = overflowLabel;
                    slot.GlyphText.fontSize = 8f;
                    visibleStatusLabels.Add(overflowLabel);
                }
                else
                {
                    slot.Root.SetActive(false);
                }
            }

            VisibleStatusBadgeCount = visibleStatusLabels.Count;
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

        private void EnsureStatusBadgeRow()
        {
            if (statusBadgeRow != null)
            {
                return;
            }

            Transform existing = transform.Find("StatusBadgeRow");
            if (existing is RectTransform existingRect)
            {
                statusBadgeRow = existingRect;
                return;
            }

            var rowGo = new GameObject(
                "StatusBadgeRow",
                typeof(RectTransform),
                typeof(HorizontalLayoutGroup));
            statusBadgeRow = rowGo.GetComponent<RectTransform>();
            statusBadgeRow.SetParent(transform, false);
            statusBadgeRow.anchorMin = new Vector2(1f, 0.5f);
            statusBadgeRow.anchorMax = new Vector2(1f, 0.5f);
            statusBadgeRow.pivot = new Vector2(0f, 0.5f);
            statusBadgeRow.anchoredPosition = new Vector2(4f, 0f);
            statusBadgeRow.sizeDelta = new Vector2(72f, StatusBadgeSize);

            HorizontalLayoutGroup layout = rowGo.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 2f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
        }

        private void EnsureStatusBadgeSlotCount(int targetCount)
        {
            TMP_FontAsset sharedFont = shieldValueText != null && shieldValueText.font != null
                ? shieldValueText.font
                : TMP_Settings.defaultFontAsset;
            Sprite circleSprite = GetCircleBadgeSprite();

            while (statusBadgeSlots.Count < targetCount)
            {
                int index = statusBadgeSlots.Count;
                var badgeGo = new GameObject(
                    $"StatusBadge_{index}",
                    typeof(RectTransform),
                    typeof(Image));
                var badgeRect = badgeGo.GetComponent<RectTransform>();
                badgeRect.SetParent(statusBadgeRow, false);
                badgeRect.sizeDelta = new Vector2(StatusBadgeSize, StatusBadgeSize);

                Image bg = badgeGo.GetComponent<Image>();
                bg.sprite = circleSprite;
                bg.type = Image.Type.Simple;
                bg.raycastTarget = false;

                var textGo = new GameObject("Glyph", typeof(RectTransform), typeof(TextMeshProUGUI));
                var textRect = textGo.GetComponent<RectTransform>();
                textRect.SetParent(badgeRect, false);
                textRect.anchorMin = Vector2.zero;
                textRect.anchorMax = Vector2.one;
                textRect.offsetMin = Vector2.zero;
                textRect.offsetMax = Vector2.zero;

                var label = textGo.GetComponent<TextMeshProUGUI>();
                if (sharedFont != null)
                {
                    label.font = sharedFont;
                }

                label.alignment = TextAlignmentOptions.Center;
                label.fontStyle = FontStyles.Bold;
                label.fontSize = 9.5f;
                label.color = Color.white;
                label.enableWordWrapping = false;
                label.overflowMode = TextOverflowModes.Overflow;
                label.raycastTarget = false;

                statusBadgeSlots.Add(new StatusBadgeSlot
                {
                    Root = badgeGo,
                    Background = bg,
                    GlyphText = label
                });
            }
        }

        private static bool TryMapStatusBadge(
            UnitStatusInstance status,
            out string glyph,
            out Color color)
        {
            switch (status.Type)
            {
                case UnitStatusType.Rooted:
                    glyph = "禁";
                    color = new Color(0.78f, 0.29f, 0.29f, 1f);
                    return true;
                case UnitStatusType.PercentMaxHpDot:
                    glyph = "血";
                    color = new Color(0.66f, 0.14f, 0.22f, 1f);
                    return true;
                case UnitStatusType.Poisoned:
                    glyph = "毒";
                    color = new Color(0.35f, 0.65f, 0.24f, 1f);
                    return true;
                case UnitStatusType.NextStrikeDamageBonus:
                    glyph = "攻";
                    color = new Color(0.85f, 0.35f, 0.17f, 1f);
                    return true;
                case UnitStatusType.NextStrikeCritBonus:
                    glyph = "暴";
                    color = new Color(0.83f, 0.63f, 0.14f, 1f);
                    return true;
                case UnitStatusType.AttackSpeedBonus:
                    glyph = "速";
                    color = new Color(0.18f, 0.66f, 0.49f, 1f);
                    return true;
                case UnitStatusType.ApplyPoisonOnHit:
                    glyph = "淬";
                    color = new Color(0.50f, 0.72f, 0.20f, 1f);
                    return true;
                case UnitStatusType.Broken:
                    glyph = "破";
                    color = new Color(0.95f, 0.56f, 0.14f, 1f);
                    return true;
                case UnitStatusType.MovementDelta when status.Value > 0:
                    glyph = "疾";
                    color = new Color(0.22f, 0.71f, 0.54f, 1f);
                    return true;
                case UnitStatusType.MovementDelta when status.Value < 0:
                    glyph = "缓";
                    color = new Color(0.56f, 0.36f, 0.24f, 1f);
                    return true;
                default:
                    glyph = string.Empty;
                    color = default;
                    return false;
            }
        }

        private static Sprite GetCircleBadgeSprite()
        {
            if (cachedCircleBadgeSprite != null)
            {
                return cachedCircleBadgeSprite;
            }

            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "RuntimeCircleBadge",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float center = (size - 1) * 0.5f;
            float outerRadius = size * 0.48f;
            float edgeSoftness = 1.4f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01((outerRadius - dist) / edgeSoftness);
                    // Slight dark rim improves legibility against bright grass tiles
                    bool isRim = dist >= outerRadius - 2.6f && alpha > 0.05f;
                    Color pixel = isRim
                        ? new Color(0.12f, 0.14f, 0.18f, alpha)
                        : new Color(1f, 1f, 1f, alpha);
                    texture.SetPixel(x, y, pixel);
                }
            }

            texture.Apply();
            cachedCircleBadgeSprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                32f);
            return cachedCircleBadgeSprite;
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
