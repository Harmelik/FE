using System;
using System.Collections.Generic;
using FE.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// Fortune's Weave Figure-4 styled attack weapon selector with live hover stat detail card
    /// and live map attack-range preview callback.
    /// </summary>
    public sealed class BattleAttackWeaponSelectView : MonoBehaviour
    {
        private const float PanelWidth = 440f;
        private const float UpperHeight = 320f;
        private const float DetailHeight = 200f;
        private const float GapY = 12f;

        private static Sprite cachedPanelSprite;
        private static Sprite cachedLineSprite;

        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private RectTransform rootRect;

        private TMP_Text titleText;
        private readonly List<WeaponRow> weaponRows = new List<WeaponRow>();

        private TMP_Text detailNameText;
        private TMP_Text detailTagText;
        private TMP_Text detailAtkLabelText;
        private TMP_Text detailAtkValueText;
        private TMP_Text detailHitValueText;
        private TMP_Text detailCritValueText;
        private TMP_Text detailAsValueText;
        private TMP_Text detailAvoidValueText;
        private TMP_Text detailRangeValueText;

        private BattleUnit boundUnit;
        private TerrainProfile boundTerrain;
        private readonly List<RowEntry> currentEntries = new List<RowEntry>();
        private Action<int> onWeaponSelected;
        private Action<int> onWeaponHovered;
        private Action onCancelRequested;
        private bool isBuilt;

        public bool IsVisible { get; private set; }
        public int WeaponRowCount => currentEntries.Count;
        public int HoveredSlotIndex { get; private set; } = -1;
        public string DetailWeaponNameText => detailNameText != null ? detailNameText.text : string.Empty;
        public string DetailRangeText => detailRangeValueText != null ? detailRangeValueText.text : string.Empty;

        private struct RowEntry
        {
            public int SlotIndex;
            public WeaponProfile Weapon;
            public bool IsEquipped;
            public bool IsReachable;
        }

        private sealed class WeaponRow
        {
            public GameObject Root;
            public Button Button;
            public Image Background;
            public TMP_Text BadgeText;
            public TMP_Text NameText;
            public TMP_Text RangeText;
            public TMP_Text StatusText;
        }

        private sealed class RowInteractionRelay :
            MonoBehaviour,
            IPointerEnterHandler,
            ISelectHandler
        {
            private int rowIndex;
            private Action<int> onHover;

            public void Bind(int index, Action<int> hoverCallback)
            {
                rowIndex = index;
                onHover = hoverCallback;
            }

            public void OnPointerEnter(PointerEventData eventData)
            {
                onHover?.Invoke(rowIndex);
            }

            public void OnSelect(BaseEventData eventData)
            {
                onHover?.Invoke(rowIndex);
            }
        }

        private void Awake()
        {
            EnsureBuilt();
            Hide();
        }

        public void Show(
            BattleUnit unit,
            TerrainProfile terrain,
            IReadOnlyList<int> reachableWeaponSlots,
            Action<int> weaponSelectedCallback,
            Action<int> weaponHoveredCallback,
            Action cancelCallback)
        {
            if (unit == null || reachableWeaponSlots == null || reachableWeaponSlots.Count == 0)
            {
                Hide();
                return;
            }

            EnsureBuilt();
            boundUnit = unit;
            boundTerrain = terrain ?? TerrainCatalog.Get(TerrainType.Plain);
            onWeaponSelected = weaponSelectedCallback;
            onWeaponHovered = weaponHoveredCallback;
            onCancelRequested = cancelCallback;

            BuildSortedEntries(unit, reachableWeaponSlots);
            PopulateRows();

            if (titleText != null)
            {
                titleText.text = $"{unit.DisplayName} · 选择武器";
            }

            SetVisible(true);

            // Highlight first reachable weapon immediately
            if (currentEntries.Count > 0)
            {
                HandleRowHovered(0);
                SelectButtonForNavigation(0);
            }
        }

        public void Hide()
        {
            boundUnit = null;
            boundTerrain = null;
            onWeaponSelected = null;
            onWeaponHovered = null;
            onCancelRequested = null;
            currentEntries.Clear();
            HoveredSlotIndex = -1;

            if (EventSystem.current != null &&
                EventSystem.current.currentSelectedGameObject != null &&
                EventSystem.current.currentSelectedGameObject.transform.IsChildOf(transform))
            {
                EventSystem.current.SetSelectedGameObject(null);
            }

            SetVisible(false);
        }

        public bool IsRowInteractable(int rowIndex)
        {
            return rowIndex >= 0 && rowIndex < weaponRows.Count &&
                   weaponRows[rowIndex].Button != null &&
                   weaponRows[rowIndex].Button.interactable;
        }

        public void SimulateHoverRow(int rowIndex)
        {
            HandleRowHovered(rowIndex);
        }

        public void SimulateClickRow(int rowIndex)
        {
            HandleRowClicked(rowIndex);
        }

        private void BuildSortedEntries(BattleUnit unit, IReadOnlyList<int> reachableWeaponSlots)
        {
            currentEntries.Clear();
            var reachableSet = new HashSet<int>(reachableWeaponSlots);

            // 1. Equipped reachable first
            if (reachableSet.Contains(unit.EquippedWeaponIndex) &&
                unit.CanEquipInventorySlot(unit.EquippedWeaponIndex))
            {
                currentEntries.Add(new RowEntry
                {
                    SlotIndex = unit.EquippedWeaponIndex,
                    Weapon = unit.Inventory[unit.EquippedWeaponIndex].Weapon,
                    IsEquipped = true,
                    IsReachable = true
                });
            }

            // 2. Other reachable weapons
            for (int i = 0; i < unit.Inventory.Count; i++)
            {
                if (i == unit.EquippedWeaponIndex || !reachableSet.Contains(i) || !unit.CanEquipInventorySlot(i))
                {
                    continue;
                }

                currentEntries.Add(new RowEntry
                {
                    SlotIndex = i,
                    Weapon = unit.Inventory[i].Weapon,
                    IsEquipped = false,
                    IsReachable = true
                });
            }

            // 3. Out-of-range equippable weapons (disabled reference rows)
            for (int i = 0; i < unit.Inventory.Count; i++)
            {
                if (reachableSet.Contains(i) || !unit.CanEquipInventorySlot(i))
                {
                    continue;
                }

                currentEntries.Add(new RowEntry
                {
                    SlotIndex = i,
                    Weapon = unit.Inventory[i].Weapon,
                    IsEquipped = i == unit.EquippedWeaponIndex,
                    IsReachable = false
                });
            }
        }

        private void PopulateRows()
        {
            EnsureRowPool(currentEntries.Count);

            for (int i = 0; i < weaponRows.Count; i++)
            {
                WeaponRow row = weaponRows[i];
                if (i >= currentEntries.Count)
                {
                    row.Root.SetActive(false);
                    continue;
                }

                RowEntry entry = currentEntries[i];
                WeaponProfile w = entry.Weapon;
                row.Root.SetActive(true);
                row.Button.interactable = entry.IsReachable;
                row.Button.onClick.RemoveAllListeners();
                int capturedIndex = i;
                row.Button.onClick.AddListener(() => HandleRowClicked(capturedIndex));

                string eqPrefix = entry.IsEquipped ? "[E] " : string.Empty;
                WeaponTriangleColor triColor = WeaponTriangleResolver.GetColor(w.Category);
                row.BadgeText.text = FormatColorTag(triColor);
                row.BadgeText.color = ResolveColorTint(triColor);
                row.NameText.text = eqPrefix + w.DisplayName;
                row.NameText.color = entry.IsReachable
                    ? new Color(0.97f, 0.96f, 0.91f, 1f)
                    : new Color(0.55f, 0.56f, 0.58f, 0.85f);

                row.RangeText.text = FormatRangeText(w);
                row.StatusText.text = entry.IsReachable
                    ? (w.ReversesWeaponTriangle ? "逆转" : string.Empty)
                    : "射程外";
                row.StatusText.color = entry.IsReachable
                    ? new Color(0.98f, 0.82f, 0.36f, 1f)
                    : new Color(0.75f, 0.42f, 0.42f, 0.9f);
            }
        }

        private void HandleRowHovered(int rowIndex)
        {
            if (rowIndex < 0 || rowIndex >= currentEntries.Count || boundUnit == null)
            {
                return;
            }

            RowEntry entry = currentEntries[rowIndex];
            HoveredSlotIndex = entry.SlotIndex;

            for (int i = 0; i < currentEntries.Count; i++)
            {
                if (weaponRows[i].Background != null)
                {
                    bool selected = i == rowIndex;
                    weaponRows[i].Background.color = selected
                        ? new Color(0.32f, 0.27f, 0.14f, 0.95f)
                        : new Color(0.11f, 0.16f, 0.18f, 0.82f);
                }
            }

            UpdateDetailCard(entry.Weapon);
            onWeaponHovered?.Invoke(entry.SlotIndex);
        }

        private void HandleRowClicked(int rowIndex)
        {
            if (rowIndex < 0 || rowIndex >= currentEntries.Count)
            {
                return;
            }

            RowEntry entry = currentEntries[rowIndex];
            if (!entry.IsReachable)
            {
                return;
            }

            onWeaponSelected?.Invoke(entry.SlotIndex);
        }

        private void UpdateDetailCard(WeaponProfile weapon)
        {
            if (weapon == null || boundUnit == null)
            {
                return;
            }

            if (detailNameText != null)
            {
                detailNameText.text = weapon.DisplayName;
            }

            if (detailTagText != null)
            {
                WeaponTriangleColor triColor = WeaponTriangleResolver.GetColor(weapon.Category);
                string dmgKind = weapon.DamageType == DamageType.Magical ? "魔法" : "物理";
                string reaver = weapon.ReversesWeaponTriangle ? " · 克制逆转2×" : string.Empty;
                detailTagText.text = $"{FormatColorTag(triColor)}系 · {dmgKind}{reaver}";
            }

            if (detailAtkLabelText != null)
            {
                detailAtkLabelText.text = weapon.DamageType == DamageType.Magical ? "魔攻" : "物攻";
            }

            if (detailAtkValueText != null)
            {
                detailAtkValueText.text = boundUnit.GetAttackPower(boundTerrain, weapon).ToString();
            }

            if (detailHitValueText != null)
            {
                detailHitValueText.text = boundUnit.GetPanelHit(weapon).ToString();
            }

            if (detailCritValueText != null)
            {
                detailCritValueText.text = boundUnit.GetPanelCrit(weapon).ToString();
            }

            if (detailAsValueText != null)
            {
                detailAsValueText.text = boundUnit.AttackSpeed.ToString();
            }

            if (detailAvoidValueText != null)
            {
                detailAvoidValueText.text = boundUnit.GetPanelAvoid(DamageType.Physical, boundTerrain, weapon).ToString();
            }

            if (detailRangeValueText != null)
            {
                detailRangeValueText.text = FormatRangeText(weapon);
            }
        }

        private void SelectButtonForNavigation(int rowIndex)
        {
            if (EventSystem.current == null ||
                rowIndex < 0 ||
                rowIndex >= weaponRows.Count ||
                weaponRows[rowIndex].Button == null ||
                !weaponRows[rowIndex].Button.interactable)
            {
                return;
            }

            EventSystem.current.SetSelectedGameObject(weaponRows[rowIndex].Button.gameObject);
        }

        private void EnsureRowPool(int neededCount)
        {
            Transform listContainer = rootRect.Find("UpperCard/ListContainer");
            if (listContainer == null)
            {
                return;
            }

            const float rowHeight = 46f;
            const float rowGap = 6f;

            while (weaponRows.Count < neededCount)
            {
                int idx = weaponRows.Count;
                GameObject rowGo = CreateUiObject("WeaponRow_" + idx, listContainer);
                RectTransform rect = rowGo.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(1f, 1f);
                rect.pivot = new Vector2(0.5f, 1f);
                rect.anchoredPosition = new Vector2(0f, -idx * (rowHeight + rowGap));
                rect.sizeDelta = new Vector2(0f, rowHeight);

                Image bg = rowGo.AddComponent<Image>();
                bg.sprite = GetOrCreatePanelSprite();
                bg.type = Image.Type.Sliced;
                bg.color = new Color(0.11f, 0.16f, 0.18f, 0.82f);

                Button btn = rowGo.AddComponent<Button>();
                btn.targetGraphic = bg;

                RowInteractionRelay relay = rowGo.AddComponent<RowInteractionRelay>();
                relay.Bind(idx, HandleRowHovered);

                TMP_Text badge = CreateText("Badge", rect, "红", 16f, TextAlignmentOptions.Center, Color.white);
                badge.rectTransform.anchorMin = new Vector2(0f, 0f);
                badge.rectTransform.anchorMax = new Vector2(0f, 1f);
                badge.rectTransform.pivot = new Vector2(0f, 0.5f);
                badge.rectTransform.anchoredPosition = new Vector2(10f, 0f);
                badge.rectTransform.sizeDelta = new Vector2(36f, 0f);

                TMP_Text name = CreateText("Name", rect, string.Empty, 20f, TextAlignmentOptions.MidlineLeft, Color.white);
                name.rectTransform.anchorMin = new Vector2(0f, 0f);
                name.rectTransform.anchorMax = new Vector2(1f, 1f);
                name.rectTransform.offsetMin = new Vector2(52f, 0f);
                name.rectTransform.offsetMax = new Vector2(-132f, 0f);

                TMP_Text status = CreateText("Status", rect, string.Empty, 15f, TextAlignmentOptions.MidlineRight, Color.yellow);
                status.rectTransform.anchorMin = new Vector2(1f, 0f);
                status.rectTransform.anchorMax = new Vector2(1f, 1f);
                status.rectTransform.pivot = new Vector2(1f, 0.5f);
                status.rectTransform.anchoredPosition = new Vector2(-72f, 0f);
                status.rectTransform.sizeDelta = new Vector2(64f, 0f);

                TMP_Text range = CreateText("Range", rect, "1", 17f, TextAlignmentOptions.MidlineRight, new Color(0.84f, 0.88f, 0.86f, 1f));
                range.rectTransform.anchorMin = new Vector2(1f, 0f);
                range.rectTransform.anchorMax = new Vector2(1f, 1f);
                range.rectTransform.pivot = new Vector2(1f, 0.5f);
                range.rectTransform.anchoredPosition = new Vector2(-14f, 0f);
                range.rectTransform.sizeDelta = new Vector2(56f, 0f);

                weaponRows.Add(new WeaponRow
                {
                    Root = rowGo,
                    Button = btn,
                    Background = bg,
                    BadgeText = badge,
                    NameText = name,
                    RangeText = range,
                    StatusText = status
                });
            }
        }

        private void EnsureBuilt()
        {
            if (isBuilt)
            {
                return;
            }

            isBuilt = true;
            rootRect ??= transform as RectTransform ?? gameObject.AddComponent<RectTransform>();
            canvasGroup ??= GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();

            rootRect.anchorMin = new Vector2(1f, 0.5f);
            rootRect.anchorMax = new Vector2(1f, 0.5f);
            rootRect.pivot = new Vector2(1f, 0.5f);
            rootRect.anchoredPosition = new Vector2(-36f, 18f);
            rootRect.sizeDelta = new Vector2(PanelWidth, UpperHeight + GapY + DetailHeight);

            // Upper Card: Weapon selection list
            GameObject upperCard = CreateUiObject("UpperCard", rootRect);
            RectTransform upperRect = upperCard.GetComponent<RectTransform>();
            upperRect.anchorMin = new Vector2(0f, 1f);
            upperRect.anchorMax = new Vector2(1f, 1f);
            upperRect.pivot = new Vector2(0.5f, 1f);
            upperRect.anchoredPosition = Vector2.zero;
            upperRect.sizeDelta = new Vector2(0f, UpperHeight);
            Image upperBg = upperCard.AddComponent<Image>();
            upperBg.sprite = GetOrCreatePanelSprite();
            upperBg.type = Image.Type.Sliced;
            upperBg.color = new Color(0.07f, 0.11f, 0.13f, 0.94f);

            titleText = CreateText("Title", upperRect, "选择武器", 21f, TextAlignmentOptions.MidlineLeft, new Color(0.95f, 0.88f, 0.66f, 1f));
            titleText.rectTransform.anchorMin = new Vector2(0f, 1f);
            titleText.rectTransform.anchorMax = new Vector2(1f, 1f);
            titleText.rectTransform.pivot = new Vector2(0.5f, 1f);
            titleText.rectTransform.anchoredPosition = new Vector2(0f, -10f);
            titleText.rectTransform.sizeDelta = new Vector2(-32f, 34f);

            CreateDivider("UpperDivider", upperRect, -48f);

            GameObject listGo = CreateUiObject("ListContainer", upperRect);
            RectTransform listRect = listGo.GetComponent<RectTransform>();
            listRect.anchorMin = new Vector2(0f, 0f);
            listRect.anchorMax = new Vector2(1f, 1f);
            listRect.offsetMin = new Vector2(14f, 12f);
            listRect.offsetMax = new Vector2(-14f, -56f);

            // Lower Card: Hovered weapon detail stats (matches Figure 4)
            GameObject lowerCard = CreateUiObject("DetailCard", rootRect);
            RectTransform lowerRect = lowerCard.GetComponent<RectTransform>();
            lowerRect.anchorMin = new Vector2(0f, 0f);
            lowerRect.anchorMax = new Vector2(1f, 0f);
            lowerRect.pivot = new Vector2(0.5f, 0f);
            lowerRect.anchoredPosition = Vector2.zero;
            lowerRect.sizeDelta = new Vector2(0f, DetailHeight);
            Image lowerBg = lowerCard.AddComponent<Image>();
            lowerBg.sprite = GetOrCreatePanelSprite();
            lowerBg.type = Image.Type.Sliced;
            lowerBg.color = new Color(0.07f, 0.11f, 0.13f, 0.94f);

            detailNameText = CreateText("DetailName", lowerRect, string.Empty, 21f, TextAlignmentOptions.MidlineLeft, new Color(0.97f, 0.95f, 0.89f, 1f));
            detailNameText.rectTransform.anchorMin = new Vector2(0f, 1f);
            detailNameText.rectTransform.anchorMax = new Vector2(0.6f, 1f);
            detailNameText.rectTransform.pivot = new Vector2(0f, 1f);
            detailNameText.rectTransform.anchoredPosition = new Vector2(18f, -12f);
            detailNameText.rectTransform.sizeDelta = new Vector2(0f, 32f);

            detailTagText = CreateText("DetailTag", lowerRect, string.Empty, 16f, TextAlignmentOptions.MidlineRight, new Color(0.84f, 0.87f, 0.82f, 1f));
            detailTagText.rectTransform.anchorMin = new Vector2(0.45f, 1f);
            detailTagText.rectTransform.anchorMax = new Vector2(1f, 1f);
            detailTagText.rectTransform.pivot = new Vector2(1f, 1f);
            detailTagText.rectTransform.anchoredPosition = new Vector2(-18f, -12f);
            detailTagText.rectTransform.sizeDelta = new Vector2(0f, 32f);

            CreateDivider("DetailDivider", lowerRect, -50f);

            // 2-column, 3-row combat stat grid matching Figure 4
            CreateStatPair(lowerRect, 0, 0, "物攻", out detailAtkLabelText, out detailAtkValueText);
            CreateStatPair(lowerRect, 0, 1, "攻速", out _, out detailAsValueText);
            CreateStatPair(lowerRect, 1, 0, "命中", out _, out detailHitValueText);
            CreateStatPair(lowerRect, 1, 1, "回避", out _, out detailAvoidValueText);
            CreateStatPair(lowerRect, 2, 0, "必杀", out _, out detailCritValueText);
            CreateStatPair(lowerRect, 2, 1, "射程", out _, out detailRangeValueText);
        }

        private static void CreateStatPair(
            RectTransform parent,
            int row,
            int col,
            string labelText,
            out TMP_Text labelTmp,
            out TMP_Text valueTmp)
        {
            float xStart = col == 0 ? 20f : 230f;
            float yPos = -64f - row * 40f;

            labelTmp = CreateText($"StatLabel_{row}_{col}", parent, labelText, 18f, TextAlignmentOptions.MidlineLeft, new Color(0.76f, 0.79f, 0.74f, 1f));
            labelTmp.rectTransform.anchorMin = new Vector2(0f, 1f);
            labelTmp.rectTransform.anchorMax = new Vector2(0f, 1f);
            labelTmp.rectTransform.pivot = new Vector2(0f, 1f);
            labelTmp.rectTransform.anchoredPosition = new Vector2(xStart, yPos);
            labelTmp.rectTransform.sizeDelta = new Vector2(90f, 32f);

            valueTmp = CreateText($"StatVal_{row}_{col}", parent, "0", 20f, TextAlignmentOptions.MidlineRight, new Color(0.98f, 0.96f, 0.90f, 1f));
            valueTmp.fontStyle = FontStyles.Bold;
            valueTmp.rectTransform.anchorMin = new Vector2(0f, 1f);
            valueTmp.rectTransform.anchorMax = new Vector2(0f, 1f);
            valueTmp.rectTransform.pivot = new Vector2(0f, 1f);
            valueTmp.rectTransform.anchoredPosition = new Vector2(xStart + 92f, yPos);
            valueTmp.rectTransform.sizeDelta = new Vector2(88f, 32f);
        }

        private static void CreateDivider(string name, RectTransform parent, float yPos)
        {
            GameObject divGo = CreateUiObject(name, parent);
            RectTransform divRect = divGo.GetComponent<RectTransform>();
            divRect.anchorMin = new Vector2(0f, 1f);
            divRect.anchorMax = new Vector2(1f, 1f);
            divRect.pivot = new Vector2(0.5f, 1f);
            divRect.anchoredPosition = new Vector2(0f, yPos);
            divRect.sizeDelta = new Vector2(-24f, 2f);
            Image divImg = divGo.AddComponent<Image>();
            divImg.sprite = GetOrCreateLineSprite();
            divImg.color = new Color(0.78f, 0.72f, 0.52f, 0.72f);
            divImg.raycastTarget = false;
        }

        private void SetVisible(bool visible)
        {
            IsVisible = visible;
            if (canvasGroup == null)
            {
                return;
            }

            canvasGroup.alpha = visible ? 1f : 0f;
            canvasGroup.interactable = visible;
            canvasGroup.blocksRaycasts = visible;
        }

        private static string FormatColorTag(WeaponTriangleColor color)
        {
            switch (color)
            {
                case WeaponTriangleColor.Red: return "红";
                case WeaponTriangleColor.Green: return "绿";
                case WeaponTriangleColor.Blue: return "蓝";
                default: return "无";
            }
        }

        private static Color ResolveColorTint(WeaponTriangleColor color)
        {
            switch (color)
            {
                case WeaponTriangleColor.Red: return new Color(1.0f, 0.45f, 0.45f, 1f);
                case WeaponTriangleColor.Green: return new Color(0.48f, 0.94f, 0.56f, 1f);
                case WeaponTriangleColor.Blue: return new Color(0.48f, 0.80f, 1.0f, 1f);
                default: return Color.white;
            }
        }

        private static string FormatRangeText(WeaponProfile weapon)
        {
            return weapon.MinRange == weapon.MaxRange
                ? $"射程 {weapon.MinRange}"
                : $"射程 {weapon.MinRange}-{weapon.MaxRange}";
        }

        private static GameObject CreateUiObject(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static TMP_Text CreateText(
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

        private static Sprite GetOrCreatePanelSprite()
        {
            if (cachedPanelSprite != null)
            {
                return cachedPanelSprite;
            }

            const int size = 16;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool border = x == 0 || y == 0 || x == size - 1 || y == size - 1;
                    tex.SetPixel(x, y, border ? new Color(0.75f, 0.68f, 0.45f, 0.9f) : Color.white);
                }
            }

            tex.Apply();
            cachedPanelSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(2, 2, 2, 2));
            return cachedPanelSprite;
        }

        private static Sprite GetOrCreateLineSprite()
        {
            if (cachedLineSprite != null)
            {
                return cachedLineSprite;
            }

            var tex = new Texture2D(4, 2, TextureFormat.RGBA32, false);
            for (int y = 0; y < 2; y++)
            {
                for (int x = 0; x < 4; x++)
                {
                    tex.SetPixel(x, y, Color.white);
                }
            }

            tex.Apply();
            cachedLineSprite = Sprite.Create(tex, new Rect(0, 0, 4, 2), new Vector2(0.5f, 0.5f));
            return cachedLineSprite;
        }
    }
}
