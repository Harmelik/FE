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
        private bool isDeckHudVisible = true;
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
            CardInstanceId? stagedCardId = null)
        {
            if (context == null)
            {
                return;
            }

            UpdateEnergyAndPiles(context);
            RebuildHandCards(
                context,
                canInteract,
                isCardPlayable,
                iconLookup,
                selectedCardId,
                stagedCardId);
            UpdateStagedSlot(
                context,
                iconLookup,
                stagedCardId);
            ApplyDeckHudVisibility();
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
                drawPileCountText.text = $"抽牌 {context.Cards.DrawPile.Count}";
            }

            if (discardPileCountText != null)
            {
                discardPileCountText.text = $"弃牌 {context.Cards.DiscardPile.Count}";
            }
        }

        private void RebuildHandCards(
            BattleContext context,
            bool canInteract,
            Func<CardInstance, bool> isCardPlayable,
            Func<string, Sprite> iconLookup,
            CardInstanceId? selectedCardId,
            CardInstanceId? stagedCardId)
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

                view.gameObject.SetActive(true);
                view.Bind(card, icon, playable);
            }

            ApplyFanPoses(instant: false);

            for (int i = 0; i < visibleCardCount; i++)
            {
                handViews[i].SetSelectedVisual(
                    selectedCardId.HasValue &&
                    visibleCards[i].InstanceId == selectedCardId.Value);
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
            stagedCardView.Bind(
                stagedCard,
                iconLookup?.Invoke(stagedCard.Profile.CardId),
                playable: true);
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
