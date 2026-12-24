using System.Collections;
using DG.Tweening;
using FE.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// Crisp diagonal critical-hit / signature-skill Cut-In banner (sortingOrder = 54).
    /// Scales smoothly with BattlePresentationSettings.ScaleDuration.
    /// </summary>
    public sealed class BattleCritCutInView : MonoBehaviour
    {
        private Canvas overlayCanvas;
        private GameObject rootObject;
        private RectTransform bandRect;
        private CanvasGroup bandGroup;
        private Image bandBg;
        private Image portraitBg;
        private TMP_Text portraitGlyph;
        private TMP_Text shoutText;
        private TMP_Text subtitleText;
        private Sequence activeSeq;
        private bool isBuilt;

        public IEnumerator PlayCutInRoutine(BattleUnit unit, string shout, string subtitle, bool isEnemy)
        {
            EnsureBuilt();
            activeSeq?.Kill();
            rootObject.SetActive(true);

            string name = unit != null ? unit.DisplayName : "角色";
            portraitGlyph.text = string.IsNullOrEmpty(name) ? "★" : name.Substring(0, 1);
            shoutText.text = string.IsNullOrEmpty(shout) ? "CRITICAL!" : shout;
            subtitleText.text = string.IsNullOrEmpty(subtitle) ? name : subtitle;

            if (isEnemy)
            {
                bandBg.color = new Color(0.32f, 0.05f, 0.09f, 0.96f);
                portraitBg.color = new Color(0.76f, 0.17f, 0.24f, 1f);
            }
            else
            {
                bandBg.color = new Color(0.04f, 0.13f, 0.30f, 0.96f);
                portraitBg.color = new Color(0.14f, 0.42f, 0.78f, 1f);
            }

            float inDur = BattlePresentationSettings.ScaleDuration(0.11f);
            float holdDur = BattlePresentationSettings.ScaleDuration(0.28f);
            float outDur = BattlePresentationSettings.ScaleDuration(0.12f);

            bandRect.anchoredPosition = new Vector2(-1200f, 80f);
            bandGroup.alpha = 0f;
            shoutText.rectTransform.localScale = Vector3.one * 1.16f;

            activeSeq = DOTween.Sequence().SetUpdate(true);
            activeSeq.Append(bandRect.DOAnchorPosX(0f, inDur).SetEase(Ease.OutCubic));
            activeSeq.Join(bandGroup.DOFade(1f, inDur * 0.8f));
            activeSeq.Join(shoutText.rectTransform.DOScale(1f, inDur * 1.2f).SetEase(Ease.OutBack));
            activeSeq.Append(bandRect.DOAnchorPosX(28f, holdDur).SetEase(Ease.Linear));
            activeSeq.Append(bandRect.DOAnchorPosX(1200f, outDur).SetEase(Ease.InCubic));
            activeSeq.Join(bandGroup.DOFade(0f, outDur));

            yield return activeSeq.WaitForCompletion();
            rootObject.SetActive(false);
        }

        public void HideImmediate()
        {
            activeSeq?.Kill();
            activeSeq = null;
            if (rootObject != null)
            {
                rootObject.SetActive(false);
            }
        }

        private void EnsureBuilt()
        {
            if (isBuilt)
            {
                return;
            }

            isBuilt = true;
            overlayCanvas = PrepUiTheme.CreateOverlayCanvas("BattleCritCutInCanvas", sortingOrder: 54);
            RectTransform root = overlayCanvas.transform as RectTransform;

            RectTransform wrap = PrepUiTheme.CreateRect("CutInRoot", root);
            PrepUiTheme.Stretch(wrap);
            rootObject = wrap.gameObject;

            bandBg = PrepUiTheme.CreateHairlinePanel("CutInBand", wrap, new Color(0.04f, 0.13f, 0.30f, 0.96f), PrepUiTheme.GoldBright, 3f);
            bandRect = bandBg.rectTransform;
            bandRect.anchorMin = new Vector2(0.5f, 0.5f);
            bandRect.anchorMax = new Vector2(0.5f, 0.5f);
            bandRect.pivot = new Vector2(0.5f, 0.5f);
            bandRect.anchoredPosition = new Vector2(0f, 80f);
            bandRect.sizeDelta = new Vector2(2100f, 128f);
            bandRect.localRotation = Quaternion.Euler(0f, 0f, -2f);
            bandBg.raycastTarget = false;

            // Subtle inner golden sheen band for depth
            RectTransform sheenRect = PrepUiTheme.CreateRect("SheenStrip", bandBg.transform);
            sheenRect.anchorMin = new Vector2(0f, 0.22f);
            sheenRect.anchorMax = new Vector2(1f, 0.78f);
            sheenRect.offsetMin = Vector2.zero;
            sheenRect.offsetMax = Vector2.zero;
            Image sheenImg = sheenRect.gameObject.AddComponent<Image>();
            sheenImg.sprite = BattleHudIconCatalog.GetSolidWhiteSprite();
            sheenImg.color = new Color(1f, 0.85f, 0.38f, 0.14f);
            sheenImg.raycastTarget = false;

            bandGroup = bandBg.gameObject.AddComponent<CanvasGroup>();
            bandGroup.blocksRaycasts = false;
            bandGroup.interactable = false;

            portraitBg = PrepUiTheme.CreateHairlinePanel("Crest", bandBg.transform, new Color(0.14f, 0.42f, 0.78f, 1f), PrepUiTheme.GoldBright, 2.5f);
            portraitBg.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            portraitBg.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            portraitBg.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            portraitBg.rectTransform.anchoredPosition = new Vector2(-190f, 0f);
            portraitBg.rectTransform.sizeDelta = new Vector2(96f, 96f);
            portraitBg.raycastTarget = false;

            portraitGlyph = PrepUiTheme.CreateText("Glyph", portraitBg.transform, "骑", 44f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(portraitGlyph.rectTransform);
            portraitGlyph.outlineWidth = 0.20f;
            portraitGlyph.outlineColor = new Color32(8, 12, 20, 255);
            portraitGlyph.raycastTarget = false;

            shoutText = PrepUiTheme.CreateText("Shout", bandBg.transform, "CRITICAL!", 50f, PrepUiTheme.GoldBright, TextAlignmentOptions.MidlineLeft, FontStyles.Bold | FontStyles.Italic);
            shoutText.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            shoutText.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            shoutText.rectTransform.pivot = new Vector2(0f, 0.5f);
            shoutText.rectTransform.anchoredPosition = new Vector2(-116f, 16f);
            shoutText.rectTransform.sizeDelta = new Vector2(560f, 58f);
            shoutText.outlineWidth = 0.24f;
            shoutText.outlineColor = new Color32(8, 12, 20, 255);
            shoutText.raycastTarget = false;

            subtitleText = PrepUiTheme.CreateText("Subtitle", bandBg.transform, "", 22f, new Color(0.90f, 0.96f, 1f, 1f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            subtitleText.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            subtitleText.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            subtitleText.rectTransform.pivot = new Vector2(0f, 0.5f);
            subtitleText.rectTransform.anchoredPosition = new Vector2(-114f, -26f);
            subtitleText.rectTransform.sizeDelta = new Vector2(540f, 32f);
            subtitleText.outlineWidth = 0.18f;
            subtitleText.outlineColor = new Color32(8, 12, 20, 255);
            subtitleText.raycastTarget = false;

            rootObject.SetActive(false);
        }

        private void OnDestroy()
        {
            activeSeq?.Kill();
            if (overlayCanvas != null)
            {
                if (Application.isPlaying) Destroy(overlayCanvas.gameObject);
                else DestroyImmediate(overlayCanvas.gameObject);
                overlayCanvas = null;
            }
        }
    }
}
