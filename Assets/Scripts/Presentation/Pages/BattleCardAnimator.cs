using System;
using System.Collections.Generic;
using DG.Tweening;
using FE.Core;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// Slay the Spire-style card flight animator ("Soul" proxy layer) driven by DOTween.
    /// Keeps hand layout and core game state clean while animating Shuffle, Draw,
    /// Center-Upper Showcase -> Discard/Exhaust, Stage-to-Slot, and Revelation weaknesses.
    /// </summary>
    public class BattleCardAnimator : MonoBehaviour
    {
        [Header("Timings (Seconds)")]
        [SerializeField, Min(0.25f)] private float durationScale = 1f;
        [SerializeField, Min(0.05f)] private float shuffleCardDuration = 0.42f;
        [SerializeField, Min(0f)] private float shuffleStagger = 0.06f;
        [SerializeField, Min(0.05f)] private float drawDuration = 0.38f;
        [SerializeField, Min(0f)] private float drawStagger = 0.11f;
        [SerializeField, Min(0.05f)] private float playToCenterDuration = 0.26f;
        [SerializeField, Min(0f)] private float playHoldDuration = 0.55f;
        [SerializeField, Min(0.05f)] private float playToDiscardDuration = 0.36f;
        [SerializeField, Min(0.05f)] private float playExhaustDissolveDuration = 0.45f;
        [SerializeField, Min(0.05f)] private float revelationToCenterDuration = 0.36f;
        [SerializeField, Min(0f)] private float revelationHoldDuration = 1.05f;
        [SerializeField, Min(0.05f)] private float revelationToDiscardDuration = 0.38f;
        [SerializeField, Min(0.05f)] private float stageDuration = 0.34f;

        [Header("Showcase Anchor")]
        [SerializeField, Range(0.35f, 0.85f)] private float showcaseNormalizedY = 0.58f;
        [SerializeField] private Sprite cardBackSprite;

        private RectTransform hudRoot;
        private RectTransform flightLayer;
        private BattleCardItemView cardItemPrefab;
        private Transform drawPileAnchor;
        private Transform discardPileAnchor;
        private Transform stagedSlotAnchor;
        private Transform handContainer;

        private readonly Queue<BattleCardItemView> faceProxyPool = new();
        private readonly List<BattleCardItemView> activeFaceProxies = new();
        private readonly Queue<RectTransform> backProxyPool = new();
        private readonly List<RectTransform> activeBackProxies = new();
        private readonly List<Sequence> activeSequences = new();
        private readonly List<BattleCardItemView> hiddenRealCards = new();

        private Canvas cachedCanvas;
        private Tween drawPilePunchTween;
        private Tween discardPilePunchTween;
        private Sequence activeFlowBatchSequence;

        public bool IsAnimating =>
            activeSequences.Count > 0 ||
            (activeFlowBatchSequence != null && activeFlowBatchSequence.IsActive());

        public void Configure(
            RectTransform root,
            BattleCardItemView prefab,
            Transform drawAnchor,
            Transform discardAnchor,
            Transform stagedAnchor,
            Transform handRoot)
        {
            hudRoot = root != null ? root : (transform as RectTransform);
            cardItemPrefab = prefab;
            drawPileAnchor = drawAnchor;
            discardPileAnchor = discardAnchor;
            stagedSlotAnchor = stagedAnchor;
            handContainer = handRoot;
            cachedCanvas = GetComponentInParent<Canvas>();
            EnsureFlightLayer();
        }

        public void EnsureFlightLayer()
        {
            hudRoot ??= transform as RectTransform;
            if (hudRoot == null)
            {
                return;
            }

            if (flightLayer != null)
            {
                flightLayer.SetAsLastSibling();
                return;
            }

            var layerGo = new GameObject("CardFlightLayer", typeof(RectTransform), typeof(CanvasGroup));
            layerGo.transform.SetParent(hudRoot, false);
            flightLayer = layerGo.GetComponent<RectTransform>();
            flightLayer.anchorMin = Vector2.zero;
            flightLayer.anchorMax = Vector2.one;
            flightLayer.pivot = new Vector2(0.5f, 0.5f);
            flightLayer.offsetMin = Vector2.zero;
            flightLayer.offsetMax = Vector2.zero;

            var group = layerGo.GetComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            group.alpha = 1f;
            flightLayer.SetAsLastSibling();
        }

        public void PlayFlowBatch(
            IReadOnlyList<CardFlowEvent> events,
            BattleContext context,
            Func<string, Sprite> iconLookup,
            Func<CardInstanceId, BattleCardItemView> handViewLookup,
            Action<CardInstance> onRevelationImpact = null,
            float initialDelay = 0f)
        {
            if (events == null || events.Count == 0)
            {
                return;
            }

            if (!Application.isPlaying)
            {
                for (int i = 0; i < events.Count; i++)
                {
                    if (events[i].Kind == CardFlowEventKind.RevealedOnDraw)
                    {
                        onRevelationImpact?.Invoke(events[i].Card);
                    }
                }

                return;
            }

            EnsureFlightLayer();
            if (flightLayer == null || cardItemPrefab == null)
            {
                return;
            }

            // Force canvas layout sync so newly built hand slots report exact anchored/world coordinates.
            Canvas.ForceUpdateCanvases();

            if (activeFlowBatchSequence != null && activeFlowBatchSequence.IsActive())
            {
                activeFlowBatchSequence.Complete(true);
            }

            float scale = Mathf.Max(0.25f, durationScale);
            Sequence batch = DOTween.Sequence().SetUpdate(true);
            float cursorTime = Mathf.Max(0f, initialDelay);
            int drawBurstIndex = 0;

            for (int i = 0; i < events.Count; i++)
            {
                CardFlowEvent ev = events[i];
                switch (ev.Kind)
                {
                    case CardFlowEventKind.Shuffled:
                    {
                        float shuffleEnd = AppendShuffleSegment(batch, cursorTime, ev.Count, scale);
                        cursorTime = Mathf.Max(cursorTime, shuffleEnd);
                        drawBurstIndex = 0;
                        break;
                    }

                    case CardFlowEventKind.DrawnToHand:
                    {
                        BattleCardItemView targetHandView = handViewLookup?.Invoke(ev.Card.InstanceId);
                        float launchTime = cursorTime + drawBurstIndex * (drawStagger * scale);
                        AppendDrawSegment(batch, launchTime, ev.Card, context, iconLookup, targetHandView, scale);
                        drawBurstIndex++;
                        break;
                    }

                    case CardFlowEventKind.RevealedOnDraw:
                    {
                        float previousDrawsEnd = drawBurstIndex > 0
                            ? cursorTime + (drawBurstIndex - 1) * (drawStagger * scale) + (drawDuration * scale) * 0.65f
                            : cursorTime;
                        float revEnd = AppendRevelationSegment(
                            batch,
                            previousDrawsEnd,
                            ev.Card,
                            context,
                            iconLookup,
                            onRevelationImpact,
                            scale);
                        cursorTime = revEnd;
                        drawBurstIndex = 0;
                        break;
                    }
                }
            }

            activeFlowBatchSequence = batch;
            TrackSequence(batch, () =>
            {
                if (ReferenceEquals(activeFlowBatchSequence, batch))
                {
                    activeFlowBatchSequence = null;
                }
            });
        }

        public void PlayCardCast(
            CardInstance card,
            Sprite icon,
            int effectiveCost,
            Vector2 startScreenPos,
            bool exhaust)
        {
            if (card == null || !Application.isPlaying)
            {
                return;
            }

            EnsureFlightLayer();
            if (flightLayer == null || cardItemPrefab == null)
            {
                return;
            }

            float scale = Mathf.Max(0.25f, durationScale);
            float toCenterDur = playToCenterDuration * scale;
            float holdDur = playHoldDuration * scale;
            float toDiscardDur = playToDiscardDuration * scale;
            float dissolveDur = playExhaustDissolveDuration * scale;

            BattleCardItemView proxy = RentFaceProxy(card, icon, effectiveCost);
            RectTransform rect = proxy.transform as RectTransform;
            Vector2 p0 = GetFlightLocalPosFromScreen(startScreenPos);
            Vector2 centerPos = GetShowcaseLocalPos();

            rect.anchoredPosition = p0;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one * 0.95f;

            Sequence seq = DOTween.Sequence().SetUpdate(true);
            Vector2 ctrlIn = (p0 + centerPos) * 0.5f + new Vector2(0f, 60f);
            seq.Append(DOQuadraticBezier(rect, p0, ctrlIn, centerPos, toCenterDur, Ease.OutBack));
            seq.Join(rect.DOScale(Vector3.one * 1.15f, toCenterDur).SetEase(Ease.OutBack));
            seq.AppendInterval(holdDur);

            if (exhaust)
            {
                seq.Append(rect.DOAnchorPos(centerPos + new Vector2(0f, 52f), dissolveDur).SetEase(Ease.OutQuad));
                seq.Join(rect.DOScale(Vector3.one * 1.28f, dissolveDur).SetEase(Ease.OutQuad));
                if (proxy.ProxyCanvasGroup != null)
                {
                    seq.Join(proxy.ProxyCanvasGroup.DOFade(0f, dissolveDur).SetEase(Ease.InQuad));
                }
            }
            else
            {
                Vector2 discardPos = GetDiscardLocalPos();
                Vector2 ctrlOut = (centerPos + discardPos) * 0.5f + new Vector2(85f, 110f);
                seq.Append(DOQuadraticBezier(rect, centerPos, ctrlOut, discardPos, toDiscardDur, Ease.InQuad));
                seq.Join(rect.DOScale(Vector3.one * 0.22f, toDiscardDur).SetEase(Ease.InQuad));
                seq.Join(rect.DOLocalRotate(new Vector3(0f, 0f, -26f), toDiscardDur).SetEase(Ease.InQuad));
                seq.AppendCallback(PunchDiscardPile);
            }

            TrackSequence(seq, () => ReturnFaceProxy(proxy));
        }

        public void PlayStageToSlot(
            CardInstance card,
            Sprite icon,
            int effectiveCost,
            Vector2 startScreenPos,
            BattleCardItemView realStagedView)
        {
            if (card == null || !Application.isPlaying)
            {
                return;
            }

            EnsureFlightLayer();
            if (flightLayer == null || cardItemPrefab == null)
            {
                return;
            }

            if (realStagedView != null)
            {
                HideRealCardTemporarily(realStagedView);
            }

            float scale = Mathf.Max(0.25f, durationScale);
            float flyDur = stageDuration * scale;

            Canvas.ForceUpdateCanvases();
            BattleCardItemView proxy = RentFaceProxy(card, icon, effectiveCost);
            RectTransform rect = proxy.transform as RectTransform;
            Vector2 p0 = GetFlightLocalPosFromScreen(startScreenPos);
            Vector2 p2 = GetStagedSlotLocalPos();
            Vector2 ctrl = (p0 + p2) * 0.5f + new Vector2(-45f, 95f);

            rect.anchoredPosition = p0;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one * 0.92f;

            Sequence seq = DOTween.Sequence().SetUpdate(true);
            seq.Append(DOQuadraticBezier(rect, p0, ctrl, p2, flyDur, Ease.OutCubic));
            seq.Join(rect.DOScale(Vector3.one * 0.85f, flyDur).SetEase(Ease.OutCubic));
            seq.AppendCallback(() =>
            {
                RevealRealCard(realStagedView);
                if (realStagedView != null)
                {
                    realStagedView.transform.DOPunchScale(new Vector3(0.14f, 0.14f, 0f), 0.18f, 4, 0.5f).SetUpdate(true);
                }
            });

            TrackSequence(seq, () =>
            {
                RevealRealCard(realStagedView);
                ReturnFaceProxy(proxy);
            });
        }

        public Vector2 GetStagedSlotScreenCenter()
        {
            if (stagedSlotAnchor != null)
            {
                return RectTransformUtility.WorldToScreenPoint(GetUiCamera(), stagedSlotAnchor.position);
            }

            return new Vector2(Screen.width * 0.16f, Screen.height * 0.16f);
        }

        public void CancelAll()
        {
            activeFlowBatchSequence = null;

            for (int i = activeSequences.Count - 1; i >= 0; i--)
            {
                activeSequences[i]?.Kill(false);
            }

            activeSequences.Clear();

            for (int i = activeFaceProxies.Count - 1; i >= 0; i--)
            {
                ReturnFaceProxy(activeFaceProxies[i]);
            }

            for (int i = activeBackProxies.Count - 1; i >= 0; i--)
            {
                ReturnBackProxy(activeBackProxies[i]);
            }

            for (int i = hiddenRealCards.Count - 1; i >= 0; i--)
            {
                BattleCardItemView real = hiddenRealCards[i];
                if (real != null)
                {
                    real.SetFlightHidden(false);
                }
            }

            hiddenRealCards.Clear();
        }

        private float AppendShuffleSegment(Sequence batch, float startTime, int cardCount, float scale)
        {
            int burstCount = Mathf.Clamp(cardCount, 3, 6);
            float cardDur = shuffleCardDuration * scale;
            float stagger = shuffleStagger * scale;
            Vector2 p0 = GetDiscardLocalPos();
            Vector2 p2 = GetDrawLocalPos();
            Vector2 ctrl = (p0 + p2) * 0.5f + new Vector2(0f, 175f);

            float lastEnd = startTime;
            for (int i = 0; i < burstCount; i++)
            {
                float t = startTime + i * stagger;
                RectTransform back = RentBackProxy();
                back.gameObject.SetActive(false);

                Sequence cardSeq = DOTween.Sequence().SetUpdate(true);
                cardSeq.AppendCallback(() =>
                {
                    back.gameObject.SetActive(true);
                    back.anchoredPosition = p0;
                    back.localScale = Vector3.one * 0.34f;
                    back.localRotation = Quaternion.Euler(0f, 0f, 18f);
                });
                cardSeq.Append(DOQuadraticBezier(back, p0, ctrl, p2, cardDur, Ease.InOutCubic));
                cardSeq.Join(back.DOScale(Vector3.one * 0.25f, cardDur));
                cardSeq.Join(back.DOLocalRotate(new Vector3(0f, 0f, -12f), cardDur));
                if (i == burstCount - 1)
                {
                    cardSeq.AppendCallback(PunchDrawPile);
                }

                cardSeq.OnKill(() => ReturnBackProxy(back));
                cardSeq.OnComplete(() => ReturnBackProxy(back));
                batch.Insert(t, cardSeq);
                lastEnd = Mathf.Max(lastEnd, t + cardDur);
            }

            return lastEnd + 0.08f * scale;
        }

        private void AppendDrawSegment(
            Sequence batch,
            float startTime,
            CardInstance card,
            BattleContext context,
            Func<string, Sprite> iconLookup,
            BattleCardItemView targetHandView,
            float scale)
        {
            if (targetHandView != null)
            {
                HideRealCardTemporarily(targetHandView);
            }

            float dur = drawDuration * scale;
            int cost = context?.Rules != null
                ? context.Rules.GetEffectiveEnergyCost(context, card.Profile)
                : card.Profile.EnergyCost;
            Sprite icon = iconLookup?.Invoke(card.Profile.CardId);
            BattleCardItemView proxy = RentFaceProxy(card, icon, cost);
            proxy.gameObject.SetActive(false);

            RectTransform rect = proxy.transform as RectTransform;
            Vector2 p0 = GetDrawLocalPos();
            Vector2 p2 = ResolveHandTargetLocalPos(targetHandView);
            float targetRotZ = targetHandView != null ? targetHandView.BaseRotationZ : 0f;
            Vector2 ctrl = (p0 + p2) * 0.5f + new Vector2(0f, 125f);

            Sequence seq = DOTween.Sequence().SetUpdate(true);
            seq.AppendCallback(() =>
            {
                proxy.gameObject.SetActive(true);
                rect.anchoredPosition = p0;
                rect.localScale = Vector3.one * 0.25f;
                rect.localRotation = Quaternion.Euler(0f, 0f, 14f);
            });
            seq.Append(DOQuadraticBezier(rect, p0, ctrl, p2, dur, Ease.OutCubic));
            seq.Join(rect.DOScale(Vector3.one, dur).SetEase(Ease.OutCubic));
            seq.Join(rect.DOLocalRotate(new Vector3(0f, 0f, targetRotZ), dur).SetEase(Ease.OutCubic));
            seq.AppendCallback(() =>
            {
                RevealRealCard(targetHandView);
                ReturnFaceProxy(proxy);
            });
            seq.OnKill(() =>
            {
                RevealRealCard(targetHandView);
                ReturnFaceProxy(proxy);
            });

            batch.Insert(startTime, seq);
        }

        private float AppendRevelationSegment(
            Sequence batch,
            float startTime,
            CardInstance card,
            BattleContext context,
            Func<string, Sprite> iconLookup,
            Action<CardInstance> onImpact,
            float scale)
        {
            float toCenterDur = revelationToCenterDuration * scale;
            float holdDur = revelationHoldDuration * scale;
            float toDiscardDur = revelationToDiscardDuration * scale;

            int cost = context?.Rules != null
                ? context.Rules.GetEffectiveEnergyCost(context, card.Profile)
                : card.Profile.EnergyCost;
            Sprite icon = iconLookup?.Invoke(card.Profile.CardId);
            BattleCardItemView proxy = RentFaceProxy(card, icon, cost);
            proxy.gameObject.SetActive(false);

            RectTransform rect = proxy.transform as RectTransform;
            Vector2 p0 = GetDrawLocalPos();
            Vector2 centerPos = GetShowcaseLocalPos();
            Vector2 p2 = GetDiscardLocalPos();
            Vector2 ctrlIn = (p0 + centerPos) * 0.5f + new Vector2(-40f, 110f);
            Vector2 ctrlOut = (centerPos + p2) * 0.5f + new Vector2(75f, 115f);

            Sequence seq = DOTween.Sequence().SetUpdate(true);
            seq.AppendCallback(() =>
            {
                proxy.gameObject.SetActive(true);
                rect.anchoredPosition = p0;
                rect.localScale = Vector3.one * 0.28f;
                rect.localRotation = Quaternion.Euler(0f, 0f, 16f);
            });
            seq.Append(DOQuadraticBezier(rect, p0, ctrlIn, centerPos, toCenterDur, Ease.OutBack));
            seq.Join(rect.DOScale(Vector3.one * 1.28f, toCenterDur).SetEase(Ease.OutBack));
            seq.Join(rect.DOLocalRotate(Vector3.zero, toCenterDur).SetEase(Ease.OutCubic));
            seq.AppendCallback(() => onImpact?.Invoke(card));
            seq.Append(rect.DOShakeAnchorPos(0.20f, new Vector2(12f, 6f), 14, 90f, false, true));
            seq.AppendInterval(Mathf.Max(0f, holdDur - 0.20f));
            seq.Append(DOQuadraticBezier(rect, centerPos, ctrlOut, p2, toDiscardDur, Ease.InQuad));
            seq.Join(rect.DOScale(Vector3.one * 0.22f, toDiscardDur).SetEase(Ease.InQuad));
            seq.Join(rect.DOLocalRotate(new Vector3(0f, 0f, -26f), toDiscardDur).SetEase(Ease.InQuad));
            seq.AppendCallback(() =>
            {
                PunchDiscardPile();
                ReturnFaceProxy(proxy);
            });
            seq.OnKill(() => ReturnFaceProxy(proxy));

            batch.Insert(startTime, seq);
            return startTime + toCenterDur + holdDur + toDiscardDur + 0.08f * scale;
        }

        private Vector2 ResolveHandTargetLocalPos(BattleCardItemView targetHandView)
        {
            if (targetHandView != null && handContainer != null)
            {
                Vector3 worldPos = handContainer.TransformPoint(targetHandView.BaseAnchoredPosition);
                Vector2 screenPos = RectTransformUtility.WorldToScreenPoint(GetUiCamera(), worldPos);
                return GetFlightLocalPosFromScreen(screenPos);
            }

            return new Vector2(0f, -flightLayer.rect.height * 0.38f);
        }

        private Vector2 GetDrawLocalPos() =>
            GetFlightLocalPosFromWorld(drawPileAnchor, new Vector2(-0.42f, -0.40f));

        private Vector2 GetDiscardLocalPos() =>
            GetFlightLocalPosFromWorld(discardPileAnchor, new Vector2(0.42f, -0.40f));

        private Vector2 GetStagedSlotLocalPos() =>
            GetFlightLocalPosFromWorld(stagedSlotAnchor, new Vector2(-0.34f, -0.34f));

        private Vector2 GetShowcaseLocalPos()
        {
            Rect r = flightLayer.rect;
            float h = r.height > 1f ? r.height : 1080f;
            return new Vector2(0f, (showcaseNormalizedY - 0.5f) * h);
        }

        private Vector2 GetFlightLocalPosFromWorld(Transform anchor, Vector2 fallbackNormalizedOffset)
        {
            if (anchor != null)
            {
                Vector2 screenPos = RectTransformUtility.WorldToScreenPoint(GetUiCamera(), anchor.position);
                return GetFlightLocalPosFromScreen(screenPos);
            }

            Rect r = flightLayer.rect;
            float w = r.width > 1f ? r.width : 1920f;
            float h = r.height > 1f ? r.height : 1080f;
            return new Vector2(w * fallbackNormalizedOffset.x, h * fallbackNormalizedOffset.y);
        }

        private Vector2 GetFlightLocalPosFromScreen(Vector2 screenPos)
        {
            if (flightLayer == null)
            {
                return Vector2.zero;
            }

            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                flightLayer,
                screenPos,
                GetUiCamera(),
                out Vector2 localPos);
            return localPos;
        }

        private Camera GetUiCamera()
        {
            cachedCanvas ??= GetComponentInParent<Canvas>();
            if (cachedCanvas != null && cachedCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                return cachedCanvas.worldCamera;
            }

            return null;
        }

        private static Tween DOQuadraticBezier(
            RectTransform target,
            Vector2 p0,
            Vector2 control,
            Vector2 p2,
            float duration,
            Ease ease)
        {
            return DOVirtual.Float(0f, 1f, duration, t =>
            {
                if (target == null)
                {
                    return;
                }

                float u = 1f - t;
                target.anchoredPosition = (u * u * p0) + (2f * u * t * control) + (t * t * p2);
            })
            .SetEase(ease)
            .SetTarget(target)
            .SetUpdate(true);
        }

        private BattleCardItemView RentFaceProxy(CardInstance card, Sprite icon, int effectiveCost)
        {
            BattleCardItemView proxy = faceProxyPool.Count > 0
                ? faceProxyPool.Dequeue()
                : Instantiate(cardItemPrefab, flightLayer, false);
            proxy.name = $"FlightCard_{card.Profile.CardId}";
            proxy.transform.SetParent(flightLayer, false);
            var rect = proxy.transform as RectTransform;
            if (rect != null)
            {
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
            }

            proxy.transform.SetAsLastSibling();
            proxy.ConfigureAsFlightProxy();
            proxy.ResetProxyVisual();
            proxy.Bind(card, icon, playable: true, effectiveCost: effectiveCost);
            proxy.gameObject.SetActive(true);
            activeFaceProxies.Add(proxy);
            return proxy;
        }

        private void ReturnFaceProxy(BattleCardItemView proxy)
        {
            if (proxy == null)
            {
                return;
            }

            activeFaceProxies.Remove(proxy);
            proxy.ResetProxyVisual();
            proxy.gameObject.SetActive(false);
            if (!faceProxyPool.Contains(proxy))
            {
                faceProxyPool.Enqueue(proxy);
            }
        }

        private RectTransform RentBackProxy()
        {
            RectTransform back = backProxyPool.Count > 0
                ? backProxyPool.Dequeue()
                : CreateProceduralCardBack();
            back.SetParent(flightLayer, false);
            back.SetAsLastSibling();
            back.gameObject.SetActive(true);
            activeBackProxies.Add(back);
            return back;
        }

        private void ReturnBackProxy(RectTransform back)
        {
            if (back == null)
            {
                return;
            }

            activeBackProxies.Remove(back);
            back.DOKill(false);
            back.gameObject.SetActive(false);
            if (!backProxyPool.Contains(back))
            {
                backProxyPool.Enqueue(back);
            }
        }

        private RectTransform CreateProceduralCardBack()
        {
            var rootGo = new GameObject("CardBackProxy", typeof(RectTransform), typeof(Image));
            rootGo.transform.SetParent(flightLayer, false);
            var rootRect = rootGo.GetComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(0.5f, 0.5f);
            rootRect.anchorMax = new Vector2(0.5f, 0.5f);
            rootRect.pivot = new Vector2(0.5f, 0.5f);
            rootRect.sizeDelta = new Vector2(190f, 268f);

            var bg = rootGo.GetComponent<Image>();
            bg.sprite = cardBackSprite;
            bg.color = cardBackSprite != null ? Color.white : new Color(0.09f, 0.12f, 0.19f, 0.98f);
            bg.raycastTarget = false;

            if (cardBackSprite == null)
            {
                var borderGo = new GameObject("GoldBorder", typeof(RectTransform), typeof(Image));
                borderGo.transform.SetParent(rootRect, false);
                var borderRect = borderGo.GetComponent<RectTransform>();
                borderRect.anchorMin = Vector2.zero;
                borderRect.anchorMax = Vector2.one;
                borderRect.offsetMin = new Vector2(8f, 8f);
                borderRect.offsetMax = new Vector2(-8f, -8f);
                var borderImg = borderGo.GetComponent<Image>();
                borderImg.color = new Color(0.78f, 0.63f, 0.29f, 0.9f);
                borderImg.raycastTarget = false;

                var innerGo = new GameObject("InnerNavy", typeof(RectTransform), typeof(Image));
                innerGo.transform.SetParent(borderRect, false);
                var innerRect = innerGo.GetComponent<RectTransform>();
                innerRect.anchorMin = Vector2.zero;
                innerRect.anchorMax = Vector2.one;
                innerRect.offsetMin = new Vector2(4f, 4f);
                innerRect.offsetMax = new Vector2(-4f, -4f);
                var innerImg = innerGo.GetComponent<Image>();
                innerImg.color = new Color(0.11f, 0.16f, 0.25f, 1f);
                innerImg.raycastTarget = false;

                var crestGo = new GameObject("Crest", typeof(RectTransform), typeof(Image));
                crestGo.transform.SetParent(innerRect, false);
                var crestRect = crestGo.GetComponent<RectTransform>();
                crestRect.sizeDelta = new Vector2(46f, 46f);
                crestRect.localRotation = Quaternion.Euler(0f, 0f, 45f);
                var crestImg = crestGo.GetComponent<Image>();
                crestImg.color = new Color(0.84f, 0.68f, 0.34f, 0.92f);
                crestImg.raycastTarget = false;
            }

            return rootRect;
        }

        private void HideRealCardTemporarily(BattleCardItemView view)
        {
            if (view == null)
            {
                return;
            }

            view.SetFlightHidden(true);
            if (!hiddenRealCards.Contains(view))
            {
                hiddenRealCards.Add(view);
            }
        }

        private void RevealRealCard(BattleCardItemView view)
        {
            if (view == null)
            {
                return;
            }

            view.SetFlightHidden(false);
            hiddenRealCards.Remove(view);
        }

        private void PunchDrawPile()
        {
            if (drawPileAnchor == null)
            {
                return;
            }

            drawPilePunchTween?.Kill(false);
            drawPileAnchor.localScale = Vector3.one;
            drawPilePunchTween = drawPileAnchor
                .DOPunchScale(new Vector3(0.20f, 0.20f, 0f), 0.22f, 5, 0.5f)
                .SetUpdate(true);
        }

        private void PunchDiscardPile()
        {
            if (discardPileAnchor == null)
            {
                return;
            }

            discardPilePunchTween?.Kill(false);
            discardPileAnchor.localScale = Vector3.one;
            discardPilePunchTween = discardPileAnchor
                .DOPunchScale(new Vector3(0.20f, 0.20f, 0f), 0.22f, 5, 0.5f)
                .SetUpdate(true);
        }

        private void TrackSequence(Sequence seq, Action cleanup)
        {
            if (seq == null)
            {
                return;
            }

            bool cleaned = false;
            activeSequences.Add(seq);

            void Finish()
            {
                if (cleaned)
                {
                    return;
                }

                cleaned = true;
                activeSequences.Remove(seq);
                cleanup?.Invoke();
            }

            seq.OnComplete(Finish);
            seq.OnKill(Finish);
        }

        private void OnDestroy()
        {
            drawPilePunchTween?.Kill(false);
            discardPilePunchTween?.Kill(false);
            CancelAll();
        }
    }
}
