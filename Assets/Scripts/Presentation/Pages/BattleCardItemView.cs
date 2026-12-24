using System;
using DG.Tweening;
using FE.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// Prefab-authored UI view for one battle card in the bottom hand or staging slot.
    /// </summary>
    public class BattleCardItemView :
        MonoBehaviour,
        IPointerEnterHandler,
        IPointerExitHandler,
        IBeginDragHandler,
        IDragHandler,
        IEndDragHandler,
        IPointerClickHandler
    {
        [SerializeField] private RectTransform rootRect;
        [SerializeField] private Image frameImage;
        [SerializeField] private Image accentBarImage;
        [SerializeField] private Image costBadgeImage;
        [SerializeField] private Image iconImage;
        [SerializeField] private TMP_Text costText;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text typeTagText;
        [SerializeField] private TMP_Text descriptionText;
        [SerializeField] private CanvasGroup canvasGroup;

        [Header("Style")]
        [SerializeField] private Sprite tacticFrameSprite;
        [SerializeField] private Sprite unitSkillFrameSprite;
        [SerializeField] private Color tacticAccentColor =
            new Color(0.24f, 0.78f, 0.98f, 1f);
        [SerializeField] private Color unitSkillAccentColor =
            new Color(0.98f, 0.74f, 0.22f, 1f);
        [SerializeField] private Color normalFrameColor =
            Color.white;
        [SerializeField] private Color selectedFrameColor =
            new Color(1f, 0.94f, 0.78f, 1f);
        [SerializeField] private float hoverLiftY = 44f;
        [SerializeField] private float hoverTargetY = 186f;
        [SerializeField] private float selectedTargetY = 178f;
        [SerializeField] private float hoverScale = 1.18f;
        [SerializeField] private float poseTweenDuration = 0.16f;

        private CardInstance boundCard;
        private bool isPlayable;
        private bool isMulliganActive;
        private bool isHovered;
        private bool isSelected;
        private bool isDragging;
        private bool isHiddenForFlight;
        private bool isFlightProxy;
        private GameObject mulliganBadgeRoot;
        private Vector2 basePosition;
        private float baseRotationZ;
        private int baseSiblingIndex;
        private Tween poseTween;
        private Tween scaleTween;
        private Tween rotTween;

        public CardInstance BoundCard => boundCard;
        public bool IsPlayable => isPlayable;
        public Vector2 BaseAnchoredPosition => basePosition;
        public float BaseRotationZ => baseRotationZ;

        public event Action<BattleCardItemView> HoverEntered;
        public event Action<BattleCardItemView> HoverExited;
        public event Action<BattleCardItemView, PointerEventData> DragStarted;
        public event Action<BattleCardItemView, PointerEventData> Dragged;
        public event Action<BattleCardItemView, PointerEventData> DragEnded;
        public event Action<BattleCardItemView> Clicked;

        private void Awake()
        {
            rootRect ??= transform as RectTransform;
            canvasGroup ??= GetComponent<CanvasGroup>();
        }

        public void Bind(
            CardInstance card,
            Sprite icon,
            bool playable,
            int? effectiveCost = null)
        {
            boundCard = card;
            isPlayable = playable;

            if (card == null)
            {
                return;
            }

            CardProfile profile = card.Profile;
            bool isUnitSkill = profile.CastMode == CardCastMode.UnitSkill;
            Color accent = ResolveCardAccent(profile, tacticAccentColor, unitSkillAccentColor);
            int displayCost = effectiveCost ?? profile.EnergyCost;

            if (costText != null)
            {
                costText.text = displayCost.ToString();
                costText.color = displayCost < profile.EnergyCost
                    ? new Color(0.42f, 1f, 0.56f, 1f)
                    : Color.white;
            }

            if (titleText != null)
            {
                titleText.text = profile.DisplayName;
            }

            if (typeTagText != null)
            {
                typeTagText.text = ResolveTypeTag(profile);
                typeTagText.color = accent;
            }

            if (descriptionText != null)
            {
                descriptionText.text = profile.Description;
            }

            if (frameImage != null)
            {
                Sprite targetFrame = isUnitSkill ? unitSkillFrameSprite : tacticFrameSprite;
                if (targetFrame != null)
                {
                    frameImage.sprite = targetFrame;
                }
            }

            if (accentBarImage != null)
            {
                accentBarImage.color = accent;
            }

            if (costBadgeImage != null)
            {
                costBadgeImage.color = Color.Lerp(Color.white, accent, 0.35f);
            }

            if (iconImage != null)
            {
                iconImage.sprite = icon;
                iconImage.enabled = icon != null;
            }

            ApplyCanvasVisibility();
            RefreshFrameColor();
            SetMulliganMarkedVisual(false, mulliganActive: false);
        }

        public void SetMulliganMarkedVisual(bool marked, bool mulliganActive = true)
        {
            isMulliganActive = mulliganActive;
            if (marked)
            {
                EnsureMulliganBadge();
            }

            if (mulliganBadgeRoot != null)
            {
                mulliganBadgeRoot.SetActive(marked);
            }

            ApplyCanvasVisibility();
            SetSelectedVisual(marked);
        }

        private void EnsureMulliganBadge()
        {
            if (mulliganBadgeRoot != null)
            {
                return;
            }

            rootRect ??= transform as RectTransform;
            var badgeGo = new GameObject("MulliganBadge", typeof(RectTransform), typeof(Image));
            badgeGo.transform.SetParent(rootRect, false);
            var rect = (RectTransform)badgeGo.transform;
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, 6f);
            rect.sizeDelta = new Vector2(86f, 22f);

            var bg = badgeGo.GetComponent<Image>();
            bg.sprite = BattleHudIconCatalog.GetSolidWhiteSprite();
            bg.color = new Color(0.96f, 0.78f, 0.30f, 0.98f);
            bg.raycastTarget = false;

            var outline = badgeGo.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 0.95f, 0.76f, 0.95f);
            outline.effectDistance = new Vector2(1f, -1f);

            TMP_Text lbl = PrepUiTheme.CreateText(
                "Label",
                badgeGo.transform,
                "洗回重抽",
                12f,
                new Color(0.11f, 0.08f, 0.02f, 1f),
                TextAlignmentOptions.Center,
                FontStyles.Bold);
            PrepUiTheme.Stretch(lbl.rectTransform, 2f, 1f, 2f, 1f);
            lbl.raycastTarget = false;

            mulliganBadgeRoot = badgeGo;
            mulliganBadgeRoot.SetActive(false);
        }

        public void SetFlightHidden(bool hidden)
        {
            isHiddenForFlight = hidden;
            ApplyCanvasVisibility();
        }

        public void ConfigureAsFlightProxy()
        {
            isFlightProxy = true;
            isHiddenForFlight = false;
            rootRect ??= transform as RectTransform;
            canvasGroup ??= GetComponent<CanvasGroup>();
            if (canvasGroup == null)
            {
                canvasGroup = gameObject.AddComponent<CanvasGroup>();
            }

            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
            canvasGroup.alpha = 1f;

            Graphic[] graphics = GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
            {
                graphics[i].raycastTarget = false;
            }
        }

        public void ResetProxyVisual()
        {
            KillPoseTweens();
            isHovered = false;
            isSelected = false;
            isDragging = false;
            isMulliganActive = false;
            isHiddenForFlight = false;
            if (mulliganBadgeRoot != null)
            {
                mulliganBadgeRoot.SetActive(false);
            }
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 1f;
                canvasGroup.blocksRaycasts = false;
            }
        }

        public CanvasGroup ProxyCanvasGroup => canvasGroup;

        private void ApplyCanvasVisibility()
        {
            if (canvasGroup == null)
            {
                return;
            }

            if (isHiddenForFlight)
            {
                canvasGroup.alpha = 0f;
                canvasGroup.blocksRaycasts = false;
                return;
            }

            canvasGroup.alpha = (isPlayable || isMulliganActive) ? 1f : 0.48f;
            canvasGroup.blocksRaycasts = !isFlightProxy;
        }

        private static string ResolveTypeTag(CardProfile profile)
        {
            if (profile.Role == CardRole.Weakness)
            {
                return "弱点";
            }

            string baseTag = profile.CastMode == CardCastMode.UnitSkill ? "单位技" : "战术";
            return profile.Role == CardRole.Signature ? $"专属·{baseTag}" : baseTag;
        }

        private static Color ResolveCardAccent(
            CardProfile profile,
            Color defaultTactic,
            Color defaultUnitSkill)
        {
            if (profile == null)
            {
                return defaultTactic;
            }

            if (profile.Role == CardRole.Weakness)
            {
                return new Color(0.85f, 0.29f, 0.42f, 1f);
            }

            return profile.Color switch
            {
                CardColor.Red => new Color(0.90f, 0.33f, 0.28f, 1f),
                CardColor.Blue => new Color(0.30f, 0.62f, 0.92f, 1f),
                CardColor.Green => new Color(0.28f, 0.80f, 0.48f, 1f),
                CardColor.Purple => new Color(0.69f, 0.42f, 0.96f, 1f),
                CardColor.Yellow => new Color(0.95f, 0.75f, 0.26f, 1f),
                _ => profile.CastMode == CardCastMode.UnitSkill ? defaultUnitSkill : defaultTactic
            };
        }

        public void SetFanPose(
            Vector2 anchoredPosition,
            float rotationZ,
            int siblingIndex,
            bool instant)
        {
            rootRect ??= transform as RectTransform;
            basePosition = anchoredPosition;
            baseRotationZ = rotationZ;
            baseSiblingIndex = siblingIndex;

            if (!isHovered && !isSelected && !isDragging)
            {
                transform.SetSiblingIndex(siblingIndex);
                ApplyPose(
                    basePosition,
                    baseRotationZ,
                    Vector3.one,
                    instant);
            }
        }

        public void SetSelectedVisual(bool selected)
        {
            isSelected = selected;
            RefreshFrameColor();

            if (selected)
            {
                transform.SetAsLastSibling();
                ApplyPose(
                    new Vector2(
                        basePosition.x,
                        Mathf.Max(basePosition.y + hoverLiftY * 0.85f, selectedTargetY)),
                    0f,
                    Vector3.one * 1.12f,
                    instant: false);
            }
            else if (!isHovered && !isDragging)
            {
                transform.SetSiblingIndex(baseSiblingIndex);
                ApplyPose(
                    basePosition,
                    baseRotationZ,
                    Vector3.one,
                    instant: false);
            }
        }

        public void SetDraggingVisual(bool dragging)
        {
            isDragging = dragging;
            if (dragging)
            {
                transform.SetAsLastSibling();
                ApplyPose(
                    new Vector2(
                        basePosition.x,
                        Mathf.Max(basePosition.y + hoverLiftY, hoverTargetY)),
                    0f,
                    Vector3.one * hoverScale,
                    instant: false);
            }
            else if (!isSelected && !isHovered)
            {
                transform.SetSiblingIndex(baseSiblingIndex);
                ApplyPose(
                    basePosition,
                    baseRotationZ,
                    Vector3.one,
                    instant: false);
            }
        }

        public Vector2 GetScreenCenter()
        {
            rootRect ??= transform as RectTransform;
            return RectTransformUtility.WorldToScreenPoint(null, rootRect.position);
        }

        public Color GetAccentColor()
        {
            return ResolveCardAccent(
                boundCard?.Profile,
                tacticAccentColor,
                unitSkillAccentColor);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            isHovered = true;
            if (!isDragging)
            {
                transform.SetAsLastSibling();
                ApplyPose(
                    new Vector2(
                        basePosition.x,
                        Mathf.Max(basePosition.y + hoverLiftY, hoverTargetY)),
                    0f,
                    Vector3.one * hoverScale,
                    instant: false);
            }

            HoverEntered?.Invoke(this);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            isHovered = false;
            if (!isDragging && !isSelected)
            {
                transform.SetSiblingIndex(baseSiblingIndex);
                ApplyPose(
                    basePosition,
                    baseRotationZ,
                    Vector3.one,
                    instant: false);
            }

            HoverExited?.Invoke(this);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!isPlayable || eventData.button != PointerEventData.InputButton.Left)
            {
                return;
            }

            DragStarted?.Invoke(this, eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!isPlayable || eventData.button != PointerEventData.InputButton.Left)
            {
                return;
            }

            Dragged?.Invoke(this, eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left)
            {
                return;
            }

            DragEnded?.Invoke(this, eventData);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left ||
                eventData.dragging)
            {
                return;
            }

            Clicked?.Invoke(this);
        }

        private void RefreshFrameColor()
        {
            if (frameImage != null)
            {
                Color accent = ResolveCardAccent(
                    boundCard?.Profile,
                    tacticAccentColor,
                    unitSkillAccentColor);
                Color tintedNormal = Color.Lerp(normalFrameColor, accent, 0.24f);
                frameImage.color = isSelected ? selectedFrameColor : tintedNormal;
            }
        }

        private void ApplyPose(
            Vector2 targetPos,
            float targetRotZ,
            Vector3 targetScale,
            bool instant)
        {
            rootRect ??= transform as RectTransform;
            KillPoseTweens();

            if (instant)
            {
                rootRect.anchoredPosition = targetPos;
                rootRect.localRotation = Quaternion.Euler(0f, 0f, targetRotZ);
                rootRect.localScale = targetScale;
                return;
            }

            poseTween = rootRect
                .DOAnchorPos(targetPos, poseTweenDuration)
                .SetEase(Ease.OutCubic)
                .SetUpdate(true);
            rotTween = rootRect
                .DOLocalRotate(new Vector3(0f, 0f, targetRotZ), poseTweenDuration)
                .SetEase(Ease.OutCubic)
                .SetUpdate(true);
            scaleTween = rootRect
                .DOScale(targetScale, poseTweenDuration)
                .SetEase(Ease.OutCubic)
                .SetUpdate(true);
        }

        private void KillPoseTweens()
        {
            poseTween?.Kill();
            poseTween = null;
            rotTween?.Kill();
            rotTween = null;
            scaleTween?.Kill();
            scaleTween = null;
        }

        private void OnDestroy()
        {
            KillPoseTweens();
        }
    }
}
