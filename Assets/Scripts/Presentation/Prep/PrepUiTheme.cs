using FE.Core.Config;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// Shared Fortune's Weave-inspired ink-teal & antique-gold theme + UI builder helpers
    /// for all Prep Screen panels.
    /// </summary>
    public static class PrepUiTheme
    {
        public static readonly Color InkBackdrop = new Color(0.03f, 0.06f, 0.10f, 0.62f);
        public static readonly Color InkBgDark = new Color(0.05f, 0.09f, 0.14f, 0.94f);
        public static readonly Color InkBgPanel = new Color(0.07f, 0.12f, 0.19f, 0.91f);
        public static readonly Color InkBgRow = new Color(0.10f, 0.16f, 0.24f, 0.89f);
        public static readonly Color InkBgRowSelected = new Color(0.16f, 0.26f, 0.39f, 0.96f);
        public static readonly Color InkBgRowInvalid = new Color(0.32f, 0.10f, 0.12f, 0.93f);
        public static readonly Color InkBgCardFace = new Color(0.08f, 0.13f, 0.20f, 0.97f);
        public static readonly Color InkBgCardLocked = new Color(0.06f, 0.08f, 0.11f, 0.90f);

        public static readonly Color GoldBorder = new Color(0.78f, 0.66f, 0.42f, 0.96f);
        public static readonly Color GoldBright = new Color(0.96f, 0.84f, 0.48f, 1f);
        public static readonly Color GoldDim = new Color(0.45f, 0.39f, 0.26f, 0.85f);

        public static readonly Color TextPrimary = new Color(0.96f, 0.95f, 0.91f, 1f);
        public static readonly Color TextSecondary = new Color(0.74f, 0.78f, 0.84f, 1f);
        public static readonly Color TextMuted = new Color(0.52f, 0.56f, 0.62f, 1f);
        public static readonly Color ErrorRed = new Color(0.95f, 0.36f, 0.36f, 1f);
        public static readonly Color SuccessGreen = new Color(0.36f, 0.84f, 0.54f, 1f);
        public static readonly Color CyanGlow = new Color(0.36f, 0.78f, 0.98f, 1f);

        private static Sprite cachedFramedSprite;
        private static Sprite cachedDiamondSprite;
        private static Sprite cachedDotSprite;

        public static Color GetCardColorAccent(CardColorCfg color)
        {
            switch (color)
            {
                case CardColorCfg.Red: return new Color(0.88f, 0.29f, 0.28f, 1f);
                case CardColorCfg.Blue: return new Color(0.28f, 0.60f, 0.95f, 1f);
                case CardColorCfg.Green: return new Color(0.26f, 0.76f, 0.44f, 1f);
                case CardColorCfg.Purple: return new Color(0.66f, 0.38f, 0.92f, 1f);
                case CardColorCfg.Yellow: return new Color(0.92f, 0.76f, 0.26f, 1f);
                default: return new Color(0.60f, 0.64f, 0.70f, 1f);
            }
        }

        public static string GetCardColorShortName(CardColorCfg color)
        {
            switch (color)
            {
                case CardColorCfg.Red: return "红烈锋";
                case CardColorCfg.Blue: return "蓝坚盾";
                case CardColorCfg.Green: return "绿游影";
                case CardColorCfg.Purple: return "紫秘术";
                case CardColorCfg.Yellow: return "黄运筹";
                default: return "中立";
            }
        }

        public static string GetCastModeShortName(CardCastModeCfg mode)
        {
            switch (mode)
            {
                case CardCastModeCfg.CommanderTactic: return "指挥官战术";
                case CardCastModeCfg.UnitSkill: return "单位技";
                case CardCastModeCfg.FieldConstruct: return "战地设施";
                default: return mode.ToString();
            }
        }

        public static string GetWeaponReqShortName(CardWeaponReq req)
        {
            switch (req)
            {
                case CardWeaponReq.Sword: return "剑";
                case CardWeaponReq.Lance: return "枪";
                case CardWeaponReq.Axe: return "斧";
                case CardWeaponReq.Bow: return "弓";
                case CardWeaponReq.Tome: return "魔导书";
                case CardWeaponReq.Crossbow: return "弩·机括";
                case CardWeaponReq.Melee: return "近战";
                case CardWeaponReq.Physical: return "物理";
                default: return string.Empty;
            }
        }

        public static Sprite GetFramedSprite()
        {
            if (cachedFramedSprite != null)
            {
                return cachedFramedSprite;
            }

            const int size = 16;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "PrepInkGoldFrame",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point
            };

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool border = x == 0 || y == 0 || x == size - 1 || y == size - 1;
                    tex.SetPixel(x, y, border ? Color.white : new Color(1f, 1f, 1f, 1f));
                }
            }

            tex.Apply();
            cachedFramedSprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(2f, 2f, 2f, 2f));
            return cachedFramedSprite;
        }

        public static Sprite GetDiamondSprite()
        {
            if (cachedDiamondSprite != null)
            {
                return cachedDiamondSprite;
            }

            const int size = 24;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "PrepXpDiamond",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = (Mathf.Abs(x - half) + Mathf.Abs(y - half)) / half;
                    float alpha = Mathf.Clamp01((0.92f - d) * 8f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            tex.Apply();
            cachedDiamondSprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f);
            return cachedDiamondSprite;
        }

        public static Sprite GetDotSprite()
        {
            if (cachedDotSprite != null)
            {
                return cachedDotSprite;
            }

            const int size = 20;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "PrepPagerDot",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), new Vector2(half, half)) / half;
                    float alpha = Mathf.Clamp01((0.88f - dist) * 8f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            tex.Apply();
            cachedDotSprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f);
            return cachedDotSprite;
        }

        public static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        public static void Stretch(RectTransform rect, float padL = 0f, float padB = 0f, float padR = 0f, float padT = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(padL, padB);
            rect.offsetMax = new Vector2(-padR, -padT);
        }

        public static Image CreatePanel(string name, Transform parent, Color fill, Color? borderColor = null)
        {
            RectTransform rect = CreateRect(name, parent);
            Image bg = rect.gameObject.AddComponent<Image>();
            bg.color = fill;

            if (borderColor.HasValue)
            {
                Outline outline = rect.gameObject.AddComponent<Outline>();
                outline.effectColor = borderColor.Value;
                outline.effectDistance = new Vector2(1.5f, -1.5f);
            }

            return bg;
        }

        public static Image CreateHairlinePanel(
            string name,
            Transform parent,
            Color fill,
            Color borderColor,
            float thickness = 1.5f)
        {
            return CreateHairlinePanel(name, parent, fill, borderColor, thickness, out _);
        }

        public static Image CreateHairlinePanel(
            string name,
            Transform parent,
            Color fill,
            Color borderColor,
            float thickness,
            out Image[] borderLines)
        {
            RectTransform rect = CreateRect(name, parent);
            Image bg = rect.gameObject.AddComponent<Image>();
            bg.sprite = BattleHudIconCatalog.GetSolidWhiteSprite();
            bg.color = fill;

            borderLines = new Image[4];
            borderLines[0] = CreateEdgeLine("BorderTop", rect, borderColor, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, thickness));
            borderLines[1] = CreateEdgeLine("BorderBottom", rect, borderColor, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, thickness));
            borderLines[2] = CreateEdgeLine("BorderLeft", rect, borderColor, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(thickness, 0f));
            borderLines[3] = CreateEdgeLine("BorderRight", rect, borderColor, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(thickness, 0f));
            return bg;
        }

        private static Image CreateEdgeLine(
            string name,
            Transform parent,
            Color color,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 sizeDelta)
        {
            RectTransform lineRect = CreateRect(name, parent);
            lineRect.anchorMin = anchorMin;
            lineRect.anchorMax = anchorMax;
            lineRect.pivot = pivot;
            lineRect.anchoredPosition = Vector2.zero;
            lineRect.sizeDelta = sizeDelta;
            Image img = lineRect.gameObject.AddComponent<Image>();
            img.sprite = BattleHudIconCatalog.GetSolidWhiteSprite();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static Image CreateDivider(string name, Transform parent, Color color, float height = 1.5f)
        {
            RectTransform rect = CreateRect(name, parent);
            rect.sizeDelta = new Vector2(0f, height);
            Image img = rect.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static TMP_Text CreateText(
            string name,
            Transform parent,
            string content,
            float fontSize,
            Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.Left,
            FontStyles style = FontStyles.Normal,
            bool enableWordWrap = false)
        {
            RectTransform rect = CreateRect(name, parent);
            TextMeshProUGUI tmp = rect.gameObject.AddComponent<TextMeshProUGUI>();
            TMP_FontAsset font = BattleHudIconCatalog.ResolveSafeFont();
            if (font != null)
            {
                tmp.font = font;
            }

            tmp.text = content ?? string.Empty;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.fontStyle = style;
            tmp.enableWordWrapping = enableWordWrap;
            tmp.overflowMode = enableWordWrap ? TextOverflowModes.Truncate : TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            return tmp;
        }

        public static Button CreateButton(
            string name,
            Transform parent,
            string label,
            float fontSize,
            Color bgColor,
            Color textColor,
            Color? borderColor = null,
            TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            Image bg = CreatePanel(name, parent, bgColor, borderColor);
            Button btn = bg.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;

            ColorBlock colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.18f, 1.14f, 1.05f, 1f);
            colors.pressedColor = new Color(0.84f, 0.80f, 0.72f, 1f);
            colors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.55f);
            btn.colors = colors;

            if (label != null)
            {
                TMP_Text tmp = CreateText("Label", bg.transform, label, fontSize, textColor, alignment, FontStyles.Bold);
                Stretch(tmp.rectTransform, 8f, 2f, 8f, 2f);
            }

            return btn;
        }

        public static Canvas CreateOverlayCanvas(string name, int sortingOrder)
        {
            var go = new GameObject(
                name,
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            Canvas canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;

            CanvasScaler scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }
    }
}
