using System.Collections.Generic;
using FE.Core;
using FE.Core.Config;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// Fortune's Weave-inspired ink-wash terrain badge anchored to the top-left HUD.
    /// Appears directly beneath UnitInfoView when a unit stands on the hovered tile,
    /// or snaps up into the top-left corner when hovering an empty/unoccupied tile.
    /// </summary>
    public class TerrainInfoView : MonoBehaviour
    {
        private const float PanelWidth = 372f;
        private const float TopMarginY = 18f;
        private const float LeftMarginX = 18f;
        private const float UnitGapY = 10f;

        private static Sprite cachedInkSprite;
        private static Sprite cachedLineSprite;
        private static Sprite cachedBubbleSprite;
        private static Sprite cachedPointerSprite;

        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private RectTransform rootRect;
        [SerializeField] private RectTransform passiveSlotRoot;
        [SerializeField] private TMP_Text avoidValueText;
        [SerializeField] private TMP_Text secondaryBonusText;
        [SerializeField] private TMP_Text terrainNameText;
        [SerializeField] private TMP_Text restrictionText;

        private GameObject bonusPillObject;
        private GameObject restrictionObject;
        private readonly List<GameObject> auraBadgePool = new List<GameObject>();
        private bool isBuilt;

        public bool IsVisible { get; private set; }
        public RectTransform RootRect => rootRect != null ? rootRect : (transform as RectTransform);
        public TMP_Text AvoidText => avoidValueText;
        public TMP_Text BonusText => secondaryBonusText;
        public TMP_Text TerrainNameText => terrainNameText;
        public TMP_Text RestrictionText => restrictionText;
        public int ActiveAuraBadgeCount { get; private set; }
        public string AuraSummaryText { get; private set; } = string.Empty;

        private void Awake()
        {
            EnsureBuilt();
            Hide();
        }

        internal static string MarkerTitle(string title, Color color) =>
            $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{title}</color>";

        internal static readonly string EnemyEscapeDescription =
            MarkerTitle("← 敌方逃跑点", BattleMapMarkerView.EnemyExitColor) +
            "\n携带赃物的敌方盗贼抵达此格后将撤离战场，其携带战利品永久丢失。";
        private UnityEngine.UI.Image markerPanel;
        private TMP_Text markerText;

        public void Show(
            TerrainProfile terrain,
            bool hasUnitAbove,
            RectTransform unitInfoPanelRect,
            TileOverlayInstance? overlay = null,
            IReadOnlyList<TileAuraEntry> tileAuras = null, string marker = null)
        {
            if (terrain == null)
            {
                Hide();
                return;
            }

            EnsureBuilt();
            UpdatePosition(hasUnitAbove, unitInfoPanelRect);
            ApplyTerrainContent(terrain, overlay);
            if (markerPanel == null)
            {
                markerPanel = PrepUiTheme.CreatePanel("MapMarker", rootRect, PrepUiTheme.InkBgDark, PrepUiTheme.GoldDim);
                markerPanel.raycastTarget = false;
                markerText = BattleDialogueOverlayView.Label(markerPanel.transform, "", 18, PrepUiTheme.GoldBright,
                    0, 0, PanelWidth - 34, 34);
                markerText.richText = true;
            }
            markerPanel.gameObject.SetActive(!string.IsNullOrEmpty(marker));
            markerText.text = marker;
            float height = 36;
            if (!string.IsNullOrEmpty(marker) && marker.Contains("\n"))
                height = Mathf.Max(height, Mathf.Ceil(markerText.GetPreferredValues(marker, PanelWidth - 50, Mathf.Infinity).y) + 16);
            markerText.rectTransform.sizeDelta = new Vector2(PanelWidth - 46, height - 8);
            float top = restrictionObject != null && restrictionObject.activeSelf ? -157 : -119;
            BattleDialogueOverlayView.Place(markerPanel.transform, 0, top - height * .5f, PanelWidth - 28, height, .5f, 1);
            ApplyTileAuras(tileAuras);
            SetVisible(true);
        }

        public void Hide()
        {
            EnsureBuilt();
            ActiveAuraBadgeCount = 0;
            AuraSummaryText = string.Empty;
            if (passiveSlotRoot != null)
            {
                passiveSlotRoot.gameObject.SetActive(false);
            }
            SetVisible(false);
        }

        internal void UpdatePosition(bool hasUnitAbove, RectTransform unitInfoPanelRect)
        {
            if (rootRect == null)
            {
                return;
            }

            rootRect.anchorMin = new Vector2(0f, 1f);
            rootRect.anchorMax = new Vector2(0f, 1f);
            rootRect.pivot = new Vector2(0f, 1f);

            if (hasUnitAbove && unitInfoPanelRect != null)
            {
                float panelHeight = unitInfoPanelRect.rect.height > 1f
                    ? unitInfoPanelRect.rect.height
                    : unitInfoPanelRect.sizeDelta.y;
                float topY = unitInfoPanelRect.anchoredPosition.y - panelHeight - UnitGapY;
                float leftX = Mathf.Max(LeftMarginX, unitInfoPanelRect.anchoredPosition.x + 12f);
                rootRect.anchoredPosition = new Vector2(leftX, topY);
            }
            else
            {
                rootRect.anchoredPosition = new Vector2(LeftMarginX, -TopMarginY);
            }
        }

        private void ApplyTerrainContent(
            TerrainProfile terrain,
            TileOverlayInstance? overlay = null)
        {
            if (avoidValueText != null)
            {
                if (terrain.PhysicalAvoidBonus != terrain.MagicalAvoidBonus)
                {
                    avoidValueText.fontSize = 18.5f;
                    avoidValueText.text =
                        $"物+{terrain.PhysicalAvoidBonus}% 魔+{terrain.MagicalAvoidBonus}%";
                }
                else
                {
                    avoidValueText.fontSize = 27f;
                    avoidValueText.text = terrain.AvoidBonus > 0
                        ? $"+{terrain.AvoidBonus}%"
                        : "0%";
                }
            }

            string bonusSummary = BuildSecondaryBonusText(terrain);
            if (bonusPillObject != null)
            {
                bonusPillObject.SetActive(!string.IsNullOrEmpty(bonusSummary));
            }

            if (secondaryBonusText != null)
            {
                secondaryBonusText.text = bonusSummary;
            }

            if (terrainNameText != null)
            {
                terrainNameText.text = terrain.DisplayName;
            }

            string restriction = BuildRestrictionText(terrain, overlay);
            if (restrictionObject != null)
            {
                restrictionObject.SetActive(!string.IsNullOrEmpty(restriction));
            }

            if (restrictionText != null)
            {
                restrictionText.text = restriction;
            }
        }

        private static string BuildSecondaryBonusText(TerrainProfile terrain)
        {
            var parts = new List<string>(2);
            if (terrain.PhyDefBonus > 0 || terrain.MagicDefBonus > 0)
            {
                if (terrain.PhyDefBonus == terrain.MagicDefBonus)
                {
                    parts.Add($"双防 +{terrain.PhyDefBonus}");
                }
                else
                {
                    if (terrain.PhyDefBonus > 0) parts.Add($"物防 +{terrain.PhyDefBonus}");
                    if (terrain.MagicDefBonus > 0) parts.Add($"魔防 +{terrain.MagicDefBonus}");
                }
            }

            if (terrain.PAtkBonus > 0 || terrain.MAtkBonus > 0)
            {
                if (terrain.PAtkBonus == terrain.MAtkBonus)
                {
                    parts.Add($"双攻 +{terrain.PAtkBonus}");
                }
                else
                {
                    if (terrain.PAtkBonus > 0) parts.Add($"物攻 +{terrain.PAtkBonus}");
                    if (terrain.MAtkBonus > 0) parts.Add($"魔攻 +{terrain.MAtkBonus}");
                }
            }

            return parts.Count > 0 ? string.Join("  ", parts) : string.Empty;
        }

        private static string BuildRestrictionText(
            TerrainProfile terrain,
            TileOverlayInstance? overlay = null)
        {
            string trapHint =
                overlay.HasValue &&
                overlay.Value.Type == TileOverlayType.Trap &&
                overlay.Value.OwnerFaction == Faction.Player
                    ? "我方暗置陷阱（踩中禁足2回合·流血20%）"
                    : string.Empty;

            if (!terrain.WalkableByFlying)
            {
                return "不可通行";
            }

            if (!terrain.WalkableByFoot)
            {
                return "不可步行";
            }

            string moveHint = terrain.MovementCost > 1
                ? $"移动消耗 {terrain.MovementCost}"
                : string.Empty;

            if (!string.IsNullOrEmpty(trapHint) && !string.IsNullOrEmpty(moveHint))
            {
                return $"{trapHint} · {moveHint}";
            }

            return !string.IsNullOrEmpty(trapHint) ? trapHint : moveHint;
        }

        private void EnsureBuilt()
        {
            if (isBuilt)
            {
                return;
            }

            isBuilt = true;
            rootRect ??= transform as RectTransform ?? gameObject.AddComponent<RectTransform>();
            canvasGroup ??= GetComponent<CanvasGroup>();
            if (canvasGroup == null)
            {
                canvasGroup = gameObject.AddComponent<CanvasGroup>();
            }

            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;

            if (avoidValueText != null && terrainNameText != null)
            {
                return;
            }

            rootRect.sizeDelta = new Vector2(PanelWidth, 168f);

            // Dynamic container for active ally/enemy passive aura badges covering this tile.
            var passiveGo = new GameObject("PassiveSlotRoot", typeof(RectTransform));
            passiveGo.transform.SetParent(rootRect, false);
            passiveSlotRoot = passiveGo.GetComponent<RectTransform>();
            passiveSlotRoot.anchorMin = new Vector2(0.5f, 1f);
            passiveSlotRoot.anchorMax = new Vector2(0.5f, 1f);
            passiveSlotRoot.pivot = new Vector2(0.5f, 1f);
            passiveSlotRoot.anchoredPosition = new Vector2(0f, -156f);
            passiveSlotRoot.sizeDelta = new Vector2(PanelWidth - 28f, 0f);
            passiveGo.SetActive(false);

            // Upper dark espresso avoid bubble + downward pointer tip.
            GameObject bubbleGo = CreateUiObject("AvoidBubble", rootRect);
            RectTransform bubbleRect = bubbleGo.GetComponent<RectTransform>();
            bubbleRect.anchorMin = new Vector2(0.5f, 1f);
            bubbleRect.anchorMax = new Vector2(0.5f, 1f);
            bubbleRect.pivot = new Vector2(0.5f, 1f);
            bubbleRect.anchoredPosition = new Vector2(0f, -6f);
            bubbleRect.sizeDelta = new Vector2(238f, 44f);
            Image bubbleImage = bubbleGo.AddComponent<Image>();
            bubbleImage.sprite = GetOrCreateBubbleSprite();
            bubbleImage.type = Image.Type.Sliced;
            bubbleImage.color = new Color(0.11f, 0.095f, 0.08f, 0.93f);
            bubbleImage.raycastTarget = false;

            GameObject pointerGo = CreateUiObject("BubblePointer", bubbleRect);
            RectTransform pointerRect = pointerGo.GetComponent<RectTransform>();
            pointerRect.anchorMin = new Vector2(0.5f, 0f);
            pointerRect.anchorMax = new Vector2(0.5f, 0f);
            pointerRect.pivot = new Vector2(0.5f, 1f);
            pointerRect.anchoredPosition = new Vector2(0f, 1f);
            pointerRect.sizeDelta = new Vector2(16f, 9f);
            Image pointerImage = pointerGo.AddComponent<Image>();
            pointerImage.sprite = GetOrCreatePointerSprite();
            pointerImage.color = new Color(0.11f, 0.095f, 0.08f, 0.93f);
            pointerImage.raycastTarget = false;

            TMP_Text avoidLabel = CreateTextObject(
                "AvoidLabel",
                bubbleRect,
                "回避",
                fontSize: 21f,
                alignment: TextAlignmentOptions.MidlineLeft,
                color: new Color(0.86f, 0.83f, 0.76f, 1f));
            avoidLabel.rectTransform.anchorMin = new Vector2(0f, 0f);
            avoidLabel.rectTransform.anchorMax = new Vector2(0.45f, 1f);
            avoidLabel.rectTransform.offsetMin = new Vector2(18f, 0f);
            avoidLabel.rectTransform.offsetMax = Vector2.zero;

            avoidValueText = CreateTextObject(
                "AvoidValue",
                bubbleRect,
                "0%",
                fontSize: 27f,
                alignment: TextAlignmentOptions.MidlineRight,
                color: new Color(0.98f, 0.96f, 0.90f, 1f));
            avoidValueText.fontStyle = FontStyles.Bold;
            avoidValueText.rectTransform.anchorMin = new Vector2(0.35f, 0f);
            avoidValueText.rectTransform.anchorMax = new Vector2(1f, 1f);
            avoidValueText.rectTransform.offsetMin = Vector2.zero;
            avoidValueText.rectTransform.offsetMax = new Vector2(-18f, 0f);

            // Optional secondary terrain bonus badge to the right of the avoid bubble.
            bonusPillObject = CreateUiObject("BonusPill", rootRect);
            RectTransform bonusRect = bonusPillObject.GetComponent<RectTransform>();
            bonusRect.anchorMin = new Vector2(0.5f, 1f);
            bonusRect.anchorMax = new Vector2(0.5f, 1f);
            bonusRect.pivot = new Vector2(0f, 1f);
            bonusRect.anchoredPosition = new Vector2(124f, -10f);
            bonusRect.sizeDelta = new Vector2(114f, 36f);
            Image bonusBg = bonusPillObject.AddComponent<Image>();
            bonusBg.sprite = GetOrCreateBubbleSprite();
            bonusBg.type = Image.Type.Sliced;
            bonusBg.color = new Color(0.14f, 0.16f, 0.12f, 0.90f);
            bonusBg.raycastTarget = false;

            secondaryBonusText = CreateTextObject(
                "BonusValue",
                bonusRect,
                string.Empty,
                fontSize: 18f,
                alignment: TextAlignmentOptions.Center,
                color: new Color(0.92f, 0.89f, 0.72f, 1f));
            StretchRect(secondaryBonusText.rectTransform);
            bonusPillObject.SetActive(false);

            // Ink-wash horizontal banner behind the terrain name.
            GameObject inkGo = CreateUiObject("InkWashBanner", rootRect);
            RectTransform inkRect = inkGo.GetComponent<RectTransform>();
            inkRect.anchorMin = new Vector2(0.5f, 1f);
            inkRect.anchorMax = new Vector2(0.5f, 1f);
            inkRect.pivot = new Vector2(0.5f, 1f);
            inkRect.anchoredPosition = new Vector2(0f, -54f);
            inkRect.sizeDelta = new Vector2(PanelWidth, 64f);
            Image inkImage = inkGo.AddComponent<Image>();
            inkImage.sprite = GetOrCreateInkWashSprite();
            inkImage.color = Color.white;
            inkImage.raycastTarget = false;

            terrainNameText = CreateTextObject(
                "TerrainName",
                inkRect,
                "平地",
                fontSize: 28f,
                alignment: TextAlignmentOptions.Center,
                color: new Color(0.97f, 0.96f, 0.92f, 1f));
            terrainNameText.rectTransform.anchorMin = new Vector2(0f, 0f);
            terrainNameText.rectTransform.anchorMax = new Vector2(1f, 1f);
            terrainNameText.rectTransform.offsetMin = new Vector2(12f, 6f);
            terrainNameText.rectTransform.offsetMax = new Vector2(-12f, -4f);

            // Warm ivory-gold rule directly below the terrain name.
            GameObject ruleGo = CreateUiObject("InkDivider", rootRect);
            RectTransform ruleRect = ruleGo.GetComponent<RectTransform>();
            ruleRect.anchorMin = new Vector2(0.5f, 1f);
            ruleRect.anchorMax = new Vector2(0.5f, 1f);
            ruleRect.pivot = new Vector2(0.5f, 1f);
            ruleRect.anchoredPosition = new Vector2(0f, -110f);
            ruleRect.sizeDelta = new Vector2(PanelWidth - 28f, 2f);
            Image ruleImage = ruleGo.AddComponent<Image>();
            ruleImage.sprite = GetOrCreateFadeLineSprite();
            ruleImage.color = new Color(0.93f, 0.90f, 0.78f, 0.90f);
            ruleImage.raycastTarget = false;

            // Lower restriction / movement-cost indicator with soft ink shadow behind it.
            restrictionObject = CreateUiObject("RestrictionBar", rootRect);
            RectTransform restrictionRect = restrictionObject.GetComponent<RectTransform>();
            restrictionRect.anchorMin = new Vector2(0.5f, 1f);
            restrictionRect.anchorMax = new Vector2(0.5f, 1f);
            restrictionRect.pivot = new Vector2(0.5f, 1f);
            restrictionRect.anchoredPosition = new Vector2(0f, -114f);
            restrictionRect.sizeDelta = new Vector2(260f, 38f);
            Image restrictionInk = restrictionObject.AddComponent<Image>();
            restrictionInk.sprite = GetOrCreateInkWashSprite();
            restrictionInk.color = new Color(1f, 1f, 1f, 0.76f);
            restrictionInk.raycastTarget = false;

            restrictionText = CreateTextObject(
                "RestrictionText",
                restrictionRect,
                string.Empty,
                fontSize: 21f,
                alignment: TextAlignmentOptions.Center,
                color: new Color(0.95f, 0.93f, 0.87f, 1f));
            StretchRect(restrictionText.rectTransform);
            restrictionObject.SetActive(false);
        }

        private void ApplyTileAuras(IReadOnlyList<TileAuraEntry> tileAuras)
        {
            if (passiveSlotRoot == null)
            {
                ActiveAuraBadgeCount = 0;
                AuraSummaryText = string.Empty;
                return;
            }

            int count = tileAuras != null ? tileAuras.Count : 0;
            ActiveAuraBadgeCount = count;

            if (count == 0)
            {
                AuraSummaryText = string.Empty;
                for (int i = 0; i < auraBadgePool.Count; i++)
                {
                    if (auraBadgePool[i] != null)
                    {
                        auraBadgePool[i].SetActive(false);
                    }
                }

                passiveSlotRoot.gameObject.SetActive(false);
                return;
            }

            bool hasRestriction = restrictionObject != null && restrictionObject.activeSelf;
            float startY = hasRestriction ? -156f : -118f;
            if (markerPanel != null && markerPanel.gameObject.activeSelf) startY -= markerPanel.rectTransform.sizeDelta.y + 6;
            passiveSlotRoot.anchoredPosition = new Vector2(0f, startY);

            const float badgeHeight = 26f;
            const float badgeGap = 4f;
            float totalHeight = count * badgeHeight + (count - 1) * badgeGap;
            passiveSlotRoot.sizeDelta = new Vector2(PanelWidth - 28f, totalHeight);

            var summaryParts = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                TileAuraEntry entry = tileAuras[i];
                GameObject badgeGo = GetOrCreateAuraBadge(i);
                badgeGo.SetActive(true);

                RectTransform rect = badgeGo.GetComponent<RectTransform>();
                rect.anchoredPosition = new Vector2(0f, -i * (badgeHeight + badgeGap));
                rect.sizeDelta = new Vector2(PanelWidth - 28f, badgeHeight);

                ResolveAuraVisuals(entry, out string prefix, out Color bgColor, out Color textColor);
                string label = !string.IsNullOrEmpty(entry.ShortTag)
                    ? $"{prefix} {entry.PassiveName} · {entry.ShortTag}"
                    : $"{prefix} {entry.PassiveName}";
                summaryParts.Add(label);

                Image bg = badgeGo.GetComponent<Image>();
                if (bg != null)
                {
                    bg.color = bgColor;
                }

                TMP_Text text = badgeGo.GetComponentInChildren<TMP_Text>(true);
                if (text != null)
                {
                    text.text = label;
                    text.color = textColor;
                }
            }

            for (int i = count; i < auraBadgePool.Count; i++)
            {
                if (auraBadgePool[i] != null)
                {
                    auraBadgePool[i].SetActive(false);
                }
            }

            AuraSummaryText = string.Join(" | ", summaryParts);
            passiveSlotRoot.gameObject.SetActive(true);
        }

        private GameObject GetOrCreateAuraBadge(int index)
        {
            while (auraBadgePool.Count <= index)
            {
                GameObject badgeGo = CreateUiObject("AuraBadge_" + auraBadgePool.Count, passiveSlotRoot);
                RectTransform rect = badgeGo.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0.5f, 1f);
                rect.anchorMax = new Vector2(0.5f, 1f);
                rect.pivot = new Vector2(0.5f, 1f);

                Image bg = badgeGo.AddComponent<Image>();
                bg.sprite = GetOrCreateBubbleSprite();
                bg.type = Image.Type.Sliced;
                bg.raycastTarget = false;

                TMP_Text label = CreateTextObject(
                    "Label",
                    rect,
                    string.Empty,
                    fontSize: 16.5f,
                    alignment: TextAlignmentOptions.Center,
                    color: Color.white);
                label.rectTransform.anchorMin = Vector2.zero;
                label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.offsetMin = new Vector2(10f, 0f);
                label.rectTransform.offsetMax = new Vector2(-10f, 0f);
                label.overflowMode = TextOverflowModes.Ellipsis;

                auraBadgePool.Add(badgeGo);
            }

            return auraBadgePool[index];
        }

        private static void ResolveAuraVisuals(
            TileAuraEntry entry,
            out string prefix,
            out Color bgColor,
            out Color textColor)
        {
            if (entry.Scope == PassiveScope.AuraAll)
            {
                prefix = "[全]";
                bgColor = new Color(0.24f, 0.16f, 0.30f, 0.92f);
                textColor = new Color(0.98f, 0.88f, 0.56f, 1f);
                return;
            }

            if (entry.SourceFaction == Faction.Player)
            {
                prefix = "[友]";
                bgColor = new Color(0.10f, 0.22f, 0.34f, 0.92f);
                textColor = new Color(0.76f, 0.93f, 1.0f, 1f);
                return;
            }

            prefix = "[敌]";
            bgColor = new Color(0.32f, 0.11f, 0.11f, 0.92f);
            textColor = new Color(1.0f, 0.78f, 0.76f, 1f);
        }

        private void SetVisible(bool visible)
        {
            IsVisible = visible;
            if (canvasGroup == null)
            {
                return;
            }

            canvasGroup.alpha = visible ? 1f : 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }

        private static GameObject CreateUiObject(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static TMP_Text CreateTextObject(
            string name,
            Transform parent,
            string text,
            float fontSize,
            TextAlignmentOptions alignment,
            Color color)
        {
            GameObject go = CreateUiObject(name, parent);
            go.AddComponent<CanvasRenderer>();
            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = alignment;
            tmp.color = color;
            tmp.raycastTarget = false;
            tmp.enableWordWrapping = false;
            return tmp;
        }

        private static void StretchRect(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static Sprite GetOrCreateInkWashSprite()
        {
            if (cachedInkSprite != null)
            {
                return cachedInkSprite;
            }

            const int width = 256;
            const int height = 64;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float ny = (y + 0.5f) / height * 2f - 1f;
                for (int x = 0; x < width; x++)
                {
                    float nx = (x + 0.5f) / width * 2f - 1f;
                    float wave = Mathf.Sin(x * 0.14f) * 0.08f + Mathf.Cos(x * 0.31f + y * 0.25f) * 0.06f;
                    float edgeX = Mathf.Clamp01((1f - Mathf.Abs(nx)) / 0.28f);
                    float edgeY = Mathf.Clamp01((1f - Mathf.Abs(ny + wave)) / 0.42f);
                    float brush = Mathf.SmoothStep(0f, 1f, edgeX) * Mathf.SmoothStep(0f, 1f, edgeY);
                    float speck = 0.86f + 0.14f * Mathf.Sin(x * 0.53f + y * 0.71f);
                    float alpha = Mathf.Clamp01(brush * speck * 0.88f);
                    pixels[y * width + x] = new Color(0.03f, 0.03f, 0.035f, alpha);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            cachedInkSprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, width, height),
                new Vector2(0.5f, 0.5f),
                100f);
            return cachedInkSprite;
        }

        private static Sprite GetOrCreateFadeLineSprite()
        {
            if (cachedLineSprite != null)
            {
                return cachedLineSprite;
            }

            const int width = 128;
            var texture = new Texture2D(width, 2, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color[width * 2];
            for (int x = 0; x < width; x++)
            {
                float u = (x + 0.5f) / width;
                float fadeRight = Mathf.Clamp01((1f - u) / 0.22f);
                float fadeLeft = Mathf.Clamp01(u / 0.08f);
                var c = new Color(1f, 1f, 1f, Mathf.Min(fadeLeft, fadeRight));
                pixels[x] = c;
                pixels[width + x] = c;
            }

            texture.SetPixels(pixels);
            texture.Apply();
            cachedLineSprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, width, 2f),
                new Vector2(0.5f, 0.5f),
                100f);
            return cachedLineSprite;
        }

        private static Sprite GetOrCreateBubbleSprite()
        {
            if (cachedBubbleSprite != null)
            {
                return cachedBubbleSprite;
            }

            const int size = 24;
            const float radius = 6f;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - size * 0.5f) - (size * 0.5f - radius));
                    float dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - size * 0.5f) - (size * 0.5f - radius));
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(radius - dist + 0.5f);
                    bool border = dist > radius - 1.5f;
                    pixels[y * size + x] = border
                        ? new Color(0.58f, 0.50f, 0.36f, alpha * 0.9f)
                        : new Color(1f, 1f, 1f, alpha);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            cachedBubbleSprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(8f, 8f, 8f, 8f));
            return cachedBubbleSprite;
        }

        private static Sprite GetOrCreatePointerSprite()
        {
            if (cachedPointerSprite != null)
            {
                return cachedPointerSprite;
            }

            const int width = 16;
            const int height = 10;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                // Triangle pointing down (y=0 bottom, y=height-1 top).
                float halfWidth = (y + 1f) / height * (width * 0.5f);
                for (int x = 0; x < width; x++)
                {
                    float dist = Mathf.Abs(x + 0.5f - width * 0.5f);
                    float alpha = Mathf.Clamp01(halfWidth - dist + 0.5f);
                    pixels[y * width + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            cachedPointerSprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, width, height),
                new Vector2(0.5f, 0.5f),
                100f);
            return cachedPointerSprite;
        }
    }
}
