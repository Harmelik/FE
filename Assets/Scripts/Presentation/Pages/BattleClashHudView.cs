using DG.Tweening;
using FE.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    public enum ClashBeatStyle
    {
        Hidden,
        AllyAttack,
        EnemyCounter,
        FollowUp
    }

    /// <summary>
    /// Route C runtime combat overlay (sortingOrder = 52):
    /// - Top/bottom cinematic letterbox bars with antique gold hairline borders
    /// - Top-center exchange beat pill (我方先攻 / 敌方反击 / 追击 · 连击 ×2 / 敌方已破防)
    /// - Bottom symmetric DD2 / Fire Emblem compact Clash HP bar with delayed white damage trail
    ///   and cyan shield overlay.
    /// Zero scene modifications required.
    /// </summary>
    public sealed class BattleClashHudView : MonoBehaviour
    {
        private sealed class FighterPanelRefs
        {
            public Image RootBg;
            public TMP_Text NameText;
            public TMP_Text WeaponText;
            public TMP_Text HpNumText;
            public RectTransform TrailFill;
            public RectTransform MainFill;
            public RectTransform ShieldFill;
            public TMP_Text StatsText;
            public int MaxHp;
            public int CurHp;
            public Tween TrailTween;
        }

        private const float LetterboxHeight = 86f;
        private static readonly Color AllyAccent = new Color(0.24f, 0.65f, 0.96f, 1f);
        private static readonly Color EnemyAccent = new Color(0.91f, 0.29f, 0.36f, 1f);
        private static readonly Color FollowCyan = new Color(0.42f, 0.88f, 1f, 1f);

        private Canvas overlayCanvas;
        private GameObject rootObject;
        private RectTransform topLetterbox;
        private RectTransform bottomLetterbox;
        private Image beatPillBg;
        private Image[] beatPillBorders;
        private TMP_Text beatPillText;
        private CanvasGroup clashGroup;
        private RectTransform clashRoot;
        private TMP_Text centerBadgeText;
        private FighterPanelRefs leftPanel;
        private FighterPanelRefs rightPanel;

        private Tween topBarTween;
        private Tween bottomBarTween;
        private Tween clashFadeTween;
        private Tween clashMoveTween;
        private bool isBuilt;

        public void ShowClash(
            BattleUnit leftUnit,
            int leftStartHp,
            int leftStartShield,
            int leftDmg,
            int leftHit,
            int leftCrit,
            string leftTriLabel,
            BattleUnit rightUnit,
            int rightStartHp,
            int rightStartShield,
            int rightDmg,
            int rightHit,
            int rightCrit,
            string rightTriLabel,
            string centerBadge,
            bool showLetterbox)
        {
            EnsureBuilt();
            KillTweens();
            rootObject.SetActive(true);

            float enterDur = BattlePresentationSettings.ScaleDuration(0.26f);

            // Letterbox bars
            if (showLetterbox)
            {
                topBarTween = topLetterbox.DOSizeDelta(new Vector2(0f, LetterboxHeight), enterDur).SetEase(Ease.OutCubic).SetUpdate(true);
                bottomBarTween = bottomLetterbox.DOSizeDelta(new Vector2(0f, LetterboxHeight), enterDur).SetEase(Ease.OutCubic).SetUpdate(true);
            }
            else
            {
                topLetterbox.sizeDelta = new Vector2(0f, 0f);
                bottomLetterbox.sizeDelta = new Vector2(0f, 0f);
            }

            // Populate panels
            BindPanel(leftPanel, leftUnit, leftStartHp, leftStartShield, leftDmg, leftHit, leftCrit, leftTriLabel, isRightMirrored: false);
            BindPanel(rightPanel, rightUnit, rightStartHp, rightStartShield, rightDmg, rightHit, rightCrit, rightTriLabel, isRightMirrored: true);

            if (centerBadgeText != null)
            {
                centerBadgeText.text = string.IsNullOrEmpty(centerBadge) ? "×1" : centerBadge;
            }

            clashRoot.anchoredPosition = new Vector2(0f, showLetterbox ? 84f : 34f);
            float targetY = showLetterbox ? 108f : 52f;
            clashGroup.alpha = 0f;
            clashFadeTween = clashGroup.DOFade(1f, enterDur * 0.85f).SetEase(Ease.OutCubic).SetUpdate(true);
            clashMoveTween = clashRoot.DOAnchorPosY(targetY, enterDur).SetEase(Ease.OutCubic).SetUpdate(true);
        }

        public void UpdateFighterVitals(bool isLeft, int newHp, int newShield)
        {
            FighterPanelRefs panel = isLeft ? leftPanel : rightPanel;
            if (panel == null || panel.MaxHp <= 0)
            {
                return;
            }

            int clampedHp = Mathf.Clamp(newHp, 0, panel.MaxHp);
            int clampedShield = Mathf.Max(0, newShield);
            bool tookDamage = clampedHp < panel.CurHp;
            panel.CurHp = clampedHp;

            float hpRatio = Mathf.Clamp01((float)clampedHp / panel.MaxHp);
            float shieldRatio = Mathf.Clamp01((float)clampedShield / panel.MaxHp);

            if (panel.HpNumText != null)
            {
                panel.HpNumText.text = $"{clampedHp}<size=65%><color=#9EB2C6>/{panel.MaxHp}</color></size>";
            }

            SetBarRatio(panel.MainFill, hpRatio, isRightMirrored: !isLeft);
            SetBarRatio(panel.ShieldFill, shieldRatio, isRightMirrored: !isLeft);

            if (panel.TrailFill != null)
            {
                panel.TrailTween?.Kill();
                if (tookDamage)
                {
                    float curRatio = GetBarRatio(panel.TrailFill, isRightMirrored: !isLeft);
                    float delay = BattlePresentationSettings.ScaleDuration(0.16f);
                    float dur = BattlePresentationSettings.ScaleDuration(0.50f);
                    panel.TrailTween = DOTween.To(
                            () => curRatio,
                            v => SetBarRatio(panel.TrailFill, v, isRightMirrored: !isLeft),
                            hpRatio,
                            dur)
                        .SetDelay(delay)
                        .SetEase(Ease.OutCubic)
                        .SetUpdate(true);
                }
                else
                {
                    SetBarRatio(panel.TrailFill, hpRatio, isRightMirrored: !isLeft);
                }
            }

            if (panel.StatsText != null)
            {
                string existing = panel.StatsText.text;
                int idx = existing.IndexOf("盾 ", System.StringComparison.Ordinal);
                if (idx >= 0)
                {
                    panel.StatsText.text = existing.Substring(0, idx) + $"盾 {clampedShield}";
                }
            }
        }

        public void SetBeatLabel(string text, ClashBeatStyle style)
        {
            if (!isBuilt || beatPillBg == null)
            {
                return;
            }

            if (style == ClashBeatStyle.Hidden || string.IsNullOrEmpty(text))
            {
                beatPillBg.gameObject.SetActive(false);
                return;
            }

            beatPillBg.gameObject.SetActive(true);
            beatPillText.text = text;
            switch (style)
            {
                case ClashBeatStyle.EnemyCounter:
                    beatPillBg.color = new Color(0.24f, 0.06f, 0.09f, 0.92f);
                    SetBorderColor(beatPillBorders, EnemyAccent);
                    beatPillText.color = new Color(1f, 0.72f, 0.75f, 1f);
                    break;
                case ClashBeatStyle.FollowUp:
                    beatPillBg.color = new Color(0.05f, 0.16f, 0.24f, 0.92f);
                    SetBorderColor(beatPillBorders, FollowCyan);
                    beatPillText.color = new Color(0.76f, 0.96f, 1f, 1f);
                    break;
                default:
                    beatPillBg.color = new Color(0.05f, 0.09f, 0.15f, 0.90f);
                    SetBorderColor(beatPillBorders, PrepUiTheme.GoldBright);
                    beatPillText.color = PrepUiTheme.GoldBright;
                    break;
            }
        }

        private static void SetBorderColor(Image[] borders, Color color)
        {
            if (borders == null) return;
            for (int i = 0; i < borders.Length; i++)
            {
                if (borders[i] != null) borders[i].color = color;
            }
        }

        public void HideClash()
        {
            if (!isBuilt || rootObject == null || !rootObject.activeSelf)
            {
                return;
            }

            KillTweens();
            SetBeatLabel(string.Empty, ClashBeatStyle.Hidden);
            float dur = BattlePresentationSettings.ScaleDuration(0.22f);
            topBarTween = topLetterbox.DOSizeDelta(new Vector2(0f, 0f), dur).SetEase(Ease.InCubic).SetUpdate(true);
            bottomBarTween = bottomLetterbox.DOSizeDelta(new Vector2(0f, 0f), dur).SetEase(Ease.InCubic).SetUpdate(true);
            clashFadeTween = clashGroup.DOFade(0f, dur).SetEase(Ease.InCubic).SetUpdate(true)
                .OnComplete(() =>
                {
                    if (rootObject != null)
                    {
                        rootObject.SetActive(false);
                    }
                });
        }

        public void HideImmediate()
        {
            KillTweens();
            if (topLetterbox != null) topLetterbox.sizeDelta = Vector2.zero;
            if (bottomLetterbox != null) bottomLetterbox.sizeDelta = Vector2.zero;
            if (clashGroup != null) clashGroup.alpha = 0f;
            if (beatPillBg != null) beatPillBg.gameObject.SetActive(false);
            if (rootObject != null) rootObject.SetActive(false);
        }

        private void BindPanel(
            FighterPanelRefs panel,
            BattleUnit unit,
            int startHp,
            int startShield,
            int dmg,
            int hit,
            int crit,
            string triLabel,
            bool isRightMirrored)
        {
            if (panel == null || unit == null)
            {
                return;
            }

            panel.MaxHp = Mathf.Max(1, unit.BaseStats.MaxHP);
            panel.CurHp = Mathf.Clamp(startHp, 0, panel.MaxHp);
            panel.NameText.text = unit.DisplayName;
            string wpnName = unit.EquippedWeapon != null ? unit.EquippedWeapon.DisplayName : "无武器";
            panel.WeaponText.text = string.IsNullOrEmpty(triLabel) ? wpnName : $"{wpnName} · {triLabel}";
            panel.HpNumText.text = $"{panel.CurHp}<size=65%><color=#9EB2C6>/{panel.MaxHp}</color></size>";

            float hpRatio = Mathf.Clamp01((float)panel.CurHp / panel.MaxHp);
            float shieldRatio = Mathf.Clamp01((float)Mathf.Max(0, startShield) / panel.MaxHp);
            panel.TrailTween?.Kill();
            SetBarRatio(panel.MainFill, hpRatio, isRightMirrored);
            SetBarRatio(panel.TrailFill, hpRatio, isRightMirrored);
            SetBarRatio(panel.ShieldFill, shieldRatio, isRightMirrored);

            string dmgText = dmg >= 0 ? dmg.ToString() : "--";
            string hitText = hit >= 0 ? $"{hit}%" : "--";
            string critText = crit >= 0 ? $"{crit}%" : "--";
            panel.StatsText.text = $"伤害 <color=#FFE18F>{dmgText}</color>    命中 <color=#FFE18F>{hitText}</color>    必杀 <color=#FFE18F>{critText}</color>    盾 {Mathf.Max(0, startShield)}";
        }

        private static void SetBarRatio(RectTransform fill, float ratio, bool isRightMirrored)
        {
            if (fill == null) return;
            float r = Mathf.Clamp01(ratio);
            if (isRightMirrored)
            {
                fill.anchorMin = new Vector2(1f - r, 0f);
                fill.anchorMax = new Vector2(1f, 1f);
            }
            else
            {
                fill.anchorMin = new Vector2(0f, 0f);
                fill.anchorMax = new Vector2(r, 1f);
            }
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;
        }

        private static float GetBarRatio(RectTransform fill, bool isRightMirrored)
        {
            if (fill == null) return 0f;
            return isRightMirrored ? (1f - fill.anchorMin.x) : fill.anchorMax.x;
        }

        private void EnsureBuilt()
        {
            if (isBuilt)
            {
                return;
            }

            isBuilt = true;
            overlayCanvas = PrepUiTheme.CreateOverlayCanvas("BattleClashHudCanvas", sortingOrder: 52);
            RectTransform root = overlayCanvas.transform as RectTransform;

            RectTransform wrap = PrepUiTheme.CreateRect("ClashRoot", root);
            PrepUiTheme.Stretch(wrap);
            rootObject = wrap.gameObject;

            // Top letterbox
            Image topBar = CreateSolidBar("TopLetterbox", wrap, new Color(0.015f, 0.020f, 0.035f, 0.98f), true);
            topLetterbox = topBar.rectTransform;
            topLetterbox.anchorMin = new Vector2(0f, 1f);
            topLetterbox.anchorMax = new Vector2(1f, 1f);
            topLetterbox.pivot = new Vector2(0.5f, 1f);
            topLetterbox.sizeDelta = Vector2.zero;

            // Bottom letterbox
            Image botBar = CreateSolidBar("BottomLetterbox", wrap, new Color(0.015f, 0.020f, 0.035f, 0.98f), false);
            bottomLetterbox = botBar.rectTransform;
            bottomLetterbox.anchorMin = new Vector2(0f, 0f);
            bottomLetterbox.anchorMax = new Vector2(1f, 0f);
            bottomLetterbox.pivot = new Vector2(0.5f, 0f);
            bottomLetterbox.sizeDelta = Vector2.zero;

            // Beat Pill
            beatPillBg = PrepUiTheme.CreateHairlinePanel("BeatPill", wrap, new Color(0.05f, 0.09f, 0.15f, 0.92f), PrepUiTheme.GoldBright, 1.5f, out beatPillBorders);
            beatPillBg.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            beatPillBg.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            beatPillBg.rectTransform.pivot = new Vector2(0.5f, 1f);
            beatPillBg.rectTransform.anchoredPosition = new Vector2(0f, -100f);
            beatPillBg.rectTransform.sizeDelta = new Vector2(280f, 34f);
            beatPillBg.raycastTarget = false;
            beatPillText = PrepUiTheme.CreateText("Txt", beatPillBg.transform, "", 15.5f, PrepUiTheme.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(beatPillText.rectTransform, 8f, 2f, 8f, 2f);
            beatPillText.raycastTarget = false;
            beatPillBg.gameObject.SetActive(false);

            // Bottom Clash HUD container (840px wide)
            clashRoot = PrepUiTheme.CreateRect("ClashBarContainer", wrap);
            clashRoot.anchorMin = new Vector2(0.5f, 0f);
            clashRoot.anchorMax = new Vector2(0.5f, 0f);
            clashRoot.pivot = new Vector2(0.5f, 0f);
            clashRoot.anchoredPosition = new Vector2(0f, 108f);
            clashRoot.sizeDelta = new Vector2(840f, 94f);
            clashGroup = clashRoot.gameObject.AddComponent<CanvasGroup>();
            clashGroup.blocksRaycasts = false;
            clashGroup.interactable = false;

            leftPanel = BuildFighterPanel("LeftPanel", clashRoot, new Vector2(0f, 0f), new Vector2(368f, 94f), AllyAccent, isRightMirrored: false);
            rightPanel = BuildFighterPanel("RightPanel", clashRoot, new Vector2(472f, 0f), new Vector2(368f, 94f), EnemyAccent, isRightMirrored: true);

            // Center VS Emblem
            Image mid = PrepUiTheme.CreateHairlinePanel("CenterVs", clashRoot, new Color(0.04f, 0.06f, 0.10f, 0.96f), PrepUiTheme.GoldBright, 1.5f);
            mid.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            mid.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            mid.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            mid.rectTransform.anchoredPosition = Vector2.zero;
            mid.rectTransform.sizeDelta = new Vector2(84f, 0f);
            mid.raycastTarget = false;

            TMP_Text vsLbl = PrepUiTheme.CreateText("VS", mid.transform, "VS", 12f, PrepUiTheme.TextSecondary, TextAlignmentOptions.Center, FontStyles.Bold);
            vsLbl.rectTransform.anchorMin = new Vector2(0f, 0.56f);
            vsLbl.rectTransform.anchorMax = new Vector2(1f, 0.92f);
            vsLbl.rectTransform.offsetMin = Vector2.zero;
            vsLbl.rectTransform.offsetMax = Vector2.zero;
            vsLbl.raycastTarget = false;

            centerBadgeText = PrepUiTheme.CreateText("Badge", mid.transform, "×1", 22f, PrepUiTheme.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold);
            centerBadgeText.rectTransform.anchorMin = new Vector2(0f, 0.10f);
            centerBadgeText.rectTransform.anchorMax = new Vector2(1f, 0.62f);
            centerBadgeText.rectTransform.offsetMin = Vector2.zero;
            centerBadgeText.rectTransform.offsetMax = Vector2.zero;
            centerBadgeText.raycastTarget = false;

            rootObject.SetActive(false);
        }

        private static Image CreateSolidBar(string name, Transform parent, Color color, bool borderOnBottom)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = BattleHudIconCatalog.GetSolidWhiteSprite();
            img.color = color;
            img.raycastTarget = false;

            Image line = PrepUiTheme.CreateDivider("GoldHairline", go.transform, new Color(0.92f, 0.76f, 0.40f, 0.52f), 1.5f);
            line.rectTransform.anchorMin = new Vector2(0f, borderOnBottom ? 0f : 1f);
            line.rectTransform.anchorMax = new Vector2(1f, borderOnBottom ? 0f : 1f);
            line.rectTransform.pivot = new Vector2(0.5f, borderOnBottom ? 0f : 1f);
            line.rectTransform.anchoredPosition = Vector2.zero;
            line.rectTransform.sizeDelta = new Vector2(0f, 1.5f);
            return img;
        }

        private static FighterPanelRefs BuildFighterPanel(
            string name,
            Transform parent,
            Vector2 bottomLeft,
            Vector2 size,
            Color accent,
            bool isRightMirrored)
        {
            Image bg = PrepUiTheme.CreateHairlinePanel(name, parent, new Color(0.045f, 0.075f, 0.12f, 0.96f), new Color(0.90f, 0.74f, 0.38f, 0.48f), 1.5f);
            bg.rectTransform.anchorMin = Vector2.zero;
            bg.rectTransform.anchorMax = Vector2.zero;
            bg.rectTransform.pivot = Vector2.zero;
            bg.rectTransform.anchoredPosition = bottomLeft;
            bg.rectTransform.sizeDelta = size;
            bg.raycastTarget = false;

            // Colored top accent bar
            var accGo = new GameObject("TopAccent", typeof(RectTransform), typeof(Image));
            accGo.transform.SetParent(bg.transform, false);
            var accImg = accGo.GetComponent<Image>();
            accImg.sprite = BattleHudIconCatalog.GetSolidWhiteSprite();
            accImg.color = accent;
            accImg.raycastTarget = false;
            accImg.rectTransform.anchorMin = new Vector2(0f, 1f);
            accImg.rectTransform.anchorMax = new Vector2(1f, 1f);
            accImg.rectTransform.pivot = new Vector2(0.5f, 1f);
            accImg.rectTransform.sizeDelta = new Vector2(0f, 3f);

            TMP_Text nameTxt = PrepUiTheme.CreateText(
                "Name",
                bg.transform,
                string.Empty,
                16.5f,
                Color.white,
                isRightMirrored ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft,
                FontStyles.Bold);
            nameTxt.rectTransform.anchorMin = new Vector2(isRightMirrored ? 0.42f : 0f, 0.64f);
            nameTxt.rectTransform.anchorMax = new Vector2(isRightMirrored ? 1f : 0.58f, 0.94f);
            nameTxt.rectTransform.offsetMin = new Vector2(14f, 0f);
            nameTxt.rectTransform.offsetMax = new Vector2(-14f, 0f);
            nameTxt.raycastTarget = false;

            TMP_Text wpnTxt = PrepUiTheme.CreateText(
                "Weapon",
                bg.transform,
                string.Empty,
                12.5f,
                isRightMirrored ? new Color(1f, 0.65f, 0.68f, 1f) : new Color(0.58f, 0.84f, 1f, 1f),
                isRightMirrored ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight,
                FontStyles.Bold);
            wpnTxt.rectTransform.anchorMin = new Vector2(isRightMirrored ? 0f : 0.52f, 0.64f);
            wpnTxt.rectTransform.anchorMax = new Vector2(isRightMirrored ? 0.48f : 1f, 0.94f);
            wpnTxt.rectTransform.offsetMin = new Vector2(14f, 0f);
            wpnTxt.rectTransform.offsetMax = new Vector2(-14f, 0f);
            wpnTxt.raycastTarget = false;

            // HP numeral + track row
            TMP_Text hpNum = PrepUiTheme.CreateText(
                "HpNum",
                bg.transform,
                "28/28",
                21f,
                Color.white,
                isRightMirrored ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft,
                FontStyles.Bold);
            hpNum.richText = true;
            hpNum.rectTransform.anchorMin = new Vector2(isRightMirrored ? 1f : 0f, 0.30f);
            hpNum.rectTransform.anchorMax = new Vector2(isRightMirrored ? 1f : 0f, 0.64f);
            hpNum.rectTransform.pivot = new Vector2(isRightMirrored ? 1f : 0f, 0.5f);
            hpNum.rectTransform.anchoredPosition = new Vector2(isRightMirrored ? -14f : 14f, 0f);
            hpNum.rectTransform.sizeDelta = new Vector2(78f, 0f);
            hpNum.raycastTarget = false;

            RectTransform track = PrepUiTheme.CreateRect("HpTrack", bg.transform);
            track.anchorMin = new Vector2(0f, 0.38f);
            track.anchorMax = new Vector2(1f, 0.56f);
            track.offsetMin = new Vector2(isRightMirrored ? 14f : 96f, 0f);
            track.offsetMax = new Vector2(isRightMirrored ? -96f : -14f, 0f);
            Image trackBg = track.gameObject.AddComponent<Image>();
            trackBg.sprite = BattleHudIconCatalog.GetSolidWhiteSprite();
            trackBg.color = new Color(1f, 1f, 1f, 0.14f);
            trackBg.raycastTarget = false;

            RectTransform trailFill = CreateFillBar("TrailFill", track, new Color(1f, 0.96f, 0.84f, 0.90f));
            RectTransform mainFill = CreateFillBar("MainFill", track, accent);
            RectTransform shieldFill = CreateFillBar("ShieldFill", track, new Color(0.42f, 0.90f, 1f, 0.65f));

            TMP_Text statsTxt = PrepUiTheme.CreateText(
                "Stats",
                bg.transform,
                string.Empty,
                12f,
                PrepUiTheme.TextSecondary,
                isRightMirrored ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft);
            statsTxt.richText = true;
            statsTxt.rectTransform.anchorMin = new Vector2(0f, 0.05f);
            statsTxt.rectTransform.anchorMax = new Vector2(1f, 0.30f);
            statsTxt.rectTransform.offsetMin = new Vector2(14f, 0f);
            statsTxt.rectTransform.offsetMax = new Vector2(-14f, 0f);
            statsTxt.raycastTarget = false;

            return new FighterPanelRefs
            {
                RootBg = bg,
                NameText = nameTxt,
                WeaponText = wpnTxt,
                HpNumText = hpNum,
                TrailFill = trailFill,
                MainFill = mainFill,
                ShieldFill = shieldFill,
                StatsText = statsTxt
            };
        }

        private static RectTransform CreateFillBar(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = BattleHudIconCatalog.GetSolidWhiteSprite();
            img.color = color;
            img.raycastTarget = false;
            return img.rectTransform;
        }

        private void KillTweens()
        {
            topBarTween?.Kill();
            bottomBarTween?.Kill();
            clashFadeTween?.Kill();
            clashMoveTween?.Kill();
            leftPanel?.TrailTween?.Kill();
            rightPanel?.TrailTween?.Kill();
        }

        private void OnDestroy()
        {
            KillTweens();
            if (overlayCanvas != null)
            {
                if (Application.isPlaying) Destroy(overlayCanvas.gameObject);
                else DestroyImmediate(overlayCanvas.gameObject);
                overlayCanvas = null;
            }
        }
    }
}
