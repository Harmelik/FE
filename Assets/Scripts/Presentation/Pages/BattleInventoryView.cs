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
    /// Fortune's Weave-styled 5-slot character inventory panel shown from the move action menu.
    /// </summary>
    public sealed class BattleInventoryView : MonoBehaviour
    {
        private const float PanelWidth = 470f;
        private const float PanelHeight = 500f;

        private static Sprite cachedPanelSprite;
        private static Sprite cachedLineSprite;

        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private RectTransform rootRect;

        private TMP_Text titleText;
        private TMP_Text capacityText;
        private Button closeButton;
        private readonly List<SlotRow> slotRows = new();

        private Action<int> onSlotSelected;
        private Action<int> onSlotHovered;
        private Action onSlotUnhovered;
        private Action onClosed;
        private bool isBuilt;

        public bool IsVisible { get; private set; }
        public int SlotCount => slotRows.Count;

        private sealed class SlotRow
        {
            public Button Button;
            public Image Background;
            public TMP_Text TagText;
            public TMP_Text NameText;
            public TMP_Text DetailText;
            public TMP_Text ActionText;
        }

        private sealed class SlotHoverRelay :
            MonoBehaviour,
            IPointerEnterHandler,
            IPointerExitHandler
        {
            private int slotIndex;
            private Action<int> onEnter;
            private Action onExit;

            public void Bind(int index, Action<int> enterCallback, Action exitCallback)
            {
                slotIndex = index;
                onEnter = enterCallback;
                onExit = exitCallback;
            }

            public void OnPointerEnter(PointerEventData eventData)
            {
                onEnter?.Invoke(slotIndex);
            }

            public void OnPointerExit(PointerEventData eventData)
            {
                onExit?.Invoke();
            }
        }

        private void Awake()
        {
            EnsureBuilt();
            Hide();
        }

        public void Show(
            BattleUnit unit,
            Action<int> slotSelectedCallback,
            Action closeCallback,
            Action<int> slotHoverCallback = null,
            Action slotUnhoverCallback = null)
        {
            if (unit == null)
            {
                Hide();
                return;
            }

            EnsureBuilt();
            onSlotSelected = slotSelectedCallback;
            onClosed = closeCallback;
            onSlotHovered = slotHoverCallback;
            onSlotUnhovered = slotUnhoverCallback;

            if (titleText != null)
            {
                titleText.text = $"{unit.DisplayName} · 背包";
            }

            if (capacityText != null)
            {
                capacityText.text = $"{unit.Inventory.Count}/{BattleUnit.MaxInventoryCapacity}";
            }

            RefreshSlots(unit);
            SetVisible(true);
            SelectFirstInteractableControl();
        }

        public void Hide()
        {
            onSlotSelected = null;
            onSlotHovered = null;
            onSlotUnhovered = null;
            onClosed = null;

            if (EventSystem.current != null &&
                EventSystem.current.currentSelectedGameObject != null &&
                EventSystem.current.currentSelectedGameObject.transform.IsChildOf(transform))
            {
                EventSystem.current.SetSelectedGameObject(null);
            }

            SetVisible(false);
        }

        public string GetSlotNameText(int slotIndex)
        {
            return IsValidRowIndex(slotIndex) ? slotRows[slotIndex].NameText.text : string.Empty;
        }

        public string GetSlotDetailText(int slotIndex)
        {
            return IsValidRowIndex(slotIndex) ? slotRows[slotIndex].DetailText.text : string.Empty;
        }

        public string GetSlotActionText(int slotIndex)
        {
            return IsValidRowIndex(slotIndex) ? slotRows[slotIndex].ActionText.text : string.Empty;
        }

        public bool IsSlotInteractable(int slotIndex)
        {
            return IsValidRowIndex(slotIndex) && slotRows[slotIndex].Button.interactable;
        }

        public void SimulateClickSlot(int slotIndex)
        {
            if (IsValidRowIndex(slotIndex) && slotRows[slotIndex].Button.interactable)
            {
                OnSlotClicked(slotIndex);
            }
        }

        public void SimulateClickClose()
        {
            OnCloseClicked();
        }

        private void RefreshSlots(BattleUnit unit)
        {
            IReadOnlyList<InventoryItemEntry> entries = unit.Inventory;
            for (int i = 0; i < slotRows.Count; i++)
            {
                SlotRow row = slotRows[i];
                if (i >= entries.Count)
                {
                    row.TagText.text = "空";
                    row.TagText.color = new Color(0.54f, 0.52f, 0.46f, 0.85f);
                    row.NameText.text = "—";
                    row.NameText.color = new Color(0.58f, 0.56f, 0.50f, 0.80f);
                    row.DetailText.text = string.Empty;
                    row.ActionText.text = string.Empty;
                    row.Background.color = new Color(0.09f, 0.08f, 0.07f, 0.65f);
                    row.Button.interactable = false;
                    continue;
                }

                InventoryItemEntry item = entries[i];
                if (item.Kind == BattleItemKind.Weapon && item.Weapon != null)
                {
                    WeaponProfile weapon = item.Weapon;
                    bool isEquipped = i == unit.EquippedWeaponIndex;
                    bool canEquip = unit.CanEquipInventorySlot(i);

                    row.TagText.text = isEquipped ? "装备中" : "武器";
                    row.TagText.color = isEquipped
                        ? new Color(0.98f, 0.82f, 0.36f, 1f)
                        : new Color(0.84f, 0.82f, 0.74f, 1f);
                    row.NameText.text = weapon.DisplayName;
                    row.NameText.color = new Color(0.98f, 0.96f, 0.90f, 1f);
                    string rangeText = weapon.MinRange == weapon.MaxRange
                        ? $"{weapon.MinRange}"
                        : $"{weapon.MinRange}-{weapon.MaxRange}";
                    row.DetailText.text =
                        $"威{weapon.Might}  命{weapon.Hit}  暴{weapon.Crit}  程{rangeText}";

                    if (isEquipped)
                    {
                        row.ActionText.text = "已装备";
                        row.ActionText.color = new Color(0.98f, 0.82f, 0.36f, 1f);
                        row.Background.color = new Color(0.24f, 0.19f, 0.10f, 0.94f);
                        row.Button.interactable = false;
                    }
                    else if (canEquip)
                    {
                        row.ActionText.text = "装备";
                        row.ActionText.color = new Color(0.94f, 0.90f, 0.78f, 1f);
                        row.Background.color = new Color(0.14f, 0.12f, 0.10f, 0.92f);
                        row.Button.interactable = true;
                    }
                    else
                    {
                        row.ActionText.text = "不可装备";
                        row.ActionText.color = new Color(0.75f, 0.45f, 0.42f, 0.9f);
                        row.Background.color = new Color(0.11f, 0.09f, 0.09f, 0.85f);
                        row.Button.interactable = false;
                    }
                }
                else if (item.Kind == BattleItemKind.Consumable && item.Consumable != null)
                {
                    ConsumableProfile consumable = item.Consumable;
                    bool canUse = unit.CanUseConsumableSlot(i);

                    row.TagText.text = "道具";
                    row.TagText.color = new Color(0.46f, 0.90f, 0.62f, 1f);
                    row.NameText.text = consumable.DisplayName;
                    row.NameText.color = new Color(0.98f, 0.96f, 0.90f, 1f);
                    row.DetailText.text =
                        $"回复 +{consumable.Power} HP   剩余 {item.RemainingUses}/{consumable.MaxUses}";
                    row.ActionText.text = canUse ? "使用" : "HP已满";
                    row.ActionText.color = canUse
                        ? new Color(0.46f, 0.95f, 0.62f, 1f)
                        : new Color(0.60f, 0.60f, 0.56f, 0.85f);
                    row.Background.color = canUse
                        ? new Color(0.12f, 0.16f, 0.13f, 0.92f)
                        : new Color(0.11f, 0.10f, 0.09f, 0.85f);
                    row.Button.interactable = canUse;
                }
            }
        }

        private void EnsureBuilt()
        {
            if (isBuilt)
            {
                return;
            }

            isBuilt = true;
            rootRect ??= transform as RectTransform;
            canvasGroup ??= GetComponent<CanvasGroup>();
            if (canvasGroup == null)
            {
                canvasGroup = gameObject.AddComponent<CanvasGroup>();
            }

            rootRect.anchorMin = new Vector2(1f, 0.5f);
            rootRect.anchorMax = new Vector2(1f, 0.5f);
            rootRect.pivot = new Vector2(1f, 0.5f);
            rootRect.anchoredPosition = new Vector2(-40f, 0f);
            rootRect.sizeDelta = new Vector2(PanelWidth, PanelHeight);

            if (slotRows.Count > 0)
            {
                return;
            }

            Image frameBg = gameObject.GetComponent<Image>();
            if (frameBg == null)
            {
                frameBg = gameObject.AddComponent<Image>();
            }

            frameBg.sprite = GetOrCreatePanelSprite();
            frameBg.type = Image.Type.Sliced;
            frameBg.color = new Color(0.08f, 0.07f, 0.06f, 0.95f);

            // Header bar
            GameObject headerGo = CreateUiObject("Header", rootRect);
            RectTransform headerRect = headerGo.GetComponent<RectTransform>();
            headerRect.anchorMin = new Vector2(0f, 1f);
            headerRect.anchorMax = new Vector2(1f, 1f);
            headerRect.pivot = new Vector2(0.5f, 1f);
            headerRect.anchoredPosition = new Vector2(0f, -14f);
            headerRect.sizeDelta = new Vector2(-36f, 40f);

            titleText = CreateText(
                "Title",
                headerRect,
                "角色 · 背包",
                26f,
                TextAlignmentOptions.MidlineLeft,
                new Color(0.98f, 0.95f, 0.86f, 1f));
            titleText.fontStyle = FontStyles.Bold;
            titleText.rectTransform.anchorMin = new Vector2(0f, 0f);
            titleText.rectTransform.anchorMax = new Vector2(0.75f, 1f);
            titleText.rectTransform.offsetMin = Vector2.zero;
            titleText.rectTransform.offsetMax = Vector2.zero;

            capacityText = CreateText(
                "Capacity",
                headerRect,
                "0/5",
                22f,
                TextAlignmentOptions.MidlineRight,
                new Color(0.90f, 0.82f, 0.56f, 1f));
            capacityText.rectTransform.anchorMin = new Vector2(0.75f, 0f);
            capacityText.rectTransform.anchorMax = new Vector2(1f, 1f);
            capacityText.rectTransform.offsetMin = Vector2.zero;
            capacityText.rectTransform.offsetMax = Vector2.zero;

            // Ivory-gold divider rule
            GameObject dividerGo = CreateUiObject("Divider", rootRect);
            RectTransform dividerRect = dividerGo.GetComponent<RectTransform>();
            dividerRect.anchorMin = new Vector2(0.5f, 1f);
            dividerRect.anchorMax = new Vector2(0.5f, 1f);
            dividerRect.pivot = new Vector2(0.5f, 1f);
            dividerRect.anchoredPosition = new Vector2(0f, -60f);
            dividerRect.sizeDelta = new Vector2(PanelWidth - 36f, 2f);
            Image dividerImg = dividerGo.AddComponent<Image>();
            dividerImg.sprite = GetOrCreateFadeLineSprite();
            dividerImg.color = new Color(0.93f, 0.88f, 0.72f, 0.85f);
            dividerImg.raycastTarget = false;

            // 5 fixed slot rows
            for (int i = 0; i < BattleUnit.MaxInventoryCapacity; i++)
            {
                slotRows.Add(CreateSlotRow(i));
            }

            // Close / Return footer button
            GameObject closeGo = CreateUiObject("CloseButton", rootRect);
            RectTransform closeRect = closeGo.GetComponent<RectTransform>();
            closeRect.anchorMin = new Vector2(0.5f, 0f);
            closeRect.anchorMax = new Vector2(0.5f, 0f);
            closeRect.pivot = new Vector2(0.5f, 0f);
            closeRect.anchoredPosition = new Vector2(0f, 16f);
            closeRect.sizeDelta = new Vector2(PanelWidth - 36f, 44f);

            Image closeBg = closeGo.AddComponent<Image>();
            closeBg.sprite = GetOrCreatePanelSprite();
            closeBg.type = Image.Type.Sliced;
            closeBg.color = new Color(0.16f, 0.14f, 0.11f, 0.94f);

            closeButton = closeGo.AddComponent<Button>();
            closeButton.targetGraphic = closeBg;
            closeButton.onClick.AddListener(OnCloseClicked);

            TMP_Text closeLabel = CreateText(
                "Label",
                closeRect,
                "返回 (右键 / Esc)",
                20f,
                TextAlignmentOptions.Center,
                new Color(0.95f, 0.92f, 0.84f, 1f));
            StretchRect(closeLabel.rectTransform);
        }

        private SlotRow CreateSlotRow(int index)
        {
            const float firstTopY = -74f;
            const float rowHeight = 68f;
            const float rowGap = 6f;

            GameObject rowGo = CreateUiObject($"Slot_{index}", rootRect);
            RectTransform rowRect = rowGo.GetComponent<RectTransform>();
            rowRect.anchorMin = new Vector2(0.5f, 1f);
            rowRect.anchorMax = new Vector2(0.5f, 1f);
            rowRect.pivot = new Vector2(0.5f, 1f);
            rowRect.anchoredPosition = new Vector2(0f, firstTopY - index * (rowHeight + rowGap));
            rowRect.sizeDelta = new Vector2(PanelWidth - 36f, rowHeight);

            Image bg = rowGo.AddComponent<Image>();
            bg.sprite = GetOrCreatePanelSprite();
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.14f, 0.12f, 0.10f, 0.92f);

            Button button = rowGo.AddComponent<Button>();
            button.targetGraphic = bg;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(1.18f, 1.15f, 1.08f, 1f);
            colors.pressedColor = new Color(0.86f, 0.84f, 0.80f, 1f);
            colors.disabledColor = new Color(0.75f, 0.75f, 0.75f, 0.82f);
            button.colors = colors;

            int capturedIndex = index;
            button.onClick.AddListener(() => OnSlotClicked(capturedIndex));

            SlotHoverRelay hoverRelay = rowGo.AddComponent<SlotHoverRelay>();
            hoverRelay.Bind(
                capturedIndex,
                idx => onSlotHovered?.Invoke(idx),
                () => onSlotUnhovered?.Invoke());

            TMP_Text tagText = CreateText(
                "Tag",
                rowRect,
                "武器",
                16f,
                TextAlignmentOptions.MidlineLeft,
                new Color(0.84f, 0.82f, 0.74f, 1f));
            tagText.rectTransform.anchorMin = new Vector2(0f, 0f);
            tagText.rectTransform.anchorMax = new Vector2(0f, 1f);
            tagText.rectTransform.pivot = new Vector2(0f, 0.5f);
            tagText.rectTransform.anchoredPosition = new Vector2(14f, 0f);
            tagText.rectTransform.sizeDelta = new Vector2(68f, 0f);

            TMP_Text nameText = CreateText(
                "Name",
                rowRect,
                "铁剑",
                22f,
                TextAlignmentOptions.BottomLeft,
                new Color(0.98f, 0.96f, 0.90f, 1f));
            nameText.fontStyle = FontStyles.Bold;
            nameText.rectTransform.anchorMin = new Vector2(0f, 0.48f);
            nameText.rectTransform.anchorMax = new Vector2(0.78f, 1f);
            nameText.rectTransform.offsetMin = new Vector2(88f, 0f);
            nameText.rectTransform.offsetMax = new Vector2(-8f, -6f);

            TMP_Text detailText = CreateText(
                "Detail",
                rowRect,
                string.Empty,
                16f,
                TextAlignmentOptions.TopLeft,
                new Color(0.82f, 0.80f, 0.73f, 1f));
            detailText.rectTransform.anchorMin = new Vector2(0f, 0f);
            detailText.rectTransform.anchorMax = new Vector2(0.78f, 0.48f);
            detailText.rectTransform.offsetMin = new Vector2(88f, 6f);
            detailText.rectTransform.offsetMax = new Vector2(-8f, 0f);

            TMP_Text actionText = CreateText(
                "Action",
                rowRect,
                "装备",
                18f,
                TextAlignmentOptions.MidlineRight,
                new Color(0.94f, 0.90f, 0.78f, 1f));
            actionText.fontStyle = FontStyles.Bold;
            actionText.rectTransform.anchorMin = new Vector2(0.76f, 0f);
            actionText.rectTransform.anchorMax = new Vector2(1f, 1f);
            actionText.rectTransform.offsetMin = Vector2.zero;
            actionText.rectTransform.offsetMax = new Vector2(-14f, 0f);

            return new SlotRow
            {
                Button = button,
                Background = bg,
                TagText = tagText,
                NameText = nameText,
                DetailText = detailText,
                ActionText = actionText
            };
        }

        private void OnSlotClicked(int slotIndex)
        {
            onSlotSelected?.Invoke(slotIndex);
        }

        private void OnCloseClicked()
        {
            Action close = onClosed;
            Hide();
            close?.Invoke();
        }

        private void SelectFirstInteractableControl()
        {
            if (EventSystem.current == null)
            {
                return;
            }

            for (int i = 0; i < slotRows.Count; i++)
            {
                if (slotRows[i].Button != null && slotRows[i].Button.interactable)
                {
                    EventSystem.current.SetSelectedGameObject(slotRows[i].Button.gameObject);
                    return;
                }
            }

            if (closeButton != null)
            {
                EventSystem.current.SetSelectedGameObject(closeButton.gameObject);
            }
        }

        private bool IsValidRowIndex(int slotIndex)
        {
            return slotIndex >= 0 && slotIndex < slotRows.Count;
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

        private void OnDestroy()
        {
            if (closeButton != null)
            {
                closeButton.onClick.RemoveListener(OnCloseClicked);
            }

            for (int i = 0; i < slotRows.Count; i++)
            {
                if (slotRows[i].Button != null)
                {
                    slotRows[i].Button.onClick.RemoveAllListeners();
                }
            }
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

        private static void StretchRect(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static Sprite GetOrCreatePanelSprite()
        {
            if (cachedPanelSprite != null)
            {
                return cachedPanelSprite;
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
                        ? new Color(0.64f, 0.55f, 0.36f, alpha * 0.92f)
                        : new Color(1f, 1f, 1f, alpha);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            cachedPanelSprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(8f, 8f, 8f, 8f));
            return cachedPanelSprite;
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
                float fadeRight = Mathf.Clamp01((1f - u) / 0.18f);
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
    }
}
