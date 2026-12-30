using System;
using System.Collections.Generic;
using DG.Tweening;
using FE.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace FE.Presentation
{
    /// <summary>
    /// Prefab-authored Slay the Spire-style bottom battle card HUD:
    /// energy orb, draw/discard counters, fanned hand, staging slot, prompt banner, and aim curve.
    /// </summary>
    public class BattleCardHudView : MonoBehaviour
    {
        [Header("Prefabs & Containers")]
        [SerializeField] private BattleCardItemView cardItemPrefab;
        [SerializeField] private RectTransform handContainer;
        [SerializeField] private RectTransform stagedCardContainer;
        [SerializeField] private GameObject stagedSlotRoot;

        [Header("HUD Texts & Widgets")]
        [SerializeField] private RectTransform energyOrbRoot;
        [SerializeField] private TMP_Text energyText;
        [SerializeField] private TMP_Text drawPileCountText;
        [SerializeField] private TMP_Text discardPileCountText;
        [SerializeField] private GameObject promptBannerRoot;
        [SerializeField] private TMP_Text promptText;
        [SerializeField] private BattleCardAimArrowView aimArrowView;

        [Header("Fan Layout")]
        [SerializeField, Min(60f)] private float cardSpacing = 158f;
        [SerializeField, Min(120f)] private float maxHandSpread = 920f;
        [SerializeField, Range(0f, 18f)] private float maxFanAngle = 7f;
        [SerializeField, Min(0f)] private float fanArchHeight = 20f;
        [SerializeField] private float restBaseY = 78f;
        [SerializeField, Min(0f)] private float neighborPushOffset = 48f;

        private readonly List<BattleCardItemView> handViews = new();
        private BattleCardItemView stagedCardView;
        private BattleCardItemView hoveredCardView;
        private int visibleCardCount;
        private int lastDisplayedEnergy = -1;
        private Tween energyPunchTween;
        private Tween drawPilePunchTween;
        private Tween revelationTween;
        private GameObject mulliganBarRoot;
        private TMP_Text mulliganDescText;
        private GameObject mulliganWeakPillRoot;
        private TMP_Text mulliganWeakPillText;
        private UnityEngine.UI.Button mulliganConfirmButton;
        private UnityEngine.UI.Image mulliganConfirmBg;
        private UnityEngine.UI.Outline mulliganConfirmOutline;
        private TMP_Text mulliganConfirmText;
        private Action onMulliganConfirmClicked;
        private int mulliganFocus = -1;
        private int mulliganBlockedFrame = -1;
        private bool mulliganReady;
        private ICollection<CardInstanceId> mulliganMarks;

        private CanvasGroup revelationBannerGroup;
        private TMP_Text revelationTitleText;
        private TMP_Text revelationBodyText;
        private BattleCardAnimator cardAnimator;
        private bool isDeckHudVisible = true;
        internal bool IsHandVisible => isDeckHudVisible && handContainer != null && handContainer.gameObject.activeInHierarchy;
        private bool hasVisibleStagedCard;

        public event Action<BattleCardItemView> CardHoverEntered;
        public event Action<BattleCardItemView> CardHoverExited;
        public event Action<BattleCardItemView, PointerEventData> CardDragStarted;
        public event Action<BattleCardItemView, PointerEventData> CardDragged;
        public event Action<BattleCardItemView, PointerEventData> CardDragEnded;
        public event Action<BattleCardItemView> CardClicked;
        public event Action<CardInstanceId> StagedCardClicked;

        public void Refresh(
            BattleContext context,
            bool canInteract,
            Func<CardInstance, bool> isCardPlayable,
            Func<string, Sprite> iconLookup,
            CardInstanceId? selectedCardId = null,
            CardInstanceId? stagedCardId = null,
            ICollection<CardInstanceId> mulliganSelectedIds = null)
        {
            if (context == null)
            {
                return;
            }

            mulliganMarks = mulliganSelectedIds;
            UpdateEnergyAndPiles(context);
            RebuildHandCards(
                context,
                canInteract,
                isCardPlayable,
                iconLookup,
                selectedCardId,
                stagedCardId,
                mulliganSelectedIds);
            UpdateStagedSlot(
                context,
                iconLookup,
                stagedCardId);
            ApplyDeckHudVisibility();
            EnsureAnimator();
        }

        public BattleCardAnimator EnsureAnimator()
        {
            if (cardAnimator == null)
            {
                cardAnimator = GetComponent<BattleCardAnimator>();
                if (cardAnimator == null)
                {
                    cardAnimator = gameObject.AddComponent<BattleCardAnimator>();
                }
            }

            cardAnimator.Configure(
                transform as RectTransform,
                cardItemPrefab,
                drawPileCountText != null ? drawPileCountText.transform.parent : null,
                discardPileCountText != null ? discardPileCountText.transform.parent : null,
                stagedCardContainer != null ? stagedCardContainer : (stagedSlotRoot != null ? stagedSlotRoot.transform : null),
                handContainer);
            return cardAnimator;
        }

        public void PlayFlowEvents(
            IReadOnlyList<CardFlowEvent> events,
            BattleContext context,
            Func<string, Sprite> iconLookup,
            Action<CardInstance> onRevelationImpact = null,
            float initialDelay = 0f)
        {
            if (events == null || events.Count == 0)
            {
                return;
            }

            EnsureAnimator().PlayFlowBatch(
                events,
                context,
                iconLookup,
                id => TryGetCardView(id, out BattleCardItemView view) ? view : null,
                onRevelationImpact,
                initialDelay);
        }

        public void PlayCardCastAnimation(
            CardInstance card,
            Sprite icon,
            int effectiveCost,
            Vector2 startScreenPos,
            bool exhaust)
        {
            EnsureAnimator().PlayCardCast(card, icon, effectiveCost, startScreenPos, exhaust);
        }

        public void PlayStageCardAnimation(
            CardInstance card,
            Sprite icon,
            int effectiveCost,
            Vector2 startScreenPos)
        {
            EnsureAnimator().PlayStageToSlot(card, icon, effectiveCost, startScreenPos, stagedCardView);
        }

        public Vector2 GetStagedSlotScreenCenter()
        {
            return EnsureAnimator().GetStagedSlotScreenCenter();
        }

        public void CancelAllCardAnimations()
        {
            cardAnimator?.CancelAll();
        }

        public void SetDeckHudVisible(bool visible)
        {
            if (isDeckHudVisible == visible)
            {
                return;
            }

            isDeckHudVisible = visible;
            ApplyDeckHudVisibility();
            if (!visible)
            {
                HideAimArrow();
            }
        }

        private void ApplyDeckHudVisibility()
        {
            if (handContainer != null)
            {
                handContainer.gameObject.SetActive(isDeckHudVisible);
            }

            if (energyOrbRoot != null)
            {
                energyOrbRoot.gameObject.SetActive(isDeckHudVisible);
            }

            if (drawPileCountText != null && drawPileCountText.transform.parent != null)
            {
                drawPileCountText.transform.parent.gameObject.SetActive(isDeckHudVisible);
            }

            if (discardPileCountText != null && discardPileCountText.transform.parent != null)
            {
                discardPileCountText.transform.parent.gameObject.SetActive(isDeckHudVisible);
            }

            if (stagedSlotRoot != null)
            {
                stagedSlotRoot.SetActive(isDeckHudVisible && hasVisibleStagedCard);
            }

            cardAnimator?.EnsureFlightLayer();
        }

        public void PlayEnergyPunch()
        {
            if (energyOrbRoot == null)
            {
                return;
            }

            energyPunchTween?.Kill();
            energyOrbRoot.localScale = Vector3.one;
            energyPunchTween = energyOrbRoot
                .DOPunchScale(new Vector3(0.18f, 0.18f, 0f), 0.24f, 6, 0.6f)
                .SetUpdate(true);
        }

        public void PlayDrawPilePulse()
        {
            Transform drawRoot = drawPileCountText != null ? drawPileCountText.transform.parent : null;
            if (drawRoot == null)
            {
                return;
            }

            drawPilePunchTween?.Kill();
            drawRoot.localScale = Vector3.one;
            drawPilePunchTween = drawRoot
                .DOPunchScale(new Vector3(0.18f, 0.18f, 0f), 0.28f, 6, 0.6f)
                .SetUpdate(true);
        }

        internal void FocusMulligan()
        {
            if (onMulliganConfirmClicked == null || mulliganConfirmButton == null) return;
            mulliganBlockedFrame = Time.frameCount;
            mulliganReady = true;
            mulliganFocus = -1;
            mulliganConfirmButton.Select();
        }

        internal void NavigateMulligan(GridDirection direction)
        {
            if (!mulliganReady || Time.frameCount == mulliganBlockedFrame || visibleCardCount == 0) return;
            if (mulliganFocus >= 0)
            {
                var previous = handViews[mulliganFocus];
                previous.SetSelectedVisual(mulliganMarks?.Contains(previous.BoundCard.InstanceId) == true);
            }
            // Confirmation occupies the slot before card zero in the left/right cycle.
            if (direction == GridDirection.Left)
                mulliganFocus = mulliganFocus < 0 ? visibleCardCount - 1 : mulliganFocus - 1;
            else if (direction == GridDirection.Right)
                mulliganFocus = mulliganFocus == visibleCardCount - 1 ? -1 : mulliganFocus + 1;
            else mulliganFocus = -1;
            if (mulliganFocus < 0) mulliganConfirmButton.Select();
            else
            {
                handViews[mulliganFocus].SetSelectedVisual(true);
                EventSystem.current?.SetSelectedGameObject(handViews[mulliganFocus].gameObject);
            }
        }

        internal void SubmitMulligan()
        {
            // Both StandaloneInputModule and the battle router may submit in the same frame.
            if (!mulliganReady || Time.frameCount == mulliganBlockedFrame) return;
            mulliganBlockedFrame = Time.frameCount;
            if (mulliganFocus >= 0)
            {
                CardClicked?.Invoke(handViews[mulliganFocus]);
                handViews[mulliganFocus].SetSelectedVisual(true);
                return;
            }
            onMulliganConfirmClicked?.Invoke();
        }
        public void SetMulliganBarState(
            bool visible,
            int selectedCount,
            int handCount,
            int deferredWeaknessCount,
            Action onConfirm)
        {
            onMulliganConfirmClicked = visible ? onConfirm : null;
            if (!visible)
            {
                mulliganReady = false;
                mulliganMarks = null;
                mulliganFocus = -1;
                if (mulliganBarRoot != null)
                {
                    mulliganBarRoot.SetActive(false);
                }

                return;
            }

            EnsureMulliganBar();
            mulliganBarRoot.SetActive(true);
            mulliganBarRoot.transform.SetAsLastSibling();

            if (mulliganDescText != null)
            {
                mulliganDescText.text = $"<color=#F6C963><b>开局调度</b></color> · ◀ ▶ 选牌  A / Enter 标记  ▼ 确认（ {selectedCount} / {handCount}）";
            }

            if (mulliganWeakPillRoot != null)
            {
                bool showWeak = deferredWeaknessCount > 0;
                mulliganWeakPillRoot.SetActive(showWeak);
                if (showWeak && mulliganWeakPillText != null)
                {
                    mulliganWeakPillText.text = $"弱点卡 ×{deferredWeaknessCount} 延后洗入";
                }
            }

            if (mulliganConfirmText != null && mulliganConfirmBg != null && mulliganConfirmOutline != null)
            {
                if (selectedCount > 0)
                {
                    mulliganConfirmText.text = $"确认重抽 {selectedCount} 张";
                    mulliganConfirmText.color = new Color(0.10f, 0.07f, 0.02f, 1f);
                    mulliganConfirmBg.color = new Color(0.96f, 0.78f, 0.32f, 0.98f);
                    mulliganConfirmOutline.effectColor = new Color(1f, 0.94f, 0.72f, 1f);
                }
                else
                {
                    mulliganConfirmText.text = "保留手牌";
                    mulliganConfirmText.color = new Color(0.92f, 0.95f, 0.98f, 1f);
                    mulliganConfirmBg.color = new Color(0.12f, 0.16f, 0.22f, 0.94f);
                    mulliganConfirmOutline.effectColor = new Color(0.72f, 0.78f, 0.86f, 0.65f);
                }
            }
        }

        private void EnsureMulliganBar()
        {
            if (mulliganBarRoot != null)
            {
                return;
            }

            UnityEngine.UI.Image bar = PrepUiTheme.CreatePanel(
                "InlineMulliganBar",
                transform,
                PrepUiTheme.InkBgPanel,
                PrepUiTheme.GoldBright);
            RectTransform rt = bar.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 384f);
            rt.sizeDelta = new Vector2(780f, 46f);
            bar.raycastTarget = true;

            mulliganDescText = PrepUiTheme.CreateText(
                "Desc",
                bar.transform,
                string.Empty,
                14f,
                new Color(0.88f, 0.92f, 0.96f, 1f),
                TextAlignmentOptions.MidlineLeft);
            mulliganDescText.richText = true;
            mulliganDescText.enableAutoSizing = true;
            mulliganDescText.fontSizeMin = 11;
            mulliganDescText.fontSizeMax = 14;
            mulliganDescText.rectTransform.anchorMin = new Vector2(0f, 0f);
            mulliganDescText.rectTransform.anchorMax = new Vector2(0.58f, 1f);
            mulliganDescText.rectTransform.offsetMin = new Vector2(18f, 0f);
            mulliganDescText.rectTransform.offsetMax = Vector2.zero;

            UnityEngine.UI.Image weakPill = PrepUiTheme.CreatePanel(
                "WeakPill",
                bar.transform,
                new Color(0.45f, 0.22f, 0.62f, 0.34f),
                new Color(0.78f, 0.52f, 0.94f, 0.75f));
            weakPill.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            weakPill.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            weakPill.rectTransform.pivot = new Vector2(1f, 0.5f);
            weakPill.rectTransform.anchoredPosition = new Vector2(-170f, 0f);
            weakPill.rectTransform.sizeDelta = new Vector2(148f, 26f);
            weakPill.raycastTarget = false;
            mulliganWeakPillText = PrepUiTheme.CreateText(
                "WeakTxt",
                weakPill.transform,
                string.Empty,
                12f,
                new Color(0.95f, 0.80f, 1f, 1f),
                TextAlignmentOptions.Center,
                FontStyles.Bold);
            PrepUiTheme.Stretch(mulliganWeakPillText.rectTransform, 4f, 1f, 4f, 1f);
            mulliganWeakPillText.raycastTarget = false;
            mulliganWeakPillRoot = weakPill.gameObject;

            mulliganConfirmButton = PrepUiTheme.CreateButton(
                "ConfirmBtn",
                bar.transform,
                "保留手牌",
                13.5f,
                new Color(0.12f, 0.16f, 0.22f, 0.94f),
                new Color(0.92f, 0.95f, 0.98f, 1f),
                new Color(0.72f, 0.78f, 0.86f, 0.65f));
            mulliganConfirmBg = mulliganConfirmButton.GetComponent<UnityEngine.UI.Image>();
            mulliganConfirmOutline = mulliganConfirmButton.GetComponent<UnityEngine.UI.Outline>();
            mulliganConfirmText = mulliganConfirmButton.GetComponentInChildren<TMP_Text>();
            var btnRect = (RectTransform)mulliganConfirmButton.transform;
            btnRect.anchorMin = new Vector2(1f, 0.5f);
            btnRect.anchorMax = new Vector2(1f, 0.5f);
            btnRect.pivot = new Vector2(1f, 0.5f);
            btnRect.anchoredPosition = new Vector2(-12f, 0f);
            btnRect.sizeDelta = new Vector2(146f, 32f);
            mulliganConfirmButton.navigation = new UnityEngine.UI.Navigation { mode = UnityEngine.UI.Navigation.Mode.None };
            mulliganConfirmButton.onClick.AddListener(() =>
            {
                if (Input.GetMouseButtonUp(0)) mulliganFocus = -1;
                SubmitMulligan();
            });

            mulliganBarRoot = bar.gameObject;
            mulliganBarRoot.SetActive(false);
        }

        public void ShowPrompt(string message)
        {
            if (promptBannerRoot != null)
            {
                promptBannerRoot.SetActive(!string.IsNullOrEmpty(message));
            }

            if (promptText != null)
            {
                promptText.text = message ?? string.Empty;
            }
        }

        public void HidePrompt()
        {
            if (promptBannerRoot != null)
            {
                promptBannerRoot.SetActive(false);
            }
        }

        public void ShowAimArrow(
            Vector2 startScreenPos,
            Vector2 endScreenPos,
            Color color)
        {
            aimArrowView?.Show(startScreenPos, endScreenPos, color);
        }

        public void HideAimArrow()
        {
            aimArrowView?.Hide();
        }

        public void SetDraggingCardVisual(CardInstanceId id, bool dragging)
        {
            if (TryGetCardView(id, out BattleCardItemView view))
            {
                view.SetDraggingVisual(dragging);
            }
        }

        public bool TryGetCardView(
            CardInstanceId id,
            out BattleCardItemView cardView)
        {
            for (int i = 0; i < handViews.Count; i++)
            {
                BattleCardItemView view = handViews[i];
                if (view != null &&
                    view.gameObject.activeSelf &&
                    view.BoundCard != null &&
                    view.BoundCard.InstanceId == id)
                {
                    cardView = view;
                    return true;
                }
            }

            cardView = null;
            return false;
        }

        public Vector2 GetCardScreenCenter(CardInstanceId id)
        {
            if (TryGetCardView(id, out BattleCardItemView view))
            {
                return view.GetScreenCenter();
            }

            if (handContainer != null)
            {
                return RectTransformUtility.WorldToScreenPoint(
                    null,
                    handContainer.position);
            }

            return new Vector2(Screen.width * 0.5f, 120f);
        }

        private void UpdateEnergyAndPiles(BattleContext context)
        {
            int curEnergy = context.Energy.CurrentEnergy;
            int maxEnergy = context.Energy.MaxEnergy;
            if (energyText != null)
            {
                energyText.text = $"{curEnergy}/{maxEnergy}";
            }

            if (lastDisplayedEnergy >= 0 && curEnergy != lastDisplayedEnergy)
            {
                PlayEnergyPunch();
            }

            lastDisplayedEnergy = curEnergy;

            if (drawPileCountText != null)
            {
                drawPileCountText.enableAutoSizing = true;
                drawPileCountText.fontSizeMin = 12;
                drawPileCountText.text = $"抽牌 {context.Cards.DrawPile.Count}\n手牌 {context.Cards.Hand.Count}/{context.Cards.Rules.MaxHandSize}";
            }

            if (discardPileCountText != null)
            {
                int exhaustCount = context.Cards.ExhaustPile.Count;
                discardPileCountText.text = exhaustCount > 0
                    ? $"弃牌 {context.Cards.DiscardPile.Count} · 消耗 {exhaustCount}"
                    : $"弃牌 {context.Cards.DiscardPile.Count}";
            }
        }

        public void ShowRevelationBanner(string cardName, string description)
        {
            EnsureRevelationBanner();
            if (revelationBannerGroup == null)
            {
                return;
            }

            if (revelationTitleText != null)
            {
                revelationTitleText.text = $"揭示弱点 · 【{cardName}】";
            }

            if (revelationBodyText != null)
            {
                revelationBodyText.text = description ?? string.Empty;
            }

            revelationTween?.Kill();
            revelationBannerGroup.gameObject.SetActive(true);
            revelationBannerGroup.alpha = 0f;

            Sequence seq = DOTween.Sequence().SetUpdate(true);
            seq.Append(revelationBannerGroup.DOFade(1f, 0.22f));
            seq.AppendInterval(2.2f);
            seq.Append(revelationBannerGroup.DOFade(0f, 0.35f));
            seq.OnComplete(() =>
            {
                if (revelationBannerGroup != null)
                {
                    revelationBannerGroup.gameObject.SetActive(false);
                }
            });
            revelationTween = seq;
        }

        private void EnsureRevelationBanner()
        {
            if (revelationBannerGroup != null)
            {
                return;
            }

            var bannerGo = new GameObject("RevelationBanner", typeof(RectTransform), typeof(CanvasGroup));
            bannerGo.transform.SetParent(transform, false);
            var rect = bannerGo.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.56f);
            rect.anchorMax = new Vector2(0.5f, 0.56f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(540f, 118f);

            revelationBannerGroup = bannerGo.GetComponent<CanvasGroup>();
            revelationBannerGroup.interactable = false;
            revelationBannerGroup.blocksRaycasts = false;

            var bg = bannerGo.AddComponent<UnityEngine.UI.Image>();
            bg.color = new Color(0.14f, 0.06f, 0.08f, 0.92f);
            bg.raycastTarget = false;

            var titleGo = new GameObject("Title", typeof(RectTransform));
            titleGo.transform.SetParent(rect, false);
            var titleRect = titleGo.GetComponent<RectTransform>();
            titleRect.anchorMin = new Vector2(0f, 0.52f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.offsetMin = new Vector2(20f, 4f);
            titleRect.offsetMax = new Vector2(-20f, -10f);
            revelationTitleText = titleGo.AddComponent<TextMeshProUGUI>();
            if (promptText != null) revelationTitleText.font = promptText.font;
            revelationTitleText.fontSize = 26f;
            revelationTitleText.fontStyle = FontStyles.Bold;
            revelationTitleText.alignment = TextAlignmentOptions.Center;
            revelationTitleText.color = new Color(1f, 0.42f, 0.48f, 1f);
            revelationTitleText.raycastTarget = false;

            var bodyGo = new GameObject("Body", typeof(RectTransform));
            bodyGo.transform.SetParent(rect, false);
            var bodyRect = bodyGo.GetComponent<RectTransform>();
            bodyRect.anchorMin = new Vector2(0f, 0f);
            bodyRect.anchorMax = new Vector2(1f, 0.54f);
            bodyRect.offsetMin = new Vector2(22f, 10f);
            bodyRect.offsetMax = new Vector2(-22f, -2f);
            revelationBodyText = bodyGo.AddComponent<TextMeshProUGUI>();
            if (promptText != null) revelationBodyText.font = promptText.font;
            revelationBodyText.fontSize = 18f;
            revelationBodyText.alignment = TextAlignmentOptions.Center;
            revelationBodyText.color = new Color(0.95f, 0.92f, 0.88f, 1f);
            revelationBodyText.raycastTarget = false;

            bannerGo.SetActive(false);
        }

        private void RebuildHandCards(
            BattleContext context,
            bool canInteract,
            Func<CardInstance, bool> isCardPlayable,
            Func<string, Sprite> iconLookup,
            CardInstanceId? selectedCardId,
            CardInstanceId? stagedCardId,
            ICollection<CardInstanceId> mulliganSelectedIds)
        {
            if (cardItemPrefab == null || handContainer == null)
            {
                return;
            }

            IReadOnlyList<CardInstance> hand = context.Cards.Hand;
            var visibleCards = new List<CardInstance>(hand.Count);
            for (int i = 0; i < hand.Count; i++)
            {
                if (stagedCardId.HasValue &&
                    hand[i].InstanceId == stagedCardId.Value)
                {
                    continue;
                }

                visibleCards.Add(hand[i]);
            }

            EnsureHandPoolSize(visibleCards.Count);
            visibleCardCount = visibleCards.Count;
            hoveredCardView = null;

            for (int i = 0; i < handViews.Count; i++)
            {
                BattleCardItemView view = handViews[i];
                if (i >= visibleCardCount)
                {
                    view.gameObject.SetActive(false);
                    continue;
                }

                CardInstance card = visibleCards[i];
                bool playable = canInteract &&
                    (isCardPlayable == null || isCardPlayable(card));
                Sprite icon = iconLookup?.Invoke(card.Profile.CardId);
                int effectiveCost = context.Rules != null
                    ? context.Rules.GetEffectiveEnergyCost(context, card.Profile)
                    : card.Profile.EnergyCost;

                view.gameObject.SetActive(true);
                view.Bind(card, icon, playable, effectiveCost);
            }

            ApplyFanPoses(instant: false);

            for (int i = 0; i < visibleCardCount; i++)
            {
                if (mulliganSelectedIds != null)
                {
                    handViews[i].SetMulliganMarkedVisual(
                        mulliganSelectedIds.Contains(visibleCards[i].InstanceId),
                        mulliganActive: true);
                }
                else
                {
                    handViews[i].SetMulliganMarkedVisual(false, mulliganActive: false);
                    handViews[i].SetSelectedVisual(
                        selectedCardId.HasValue &&
                        visibleCards[i].InstanceId == selectedCardId.Value);
                }
            }
        }

        private void ApplyFanPoses(bool instant)
        {
            int count = Mathf.Min(visibleCardCount, handViews.Count);
            if (count <= 0)
            {
                return;
            }

            int hoveredIndex = -1;
            if (hoveredCardView != null && hoveredCardView.gameObject.activeSelf)
            {
                for (int i = 0; i < count; i++)
                {
                    if (ReferenceEquals(handViews[i], hoveredCardView))
                    {
                        hoveredIndex = i;
                        break;
                    }
                }
            }

            float spacing = count > 1
                ? Mathf.Min(cardSpacing, maxHandSpread / (count - 1))
                : 0f;
            float midIndex = (count - 1) * 0.5f;

            for (int i = 0; i < count; i++)
            {
                BattleCardItemView view = handViews[i];
                if (view == null || !view.gameObject.activeSelf)
                {
                    continue;
                }

                float offset = i - midIndex;
                float normalized = count <= 1
                    ? 0f
                    : offset / Mathf.Max(1f, midIndex);
                float posX = offset * spacing;
                if (hoveredIndex >= 0 && i != hoveredIndex)
                {
                    int delta = i - hoveredIndex;
                    posX += Mathf.Sign(delta) *
                        (neighborPushOffset / Mathf.Sqrt(Mathf.Abs(delta)));
                }

                float posY = restBaseY - (normalized * normalized) * fanArchHeight;
                float rotZ = -normalized * maxFanAngle;

                view.SetFanPose(new Vector2(posX, posY), rotZ, i, instant);
            }
        }

        private void UpdateStagedSlot(
            BattleContext context,
            Func<string, Sprite> iconLookup,
            CardInstanceId? stagedCardId)
        {
            if (stagedSlotRoot == null || stagedCardContainer == null || cardItemPrefab == null)
            {
                return;
            }

            if (!stagedCardId.HasValue ||
                !context.Cards.TryGetHandCard(stagedCardId.Value, out CardInstance stagedCard))
            {
                hasVisibleStagedCard = false;
                stagedSlotRoot.SetActive(false);
                if (stagedCardView != null)
                {
                    stagedCardView.gameObject.SetActive(false);
                }

                return;
            }

            if (stagedCardView == null)
            {
                stagedCardView = Instantiate(cardItemPrefab, stagedCardContainer, false);
                stagedCardView.name = "StagedCardPreview";
                stagedCardView.Clicked += OnStagedCardItemClicked;
            }

            hasVisibleStagedCard = true;
            stagedSlotRoot.SetActive(isDeckHudVisible);
            stagedCardView.gameObject.SetActive(true);
            int stagedCost = context.Rules != null
                ? context.Rules.GetEffectiveEnergyCost(context, stagedCard.Profile)
                : stagedCard.Profile.EnergyCost;
            stagedCardView.Bind(
                stagedCard,
                iconLookup?.Invoke(stagedCard.Profile.CardId),
                playable: true,
                effectiveCost: stagedCost);
            stagedCardView.SetFanPose(Vector2.zero, 0f, 0, instant: true);
            stagedCardView.SetSelectedVisual(true);
        }

        private void EnsureHandPoolSize(int requiredCount)
        {
            while (handViews.Count < requiredCount)
            {
                BattleCardItemView item = Instantiate(
                    cardItemPrefab,
                    handContainer,
                    false);
                item.name = $"CardItem_{handViews.Count}";
                SubscribeItem(item);
                handViews.Add(item);
            }
        }

        private void SubscribeItem(BattleCardItemView item)
        {
            item.HoverEntered += OnItemHoverEntered;
            item.HoverExited += OnItemHoverExited;
            item.DragStarted += OnItemDragStarted;
            item.Dragged += OnItemDragged;
            item.DragEnded += OnItemDragEnded;
            item.Clicked += OnItemClicked;
        }

        private void UnsubscribeItem(BattleCardItemView item)
        {
            if (item == null)
            {
                return;
            }

            item.HoverEntered -= OnItemHoverEntered;
            item.HoverExited -= OnItemHoverExited;
            item.DragStarted -= OnItemDragStarted;
            item.Dragged -= OnItemDragged;
            item.DragEnded -= OnItemDragEnded;
            item.Clicked -= OnItemClicked;
        }

        private void OnItemHoverEntered(BattleCardItemView item)
        {
            hoveredCardView = item;
            ApplyFanPoses(instant: false);
            CardHoverEntered?.Invoke(item);
        }

        private void OnItemHoverExited(BattleCardItemView item)
        {
            if (ReferenceEquals(hoveredCardView, item))
            {
                hoveredCardView = null;
                ApplyFanPoses(instant: false);
            }

            CardHoverExited?.Invoke(item);
        }

        private void OnItemDragStarted(BattleCardItemView item, PointerEventData data) =>
            CardDragStarted?.Invoke(item, data);

        private void OnItemDragged(BattleCardItemView item, PointerEventData data) =>
            CardDragged?.Invoke(item, data);

        private void OnItemDragEnded(BattleCardItemView item, PointerEventData data) =>
            CardDragEnded?.Invoke(item, data);

        private void OnItemClicked(BattleCardItemView item) =>
            CardClicked?.Invoke(item);

        private void OnStagedCardItemClicked(BattleCardItemView item)
        {
            if (item != null && item.BoundCard != null)
            {
                StagedCardClicked?.Invoke(item.BoundCard.InstanceId);
            }
        }

        private void OnDestroy()
        {
            energyPunchTween?.Kill();
            energyPunchTween = null;
            drawPilePunchTween?.Kill();
            drawPilePunchTween = null;
            revelationTween?.Kill();
            revelationTween = null;

            for (int i = 0; i < handViews.Count; i++)
            {
                UnsubscribeItem(handViews[i]);
            }

            if (stagedCardView != null)
            {
                stagedCardView.Clicked -= OnStagedCardItemClicked;
            }
        }
    }
}
