using System;
using FE.Core;
using FE.Core.Config;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// Hearthstone Scheme A collection card slot representing a CardUpgradeFamily:
    /// - Left-click card face: add or in-place replace upgrade/downgrade
    /// - Drag card face to right deck panel: physical drag-in
    /// - Right-click card face: open enlarged inspection modal with upgrade comparison
    /// - Hover + mouse wheel (or click bottom dots ◀ ○ ● ○ ▶): cycle Lv0/Lv2/Lv4 variants
    /// </summary>
    public sealed class PrepCardTileView : MonoBehaviour,
        IPointerEnterHandler,
        IPointerExitHandler,
        IPointerClickHandler,
        IBeginDragHandler,
        IDragHandler,
        IEndDragHandler,
        IScrollHandler
    {
        private const int MaxDots = 5;
        private const float PageWheelCooldownSec = 0.12f;

        private bool isBuilt;
        private CardUpgradeFamily family;
        private int selectedVariantIndex;
        private Func<int, int> copiesInDeckLookup;
        private Func<int, int> otherVariantInDeckXpLookup;
        private Func<string, Sprite> iconLookup;
        private bool isDraggingCard;
        private float lastWheelTime;

        private Image faceBg;
        private Outline faceOutline;
        private Image headerAccent;
        private Image costBg;
        private TMP_Text costText;
        private readonly Image[] xpDiamonds = new Image[5];
        private TMP_Text xpFallbackText;
        private Image artworkImage;
        private TMP_Text titleText;
        private TMP_Text subtitleText;
        private TMP_Text descText;
        private Image statusBadgeBg;
        private TMP_Text statusBadgeText;

        private GameObject pagerRow;
        private Button prevDotBtn;
        private Button nextDotBtn;
        private readonly Button[] dotButtons = new Button[MaxDots];
        private readonly Image[] dotImages = new Image[MaxDots];
        private TMP_Text levelCaptionText;

        public CardUpgradeFamily Family => family;
        public int SelectedVariantIndex => selectedVariantIndex;
        public CardUpgradeVariantState CurrentVariant =>
            family != null && selectedVariantIndex >= 0 && selectedVariantIndex < family.Variants.Count
                ? family.Variants[selectedVariantIndex]
                : null;

        public event Action<PrepCardTileView, CardConfig> CardClicked;
        public event Action<PrepCardTileView, int> VariantChanged;
        public event Action<CardConfig, RectTransform> VariantHovered;
        public event Action HoverExited;
        public event Action<int> PageSwipeRequested;
        public event Action<PrepCardTileView, CardConfig, Vector2> CardDragStarted;
        public event Action<Vector2> CardDragging;
        public event Action<PrepCardTileView, CardConfig, Vector2> CardDragEnded;
        public event Action<CardUpgradeFamily, int> CardInspectRequested;

        public void EnsureBuilt()
        {
            if (isBuilt)
            {
                return;
            }

            isBuilt = true;
            RectTransform root = transform as RectTransform;
            if (root == null)
            {
                return;
            }

            // Card face (upper area leaving 38px below for dot-pager)
            faceBg = PrepUiTheme.CreatePanel("CardFace", root, PrepUiTheme.InkBgCardFace, PrepUiTheme.GoldBorder);
            PrepUiTheme.Stretch(faceBg.rectTransform, 0f, 38f, 0f, 0f);
            faceBg.raycastTarget = true;
            faceOutline = faceBg.GetComponent<Outline>();

            // Forward pointer/drag/scroll events from the card face image to this component cleanly.
            CardFaceEventRelay relay = faceBg.gameObject.AddComponent<CardFaceEventRelay>();
            relay.Bind(this);

            // Top color header bar
            headerAccent = PrepUiTheme.CreatePanel("HeaderAccent", faceBg.transform, PrepUiTheme.GoldBorder);
            headerAccent.rectTransform.anchorMin = new Vector2(0f, 1f);
            headerAccent.rectTransform.anchorMax = new Vector2(1f, 1f);
            headerAccent.rectTransform.pivot = new Vector2(0.5f, 1f);
            headerAccent.rectTransform.anchoredPosition = Vector2.zero;
            headerAccent.rectTransform.sizeDelta = new Vector2(0f, 9f);
            headerAccent.raycastTarget = false;

            // Energy cost badge (top-left)
            costBg = PrepUiTheme.CreatePanel("CostBadge", faceBg.transform, new Color(0.10f, 0.22f, 0.36f, 0.98f), PrepUiTheme.GoldBright);
            costBg.rectTransform.anchorMin = new Vector2(0f, 1f);
            costBg.rectTransform.anchorMax = new Vector2(0f, 1f);
            costBg.rectTransform.pivot = new Vector2(0f, 1f);
            costBg.rectTransform.anchoredPosition = new Vector2(10f, -15f);
            costBg.rectTransform.sizeDelta = new Vector2(38f, 38f);
            costBg.raycastTarget = false;
            costText = PrepUiTheme.CreateText("CostText", costBg.transform, "1", 21f, PrepUiTheme.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(costText.rectTransform);

            // XP diamonds (top-right)
            RectTransform xpRow = PrepUiTheme.CreateRect("XpRow", faceBg.transform);
            xpRow.anchorMin = new Vector2(1f, 1f);
            xpRow.anchorMax = new Vector2(1f, 1f);
            xpRow.pivot = new Vector2(1f, 1f);
            xpRow.anchoredPosition = new Vector2(-10f, -22f);
            xpRow.sizeDelta = new Vector2(116f, 20f);

            for (int i = 0; i < xpDiamonds.Length; i++)
            {
                RectTransform dRect = PrepUiTheme.CreateRect($"XpGem_{i}", xpRow);
                dRect.anchorMin = new Vector2(1f, 0.5f);
                dRect.anchorMax = new Vector2(1f, 0.5f);
                dRect.pivot = new Vector2(1f, 0.5f);
                dRect.anchoredPosition = new Vector2(-i * 17f, 0f);
                dRect.sizeDelta = new Vector2(15f, 15f);
                Image img = dRect.gameObject.AddComponent<Image>();
                img.sprite = PrepUiTheme.GetDiamondSprite();
                img.color = PrepUiTheme.GoldBright;
                img.raycastTarget = false;
                xpDiamonds[i] = img;
            }

            xpFallbackText = PrepUiTheme.CreateText("XpZero", xpRow, "0XP", 12f, PrepUiTheme.TextMuted, TextAlignmentOptions.Right, FontStyles.Bold);
            PrepUiTheme.Stretch(xpFallbackText.rectTransform);

            // Artwork banner (bigger & cleaner now that the bottom status bar is gone)
            Image artFrame = PrepUiTheme.CreatePanel("ArtFrame", faceBg.transform, new Color(0.05f, 0.08f, 0.13f, 0.90f), PrepUiTheme.GoldDim);
            artFrame.rectTransform.anchorMin = new Vector2(0f, 1f);
            artFrame.rectTransform.anchorMax = new Vector2(1f, 1f);
            artFrame.rectTransform.pivot = new Vector2(0.5f, 1f);
            artFrame.rectTransform.anchoredPosition = new Vector2(0f, -60f);
            artFrame.rectTransform.sizeDelta = new Vector2(-18f, 92f);
            artFrame.raycastTarget = false;

            RectTransform artRect = PrepUiTheme.CreateRect("ArtImage", artFrame.transform);
            PrepUiTheme.Stretch(artRect, 4f, 4f, 4f, 4f);
            artworkImage = artRect.gameObject.AddComponent<Image>();
            artworkImage.preserveAspect = true;
            artworkImage.raycastTarget = false;

            // Title & subtitle
            titleText = PrepUiTheme.CreateText("Title", faceBg.transform, "", 20f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            titleText.rectTransform.anchorMin = new Vector2(0f, 1f);
            titleText.rectTransform.anchorMax = new Vector2(1f, 1f);
            titleText.rectTransform.pivot = new Vector2(0.5f, 1f);
            titleText.rectTransform.anchoredPosition = new Vector2(0f, -158f);
            titleText.rectTransform.sizeDelta = new Vector2(-14f, 28f);

            subtitleText = PrepUiTheme.CreateText("Subtitle", faceBg.transform, "", 13f, PrepUiTheme.GoldBright, TextAlignmentOptions.Center);
            subtitleText.rectTransform.anchorMin = new Vector2(0f, 1f);
            subtitleText.rectTransform.anchorMax = new Vector2(1f, 1f);
            subtitleText.rectTransform.pivot = new Vector2(0.5f, 1f);
            subtitleText.rectTransform.anchoredPosition = new Vector2(0f, -186f);
            subtitleText.rectTransform.sizeDelta = new Vector2(-14f, 20f);

            // Description body (compact; full inspect via Right-Click)
            descText = PrepUiTheme.CreateText("Desc", faceBg.transform, "", 14f, PrepUiTheme.TextSecondary, TextAlignmentOptions.TopLeft, FontStyles.Normal, enableWordWrap: true);
            descText.rectTransform.anchorMin = new Vector2(0f, 0f);
            descText.rectTransform.anchorMax = new Vector2(1f, 1f);
            descText.rectTransform.offsetMin = new Vector2(12f, 26f);
            descText.rectTransform.offsetMax = new Vector2(-12f, -210f);

            // Floating corner status pill (only visible when locked, in deck, or upgrade-replacing)
            statusBadgeBg = PrepUiTheme.CreatePanel("StatusPill", faceBg.transform, new Color(0.10f, 0.24f, 0.18f, 0.96f), PrepUiTheme.GoldDim);
            statusBadgeBg.rectTransform.anchorMin = new Vector2(1f, 0f);
            statusBadgeBg.rectTransform.anchorMax = new Vector2(1f, 0f);
            statusBadgeBg.rectTransform.pivot = new Vector2(1f, 0f);
            statusBadgeBg.rectTransform.anchoredPosition = new Vector2(-6f, 6f);
            statusBadgeBg.rectTransform.sizeDelta = new Vector2(118f, 24f);
            statusBadgeBg.raycastTarget = false;
            statusBadgeText = PrepUiTheme.CreateText("StatusText", statusBadgeBg.transform, "", 12f, PrepUiTheme.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(statusBadgeText.rectTransform, 4f, 1f, 4f, 1f);
            statusBadgeBg.gameObject.SetActive(false);

            // Bottom dot pager row (◀ ● ○ ○ ▶ Lv0)
            pagerRow = PrepUiTheme.CreateRect("PagerRow", root).gameObject;
            var pagerRect = (RectTransform)pagerRow.transform;
            pagerRect.anchorMin = new Vector2(0f, 0f);
            pagerRect.anchorMax = new Vector2(1f, 0f);
            pagerRect.pivot = new Vector2(0.5f, 0f);
            pagerRect.anchoredPosition = new Vector2(0f, 2f);
            pagerRect.sizeDelta = new Vector2(0f, 32f);

            prevDotBtn = PrepUiTheme.CreateButton("PrevDot", pagerRow.transform, "◀", 13f, PrepUiTheme.InkBgRow, PrepUiTheme.GoldBright, PrepUiTheme.GoldDim);
            var prevRect = (RectTransform)prevDotBtn.transform;
            prevRect.anchorMin = new Vector2(0f, 0.5f);
            prevRect.anchorMax = new Vector2(0f, 0.5f);
            prevRect.pivot = new Vector2(0f, 0.5f);
            prevRect.anchoredPosition = new Vector2(6f, 0f);
            prevRect.sizeDelta = new Vector2(28f, 24f);
            prevDotBtn.onClick.AddListener(() => StepVariant(-1));

            nextDotBtn = PrepUiTheme.CreateButton("NextDot", pagerRow.transform, "▶", 13f, PrepUiTheme.InkBgRow, PrepUiTheme.GoldBright, PrepUiTheme.GoldDim);
            var nextRect = (RectTransform)nextDotBtn.transform;
            nextRect.anchorMin = new Vector2(1f, 0.5f);
            nextRect.anchorMax = new Vector2(1f, 0.5f);
            nextRect.pivot = new Vector2(1f, 0.5f);
            nextRect.anchoredPosition = new Vector2(-58f, 0f);
            nextRect.sizeDelta = new Vector2(28f, 24f);
            nextDotBtn.onClick.AddListener(() => StepVariant(1));

            RectTransform dotsContainer = PrepUiTheme.CreateRect("Dots", pagerRow.transform);
            dotsContainer.anchorMin = new Vector2(0f, 0f);
            dotsContainer.anchorMax = new Vector2(1f, 1f);
            dotsContainer.offsetMin = new Vector2(36f, 0f);
            dotsContainer.offsetMax = new Vector2(-90f, 0f);
            HorizontalLayoutGroup hlg = dotsContainer.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 8f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;

            for (int i = 0; i < MaxDots; i++)
            {
                int capturedIdx = i;
                RectTransform dotRect = PrepUiTheme.CreateRect($"Dot_{i}", dotsContainer);
                dotRect.sizeDelta = new Vector2(15f, 15f);
                Image dotImg = dotRect.gameObject.AddComponent<Image>();
                dotImg.sprite = PrepUiTheme.GetDotSprite();
                dotImg.color = PrepUiTheme.GoldDim;
                Button dotBtn = dotRect.gameObject.AddComponent<Button>();
                dotBtn.targetGraphic = dotImg;
                dotBtn.onClick.AddListener(() => SelectVariant(capturedIdx));
                dotButtons[i] = dotBtn;
                dotImages[i] = dotImg;
            }

            levelCaptionText = PrepUiTheme.CreateText("LevelCap", pagerRow.transform, "Lv0", 13f, PrepUiTheme.GoldBright, TextAlignmentOptions.Right, FontStyles.Bold);
            levelCaptionText.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            levelCaptionText.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            levelCaptionText.rectTransform.pivot = new Vector2(1f, 0.5f);
            levelCaptionText.rectTransform.anchoredPosition = new Vector2(-4f, 0f);
            levelCaptionText.rectTransform.sizeDelta = new Vector2(50f, 24f);
        }

        public void Bind(
            CardUpgradeFamily upgradeFamily,
            int initialVariantIndex,
            Func<int, int> copiesLookup,
            Func<int, int> otherVariantXpLookup,
            Func<string, Sprite> cardIconLookup)
        {
            EnsureBuilt();
            family = upgradeFamily;
            copiesInDeckLookup = copiesLookup;
            otherVariantInDeckXpLookup = otherVariantXpLookup;
            iconLookup = cardIconLookup;

            if (family == null || family.Variants.Count == 0)
            {
                gameObject.SetActive(false);
                return;
            }

            gameObject.SetActive(true);
            selectedVariantIndex = Mathf.Clamp(initialVariantIndex, 0, family.Variants.Count - 1);
            RefreshVisual();
        }

        public void SelectVariant(int index)
        {
            if (family == null || family.Variants.Count == 0)
            {
                return;
            }

            int clamped = Mathf.Clamp(index, 0, family.Variants.Count - 1);
            if (clamped == selectedVariantIndex)
            {
                return;
            }

            selectedVariantIndex = clamped;
            RefreshVisual();
            VariantChanged?.Invoke(this, selectedVariantIndex);
        }

        public void StepVariant(int delta)
        {
            if (family == null || family.Variants.Count <= 1)
            {
                return;
            }

            int next = (selectedVariantIndex + delta) % family.Variants.Count;
            if (next < 0)
            {
                next += family.Variants.Count;
            }

            SelectVariant(next);
        }

        public void TriggerCardClick()
        {
            CardUpgradeVariantState variant = CurrentVariant;
            if (variant != null)
            {
                CardClicked?.Invoke(this, variant.Card);
            }
        }

        public void TriggerRightClickInspect()
        {
            if (family != null && family.Variants.Count > 0)
            {
                CardInspectRequested?.Invoke(family, selectedVariantIndex);
            }
        }

        public void RefreshVisual()
        {
            CardUpgradeVariantState variant = CurrentVariant;
            if (variant == null)
            {
                return;
            }

            CardConfig card = variant.Card;
            bool locked = !variant.IsAllowedByCommander || !variant.IsRuntimeSupported;
            int copies = copiesInDeckLookup != null ? copiesInDeckLookup(card.Id) : 0;
            int otherXp = otherVariantInDeckXpLookup != null ? otherVariantInDeckXpLookup(card.Id) : -1;
            int maxCopies = LubanDeckbuilderService.GetCardMaxCopies(card);
            bool isMaxed = !locked && copies >= maxCopies && maxCopies > 0;
            bool dimmed = locked || isMaxed;

            Color accent = PrepUiTheme.GetCardColorAccent(card.Color);
            headerAccent.color = dimmed ? PrepUiTheme.TextMuted : accent;
            faceBg.color = locked
                ? PrepUiTheme.InkBgCardLocked
                : (isMaxed ? new Color(0.07f, 0.10f, 0.14f, 0.86f) : PrepUiTheme.InkBgCardFace);
            faceOutline.effectColor = locked
                ? PrepUiTheme.TextMuted
                : (otherXp >= 0 ? PrepUiTheme.GoldBright : (isMaxed ? PrepUiTheme.GoldDim : (card.XpLevel > 0 ? PrepUiTheme.GoldBright : accent)));

            costText.text = card.EnergyCost.ToString();
            costBg.color = dimmed ? new Color(0.14f, 0.14f, 0.16f, 0.95f) : new Color(0.08f, 0.20f, 0.34f, 0.98f);

            int xp = Mathf.Max(0, card.XpLevel);
            xpFallbackText.gameObject.SetActive(xp == 0);
            for (int i = 0; i < xpDiamonds.Length; i++)
            {
                bool show = xp > 0 && i < xp;
                xpDiamonds[i].gameObject.SetActive(show);
                xpDiamonds[i].color = dimmed ? PrepUiTheme.TextMuted : PrepUiTheme.GoldBright;
            }

            Sprite icon = iconLookup != null ? iconLookup(card.Code) : null;
            artworkImage.enabled = icon != null;
            artworkImage.sprite = icon;
            artworkImage.color = dimmed ? new Color(0.55f, 0.55f, 0.55f, 0.65f) : Color.white;

            titleText.text = card.Name;
            titleText.color = dimmed ? PrepUiTheme.TextMuted : PrepUiTheme.TextPrimary;

            string sub;
            if (card.Role == CardRoleCfg.CharacterSignature && !string.IsNullOrEmpty(family.OwnerCharacterName))
            {
                sub = $"★ {family.OwnerCharacterName}专属";
            }
            else if (card.Role == CardRoleCfg.Basic)
            {
                sub = $"基础 · {PrepUiTheme.GetCastModeShortName(card.CastMode)}";
            }
            else
            {
                string wpn = PrepUiTheme.GetWeaponReqShortName(card.WeaponReq);
                string mode = PrepUiTheme.GetCastModeShortName(card.CastMode);
                sub = string.IsNullOrEmpty(wpn)
                    ? $"{PrepUiTheme.GetCardColorShortName(card.Color)} · {mode}"
                    : $"{mode} · {wpn}";
            }

            subtitleText.text = sub;
            subtitleText.color = dimmed ? PrepUiTheme.TextMuted : accent;

            descText.text = card.Desc;
            descText.color = dimmed ? PrepUiTheme.TextMuted : PrepUiTheme.TextSecondary;

            // Floating corner status pill (clean Hearthstone look)
            if (locked)
            {
                statusBadgeBg.gameObject.SetActive(true);
                statusBadgeBg.color = new Color(0.28f, 0.11f, 0.12f, 0.96f);
                statusBadgeBg.rectTransform.sizeDelta = new Vector2(148f, 24f);
                statusBadgeText.text = $"锁 · {variant.LockReason}";
                statusBadgeText.color = PrepUiTheme.ErrorRed;
            }
            else if (otherXp >= 0)
            {
                statusBadgeBg.gameObject.SetActive(true);
                statusBadgeBg.color = new Color(0.28f, 0.25f, 0.10f, 0.96f);
                statusBadgeBg.rectTransform.sizeDelta = new Vector2(126f, 24f);
                string verb = card.XpLevel > otherXp ? "升级" : "降级";
                statusBadgeText.text = $"{verb} Lv{otherXp}→Lv{card.XpLevel}";
                statusBadgeText.color = PrepUiTheme.GoldBright;
            }
            else if (isMaxed)
            {
                statusBadgeBg.gameObject.SetActive(true);
                statusBadgeBg.color = new Color(0.18f, 0.18f, 0.14f, 0.95f);
                statusBadgeBg.rectTransform.sizeDelta = new Vector2(88f, 24f);
                statusBadgeText.text = $"已满 ×{copies}";
                statusBadgeText.color = PrepUiTheme.GoldBright;
            }
            else if (copies > 0)
            {
                statusBadgeBg.gameObject.SetActive(true);
                statusBadgeBg.color = new Color(0.10f, 0.26f, 0.18f, 0.95f);
                statusBadgeBg.rectTransform.sizeDelta = new Vector2(76f, 24f);
                statusBadgeText.text = $"×{copies}/{maxCopies}";
                statusBadgeText.color = PrepUiTheme.SuccessGreen;
            }
            else
            {
                statusBadgeBg.gameObject.SetActive(false);
            }

            // Update dot pager row
            bool hasMultiple = family.Variants.Count > 1;
            prevDotBtn.gameObject.SetActive(hasMultiple);
            nextDotBtn.gameObject.SetActive(hasMultiple);
            levelCaptionText.text = $"Lv{card.XpLevel}";
            levelCaptionText.color = locked ? PrepUiTheme.TextMuted : PrepUiTheme.GoldBright;

            for (int i = 0; i < MaxDots; i++)
            {
                bool active = i < family.Variants.Count;
                dotButtons[i].gameObject.SetActive(active);
                if (!active)
                {
                    continue;
                }

                CardUpgradeVariantState dotVar = family.Variants[i];
                bool dotLocked = !dotVar.IsAllowedByCommander || !dotVar.IsRuntimeSupported;
                bool isSelected = i == selectedVariantIndex;
                dotImages[i].color = isSelected
                    ? (dotLocked ? PrepUiTheme.ErrorRed : PrepUiTheme.GoldBright)
                    : (dotLocked ? new Color(0.32f, 0.22f, 0.22f, 0.72f) : PrepUiTheme.GoldDim);
                dotButtons[i].transform.localScale = isSelected ? Vector3.one * 1.25f : Vector3.one * 0.85f;
            }
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Right)
            {
                TriggerRightClickInspect();
                return;
            }

            if (eventData.button != PointerEventData.InputButton.Left)
            {
                return;
            }

            if (isDraggingCard || eventData.dragging)
            {
                return;
            }

            TriggerCardClick();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            CardUpgradeVariantState variant = CurrentVariant;
            if (variant != null)
            {
                VariantHovered?.Invoke(variant.Card, transform as RectTransform);
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            HoverExited?.Invoke();
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left)
            {
                return;
            }

            CardUpgradeVariantState variant = CurrentVariant;
            if (variant == null)
            {
                return;
            }

            isDraggingCard = true;
            CardDragStarted?.Invoke(this, variant.Card, eventData.position);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!isDraggingCard)
            {
                return;
            }

            CardDragging?.Invoke(eventData.position);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!isDraggingCard)
            {
                return;
            }

            isDraggingCard = false;
            CardUpgradeVariantState variant = CurrentVariant;
            if (variant != null)
            {
                CardDragEnded?.Invoke(this, variant.Card, eventData.position);
            }
        }

        public void OnScroll(PointerEventData eventData)
        {
            float dy = eventData.scrollDelta.y;
            if (Mathf.Abs(dy) < 0.1f)
            {
                return;
            }

            if (Time.unscaledTime - lastWheelTime < PageWheelCooldownSec)
            {
                return;
            }

            lastWheelTime = Time.unscaledTime;
            int step = dy > 0f ? -1 : 1;

            if (family != null && family.Variants.Count > 1)
            {
                StepVariant(step);
            }
            else
            {
                PageSwipeRequested?.Invoke(step);
            }
        }

        private sealed class CardFaceEventRelay : MonoBehaviour,
            IPointerEnterHandler,
            IPointerExitHandler,
            IPointerClickHandler,
            IBeginDragHandler,
            IDragHandler,
            IEndDragHandler,
            IScrollHandler
        {
            private PrepCardTileView owner;

            public void Bind(PrepCardTileView tile) => owner = tile;
            public void OnPointerEnter(PointerEventData eventData) => owner?.OnPointerEnter(eventData);
            public void OnPointerExit(PointerEventData eventData) => owner?.OnPointerExit(eventData);
            public void OnPointerClick(PointerEventData eventData) => owner?.OnPointerClick(eventData);
            public void OnBeginDrag(PointerEventData eventData) => owner?.OnBeginDrag(eventData);
            public void OnDrag(PointerEventData eventData) => owner?.OnDrag(eventData);
            public void OnEndDrag(PointerEventData eventData) => owner?.OnEndDrag(eventData);
            public void OnScroll(PointerEventData eventData) => owner?.OnScroll(eventData);
        }
    }
}
