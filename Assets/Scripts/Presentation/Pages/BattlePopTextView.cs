using System;
using DG.Tweening;
using TMPro;
using UnityEngine;

namespace FE.Presentation
{
    public class BattlePopTextView : MonoBehaviour
    {
        [SerializeField] private TMP_Text label;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private RectTransform rectTransform;
        [SerializeField, Min(10f)] private float floatDistance = 46f;
        [SerializeField, Min(0.1f)] private float duration = 0.78f;
        [SerializeField, Min(0f)] private float fadeStartTime = 0.46f;

        private Sequence popupTween;

        public RectTransform RectTransform => rectTransform;

        private void Awake()
        {
            if (label == null)
            {
                label = GetComponent<TMP_Text>();
            }

            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
            }

            if (rectTransform == null)
            {
                rectTransform = GetComponent<RectTransform>();
            }

            canvasGroup.alpha = 1f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }

        public void Play(string value, Color color, Action onCompleted, float scaleMultiplier = 1f)
        {
            popupTween?.Kill();
            popupTween = null;

            if (label == null || canvasGroup == null || rectTransform == null)
            {
                onCompleted?.Invoke();
                return;
            }

            label.text = value;
            label.color = color;
            label.fontStyle |= FontStyles.Bold;
            label.outlineWidth = 0.28f;
            label.outlineColor = new Color32(8, 12, 20, 250);
            label.raycastTarget = false;
            canvasGroup.alpha = 1f;

            float safeScale = Mathf.Max(0.5f, scaleMultiplier);
            rectTransform.localScale = Vector3.one * (0.65f * safeScale);

            Vector2 startPosition = rectTransform.anchoredPosition;
            float clampedDuration = BattlePresentationSettings.ScaleDuration(Mathf.Max(0.1f, duration));
            float fadeStart = Mathf.Clamp(
                BattlePresentationSettings.ScaleDuration(fadeStartTime),
                0f,
                clampedDuration - 0.01f);
            float fadeDuration = Mathf.Max(0.01f, clampedDuration - fadeStart);
            float punchUp = BattlePresentationSettings.ScaleDuration(0.10f);
            float punchSettle = BattlePresentationSettings.ScaleDuration(0.12f);

            popupTween = DOTween.Sequence()
                .SetLink(gameObject)
                .SetUpdate(true)
                .Append(
                    rectTransform.DOAnchorPos(
                        startPosition + Vector2.up * floatDistance,
                        clampedDuration)
                    .SetEase(Ease.OutCubic))
                .Insert(
                    0f,
                    rectTransform.DOScale(1.22f * safeScale, punchUp)
                        .SetEase(Ease.OutQuad))
                .Insert(
                    punchUp,
                    rectTransform.DOScale(1.0f * safeScale, punchSettle)
                        .SetEase(Ease.OutBack))
                .Insert(
                    fadeStart,
                    canvasGroup.DOFade(0f, fadeDuration)
                        .SetEase(Ease.InQuad))
                .OnComplete(() =>
                {
                    popupTween = null;
                    onCompleted?.Invoke();
                })
                .Play();
        }

        private void OnDestroy() => Stop();

        internal void Stop()
        {
            popupTween?.Kill();
            popupTween = null;
        }
    }
}
