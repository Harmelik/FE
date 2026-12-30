using System;
using System.Collections.Generic;
using FE.Core;
using FE.Core.Config;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static FE.Presentation.PrepUiTheme;

namespace FE.Presentation
{
    public sealed class PrepShopPanelView : MonoBehaviour
    {
        private static readonly WeaponCategoryCfg[] Categories =
        {
            default, WeaponCategoryCfg.Sword, WeaponCategoryCfg.Lance, WeaponCategoryCfg.Axe,
            WeaponCategoryCfg.Bow, WeaponCategoryCfg.Crossbow, WeaponCategoryCfg.Tome
        };
        private static readonly string[] FilterNames = { "ALL", "剑", "枪", "斧", "弓", "弩", "魔" };
        private static readonly Color Accent = new Color(.40f, .29f, .10f);
        private const string Equipped = "<color=#60DA92>E</color>  ";
        private const string Warehouse = "运输队仓库";

        private PrepSessionState prep;
        private PrepShopSession shop;
        private PrepShopKind kind;
        private PrepShopAction action;
        private Action<int> remember;
        private Action back;
        private CharacterProgressionState unit;
        private string targetName;
        private int target, filter, selected, quantity, maximum, inputFrame;
        private float toastUntil;
        private ShopBuyDestination primary;
        private readonly List<ShopBuyDestination> destinations = new(3);
        internal static bool CancelPressed => Input.GetKeyDown(KeyCode.Escape) ||
            Input.GetKeyDown(KeyCode.JoystickButton1) || Input.GetMouseButtonDown(1);
        private readonly List<ShopEntry> goods = new();
        private readonly Dictionary<Button, TMP_Text> captions = new();
        private readonly List<Button> people = new();
        private readonly List<Row> rows = new();

        private bool Buying => action == PrepShopAction.Buy;
        private bool Weapons => kind == PrepShopKind.Armory;
        private bool Filtering => Weapons && Buying;
        private ShopEntry Current => selected < 0 ? null : goods[selected];
        public int Gold => shop.Gold;
        public bool InventoryChanged { get; private set; }

        private TMP_Text title, guide, toast, switcher, balance, profile, skills, owned, bagTitle;
        private TMP_Text detailTitle, status, description, empty, hint;
        private readonly TMP_Text[] slots = new TMP_Text[BattleUnit.MaxInventoryCapacity];
        private readonly TMP_Text[] stats = new TMP_Text[9];
        private readonly Button[] filters = new Button[Categories.Length];
        private RectTransform filterBar, dialog, tradeCard, stepper, details;
        private Button warehouse, confirm, equip, pack, send, sell;
        private TMP_Text tradeName, money, warning, amount;
        private ScrollRect roster, shelf;
        private Row headings;

        // All panel coordinates are fractions measured from the top left.
        private static void Place(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = new Vector2(x, 1 - y - h);
            rect.anchorMax = new Vector2(x + w, 1 - y);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static RectTransform Box(Transform parent, string name, float x, float y, float w, float h,
            Color fill, Color? border = null)
        {
            var rect = CreatePanel(name, parent, fill, border).rectTransform;
            Place(rect, x, y, w, h);
            return rect;
        }

        private static TMP_Text Label(Transform parent, string value, float x, float y, float w, float h,
            float size = 21, Color? tint = null, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var label = CreateText("Label", parent, value, size, tint ?? TextPrimary, align);
            Place(label.rectTransform, x, y, w, h);
            label.enableAutoSizing = true;
            label.fontSizeMin = 10;
            label.fontSizeMax = size;
            label.overflowMode = TextOverflowModes.Truncate;
            return label;
        }

        private Button Click(Transform parent, string value, float x, float y, float w, float h,
            UnityAction handler, float size = 20)
        {
            var button = CreateButton("Choice", parent, null, size, InkBgRow, GoldBright, GoldDim);
            Place((RectTransform)button.transform, x, y, w, h);
            captions[button] = value == null ? null : Label(button.transform, value, .03f, .04f, .94f, .92f, size, GoldBright);
            // The shop owns submit and arrow keys. Avoid a second EventSystem submit.
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(handler);
            return button;
        }

        private TMP_Text Caption(Button button) => captions[button];

        private static ScrollRect ListArea(Transform parent, string name, float top, float height)
        {
            var area = CreateRect(name, parent);
            Place(area, .025f, top, .95f, height);
            var content = PrepUnitPanelCommon.CreateScrollContent(area, "List", 0, 0, 0, 0, 5);
            return content.GetComponentInParent<ScrollRect>(true);
        }

        private static void Reveal(ScrollRect scroll, int index, float height)
        {
            scroll.StopMovement();
            float bottom = 2 + index * (height + 5) + height;
            float offset = Mathf.Clamp(scroll.content.anchoredPosition.y,
                bottom - scroll.viewport.rect.height, bottom - height);
            scroll.content.anchoredPosition = new Vector2(0, Mathf.Max(0, offset));
        }

        private void Build()
        {
            var root = (RectTransform)transform;
            Stretch(root);
            Box(root, "Backdrop", 0, 0, 1, 1, new Color(.025f, .055f, .09f));
            var header = Box(root, "Header", 0, 0, 1, .09f, InkBgPanel, GoldBorder);
            title = Label(header, "", .02f, .1f, .22f, .8f, 33, GoldBright, TextAlignmentOptions.Left);
            guide = Label(header, "", .25f, .12f, .36f, .76f, 19, TextSecondary, TextAlignmentOptions.Left);
            toast = Label(header, "", .25f, .12f, .36f, .76f, 22, SuccessGreen);
            var capsule = Box(header, "Target", .62f, .18f, .235f, .64f, InkBgDark, GoldDim);
            Click(capsule, "◀ Q/LB", 0, 0, .22f, 1, () => Step(-1));
            switcher = Label(capsule, "", .23f, 0, .54f, 1, 23);
            Click(capsule, "E/RB ▶", .78f, 0, .22f, 1, () => Step(1));
            Click(header, "退出店铺 [Esc/B]", .87f, .18f, .11f, .64f, () => back());

            var left = Box(root, "Roster", .015f, .11f, .233f, .78f, InkBgPanel, GoldBorder);
            var card = Box(left, "Profile", .03f, .02f, .94f, .14f, InkBgRowSelected, GoldDim);
            profile = Label(card, "", .05f, .05f, .9f, .9f, 25, GoldBright, TextAlignmentOptions.Left);
            roster = ListArea(left, "Units", .18f, .525f);
            warehouse = Click(left, Warehouse, .03f, .72f, .94f, .075f, () => SelectTarget(PeopleCount));
            skills = Label(left, "", .05f, .81f, .9f, .10f, 19, TextPrimary, TextAlignmentOptions.Left);
            owned = Label(left, "", .05f, .915f, .9f, .065f, 20, GoldBright, TextAlignmentOptions.Left);

            var bag = Box(root, "Inventory", .259f, .11f, .316f, .38f, InkBgPanel, GoldBorder);
            bagTitle = Label(bag, "", .05f, .02f, .9f, .14f, 23, GoldBright, TextAlignmentOptions.Left);
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = Box(bag, "Slot", .03f, .17f + .163f * i, .94f, .145f, InkBgRow);
                slots[i] = Label(slot, "", .04f, .05f, .92f, .9f, 21, TextPrimary, TextAlignmentOptions.Left);
            }

            var panel = Box(root, "Preview", .259f, .505f, .316f, .385f, InkBgPanel, GoldBorder);
            detailTitle = Label(panel, "", .03f, .015f, .94f, .13f, 23, GoldBright);
            details = Box(panel, "Comparison", .025f, .16f, .95f, .62f, InkBgDark);
            for (int i = 0; i < stats.Length; i++)
            {
                var cell = Box(details, "Stat", (i % 3) / 3f, (i / 3) / 3f, .329f, .323f, InkBgRow);
                stats[i] = Label(cell, "", .025f, .03f, .95f, .94f, 20);
            }
            status = Label(panel, "", .05f, .17f, .9f, .6f, 25);
            description = Label(panel, "", .04f, .80f, .92f, .17f, 18, TextSecondary);

            var right = Box(root, "Shelf", .586f, .11f, .399f, .78f, InkBgPanel, GoldBorder);
            filterBar = Box(right, "Categories", .025f, .02f, .95f, .068f, InkBgDark);
            for (int i = 0; i < filters.Length; i++)
            {
                int index = i;
                filters[i] = Click(filterBar, FilterNames[i], i / 7f, 0, .135f, 1, () => Filter(index));
            }
            headings = new Row(CreateRect("Columns", right));
            shelf = ListArea(right, "Goods", .16f, .725f);
            empty = Label(right, "", .06f, .38f, .88f, .14f, 22, TextMuted);
            hint = Label(right, "", .035f, .9f, .55f, .08f, 17, TextSecondary, TextAlignmentOptions.Left);
            confirm = Click(right, "", .605f, .9f, .365f, .08f, Ask, 22);
            confirm.image.color = Accent;

            var footer = Box(root, "Footer", 0, .91f, 1, .09f, InkBgPanel, GoldBorder);
            Label(footer, "▲ ▼ 选择    Enter / Space / A 确认    Esc / B 返回", .02f, .15f, .32f, .7f, 19,
                TextPrimary, TextAlignmentOptions.Left);
            Label(footer, "灰显武器仍可直接购入运输队或随身代持", .35f, .15f, .39f, .7f, 19, TextSecondary);
            var purse = Box(footer, "Gold", .755f, .14f, .225f, .72f, InkBgDark, GoldBright);
            balance = Label(purse, "", .04f, .04f, .92f, .92f, 29, GoldBright);
            BuildDialog(root);
        }

        private void BuildDialog(RectTransform root)
        {
            dialog = Box(root, "Modal", 0, 0, 1, 1, new Color(0, .025f, .05f, .79f));
            var card = tradeCard = Box(dialog, "Trade", .28f, .21f, .44f, .58f, InkBgDark, GoldBright);
            tradeName = Label(card, "", .05f, .03f, .9f, .11f, 28, GoldBright);
            money = Label(card, "", .05f, .15f, .9f, .10f, 23);
            warning = Label(card, "", .035f, .265f, .93f, .09f, 21, ErrorRed);
            stepper = Box(card, "Quantity", .25f, .37f, .5f, .11f, InkBgRow);
            Click(stepper, "◀", 0, 0, .2f, 1, () => Adjust(-1));
            amount = Label(stepper, "", .21f, 0, .58f, 1, 22);
            Click(stepper, "▶", .8f, 0, .2f, 1, () => Adjust(1));
            equip = Click(card, "", .09f, .37f, .82f, .12f, () => Trade(ShopBuyDestination.UnitBagAndEquip));
            pack = Click(card, "", .09f, .52f, .82f, .12f, () => Trade(ShopBuyDestination.UnitBag));
            send = Click(card, "直接送入运输队仓库", .09f, .67f, .82f, .12f, () => Trade(ShopBuyDestination.Convoy));
            sell = Click(card, "确认出售", .09f, .59f, .82f, .14f, () => Trade(primary));
            Click(card, "取消 [Esc/B]", .34f, .845f, .32f, .105f, () => CancelConfirmation());
            dialog.gameObject.SetActive(false);
        }

        public void Open(PrepSessionState session, PrepShopSession currentShop, PrepShopKind shopKind,
            PrepShopAction shopAction, int initialId, Action<int> onSelect, Action onBack)
        {
            if (title == null) Build();
            prep = session;
            shop = currentShop;
            kind = shopKind;
            action = shopAction;
            remember = onSelect;
            back = onBack;
            InventoryChanged = false;
            inputFrame = Time.frameCount;
            EventSystem.current?.SetSelectedGameObject(null);
            gameObject.SetActive(true);
            dialog.gameObject.SetActive(false);
            title.text = $"▌ {(Weapons ? "武器屋" : "道具屋")} · {(Buying ? "购买" : "出售")}";
            guide.text = Buying ? "选择队员或运输队，再挑选所需补给" : "选择持有人，查看可出售的物品";
            ClearNotice();
            Caption(confirm).text = Buying ? "确认购买  [Enter]" : "确认出售  [Enter]";
            filterBar.gameObject.SetActive(Filtering);
            float top = Filtering ? .1f : .015f;
            Place(headings.Root, .025f, top, .95f, .06f);
            Place((RectTransform)shelf.transform.parent, .025f, top + .06f, .95f, .825f - top);
            headings.Set(Buying ? (Weapons ? "武器" : "道具") : "物品", Buying ? "次数" : "次数 / 数量",
                "库存", Buying ? "价格" : "回收价", Buying, Weapons, GoldBright);
            filter = 0;
            selected = 0;
            int initial = 0;
            for (int i = 0; i < PeopleCount; i++)
                if (prep.RosterCharacterIds[i] == initialId) initial = i;
            SelectTarget(initial);
        }

        private int PeopleCount => prep.RosterCharacterIds.Count;

        private static string CharacterName(int id) =>
            Config.Character.TryGet(id, out var cfg) ? cfg.Name : $"失效角色 #{id}";

        private static string WeaponName(int id) =>
            Config.Weapon.TryGet(id, out var cfg) ? cfg.Name : $"失效武器 #{id}";

        private static string ItemName(int id) =>
            Config.Item.TryGet(id, out var cfg) ? cfg.Name : $"失效道具 #{id}";

        internal void Step(int delta)
        {
            if (dialog.gameObject.activeSelf || inputFrame == Time.frameCount || CancelPressed) return;
            int index = target;
            do
            {
                index = (index + delta + PeopleCount + 1) % (PeopleCount + 1);
            } while (index != PeopleCount && !Config.Character.TryGet(prep.RosterCharacterIds[index], out _));
            SelectTarget(index);
        }

        private void SelectTarget(int index)
        {
            unit = index == PeopleCount ? null : prep.RosterState.GetOrCreateCharacter(prep.RosterCharacterIds[index]);
            target = unit == null ? PeopleCount : index;
            if (unit != null) remember(unit.CharacterId);
            RefreshPeople();
            RefreshBag();
            RefreshShelf(Buying ? selected : 0);
        }

        private const float PersonHeight = 48;
        private const float GoodsHeight = 56;

        private void RefreshPeople()
        {
            for (int i = 0; i < PeopleCount; i++)
            {
                if (i == people.Count)
                {
                    int index = i;
                    var button = Click(roster.content, "", 0, 0, 1, 1, () => SelectTarget(index));
                    button.gameObject.AddComponent<LayoutElement>().preferredHeight = PersonHeight;
                    people.Add(button);
                }
                int id = prep.RosterCharacterIds[i];
                var person = prep.RosterState.GetOrCreateCharacter(id);
                string mark = person == null ? "" : person.HasTrauma ? "<color=#FF6969>创伤</color>" :
                    $"背包 {person.TotalInventoryCount}/{slots.Length}";
                var row = people[i];
                row.gameObject.SetActive(true);
                row.interactable = person != null;
                row.image.color = i == target ? InkBgRowSelected : InkBgRow;
                Caption(row).text = $"{(i == target ? "◆  " : "")}{CharacterName(id)}      {mark}";
            }
            for (int i = PeopleCount; i < people.Count; i++) people[i].gameObject.SetActive(false);
            warehouse.image.color = unit == null ? Accent : InkBgRow;
            targetName = unit == null ? Warehouse : CharacterName(unit.CharacterId);
            switcher.text = targetName;
            skills.gameObject.SetActive(unit != null);
            if (unit == null)
            {
                profile.text = "◆  运输队仓库\n<size=18>全军共用</size>";
                return;
            }
            Reveal(roster, target, PersonHeight);
            string className = Config.Class.TryGet(unit.CurrentClassId, out var cls) ? cls.Name : $"失效职业 #{unit.CurrentClassId}";
            profile.text = $"{targetName}    Lv.{unit.Level}\n<size=19>{className}</size>";
            string tags = "";
            for (int i = 1; i < Categories.Length; i++)
                if (unit.HasProficiency(Categories[i])) tags += "   " + FilterNames[i];
            skills.text = "可装备资质\n<color=#F5D67A>" + (tags.Length == 0 ? "—" : tags.Trim()) + "</color>";
        }

        private void RefreshBag()
        {
            int n = 0;
            if (unit == null)
            {
                long total = 0;
                var convoy = prep.RosterState.Convoy;
                foreach (var pair in convoy.GetWeaponEntries())
                {
                    total += pair.Value;
                    if (n < slots.Length) slots[n++].text = $"{WeaponName(pair.Key)}    ×{pair.Value}";
                }
                foreach (var pair in convoy.GetItemEntries())
                {
                    total += pair.Value;
                    if (n < slots.Length) slots[n++].text = $"{ItemName(pair.Key)}    ×{pair.Value}";
                }
                bagTitle.text = $"▌ 仓库概览    共 {total} 件";
            }
            else
            {
                bagTitle.text = $"▌ 随身背包    {unit.TotalInventoryCount}/{slots.Length}";
                for (int i = 0; i < unit.WeaponIds.Count && n < slots.Length; i++)
                    slots[n++].text = (i == unit.EquippedWeaponIndex ? Equipped : "") + WeaponName(unit.WeaponIds[i]);
                foreach (var entry in unit.Consumables)
                {
                    if (n == slots.Length) break;
                    slots[n++].text = Config.Item.TryGet(entry.ItemId, out var item)
                        ? $"{item.Name}    {Uses(item, entry.RemainingUses)}" : ItemName(entry.ItemId);
                }
            }
            while (n < slots.Length) slots[n++].text = "<color=#85909D>—</color>";
        }

        private static string Uses(ItemConfig item, int uses) =>
            item.UsableInBattle && item.MaxUses > 0 ? $"{uses}/{item.MaxUses}" : "—";

        private sealed class Row
        {
            public readonly RectTransform Root;
            public readonly Button Button;
            private readonly TMP_Text name, uses, stock, price;

            public Row(RectTransform root, Button button = null)
            {
                Root = root;
                Button = button;
                name = Label(root, "", .025f, 0, .48f, 1, 20, null, TextAlignmentOptions.Left);
                uses = Label(root, "", .51f, 0, .135f, 1, 19);
                stock = Label(root, "", .65f, 0, .115f, 1, 19);
                price = Label(root, "", .77f, 0, .205f, 1, 21, GoldBright, TextAlignmentOptions.Right);
            }

            public void Set(string label, string count, string remaining, string cost, bool buy, bool weapons, Color tint)
            {
                Place(name.rectTransform, .025f, 0, buy && weapons ? .61f : .48f, 1);
                Place(uses.rectTransform, .51f, 0, buy ? .135f : .25f, 1);
                name.text = label;
                uses.text = buy && weapons ? "" : count;
                stock.text = buy ? remaining : "";
                price.text = cost;
                name.color = uses.color = stock.color = tint;
                price.color = tint == TextMuted ? tint : GoldBright;
            }
        }

        private void Filter(int index)
        {
            filter = index;
            RefreshShelf(0);
        }

        private void RefreshShelf(int index)
        {
            balance.text = $"所持金    {Gold} G";
            goods.Clear();
            if (Buying)
            {
                foreach (var entry in shop.GetCatalog(kind))
                    if (filter == 0 || entry.Weapon.Category == Categories[filter]) goods.Add(entry);
            }
            else goods.AddRange(shop.GetSellableEntries(unit?.CharacterId, kind));

            for (int i = 0; i < filters.Length; i++) filters[i].image.color = i == filter ? Accent : InkBgRow;
            for (int i = 0; i < goods.Count; i++)
            {
                if (i == rows.Count)
                {
                    int position = i;
                    var button = Click(shelf.content, null, 0, 0, 1, 1, () =>
                    {
                        if (selected == position) Ask();
                        else SelectRow(position);
                    });
                    button.gameObject.AddComponent<LayoutElement>().preferredHeight = GoodsHeight;
                    rows.Add(new Row((RectTransform)button.transform, button));
                }
                BindRow(rows[i], goods[i]);
            }
            for (int i = goods.Count; i < rows.Count; i++) rows[i].Root.gameObject.SetActive(false);
            empty.text = goods.Count > 0 ? "" : Buying ? "暂无此类商品" : "暂无可出售的物品";
            SelectRow(goods.Count == 0 ? -1 : Mathf.Clamp(index, 0, goods.Count - 1));
        }

        private void BindRow(Row row, ShopEntry entry)
        {
            row.Root.gameObject.SetActive(true);
            string name = entry.Name;
            bool dim = false;
            if (entry.Weapon != null)
            {
                BattleHudIconCatalog.ResolveWeaponDisplayInfo(LubanBattleFactory.CreateWeaponProfile(entry.Weapon),
                    out var color, out bool reverse);
                string rgb = ColorUtility.ToHtmlStringRGB(BattleHudIconCatalog.GetTriangleDisplayColor(color));
                name = $"<color=#{rgb}>◆</color> {name}" + (reverse ? "  反克" : "");
                if (Buying && unit != null && !unit.CanEquipWeapon(entry.Weapon, out string reason))
                {
                    dim = true;
                    name += "  " + reason;
                }
            }
            string count, stock = "";
            if (entry is ShopSellableEntry sale)
            {
                count = Weapons ? "" : Uses(entry.Item, sale.RemainingUses) + "  ";
                count += $"×{sale.Quantity}";
                if (sale.IsEquipped) name = Equipped + name;
                if (sale.IsLocked)
                {
                    dim = true;
                    name += $"  <color=#FF6969>锁 {sale.LockReason}</color>";
                }
            }
            else
            {
                int remaining = ((ShopCatalogEntry)entry).RemainingStock;
                stock = remaining < 0 ? "不限" : remaining.ToString();
                count = Weapons ? "" : Uses(entry.Item, entry.Item.MaxUses);
                dim |= remaining == 0;
            }
            row.Set(name, count, stock, $"{entry.UnitPrice} G", Buying, Weapons, dim ? TextMuted : TextPrimary);
        }

        private void SelectRow(int index)
        {
            if (selected >= 0 && selected < rows.Count) rows[selected].Button.image.color = InkBgRow;
            selected = index;
            if (index >= 0)
            {
                rows[index].Button.image.color = InkBgRowSelected;
                Reveal(shelf, index, GoodsHeight);
            }
            string reason = BlockReason();
            confirm.interactable = reason == null;
            hint.text = reason ?? (Buying && unit != null && unit.TotalInventoryCount >= slots.Length
                ? "背包已满，可直接送入运输队" : "再次点击选中行可确认");
            hint.color = reason == null ? TextSecondary : ErrorRed;
            RefreshPreview();
        }

        private string BlockReason()
        {
            if (Current == null) return "";
            if (Current is ShopSellableEntry sale) return sale.IsLocked ? sale.LockReason : null;
            if (((ShopCatalogEntry)Current).RemainingStock == 0) return "本章已售罄";
            return Current.UnitPrice > Gold ? "军费不足" : null;
        }

        private void RefreshPreview()
        {
            var entry = Current;
            var convoy = prep.RosterState.Convoy;
            int held = entry == null ? 0 : Weapons ? convoy.GetWeaponCount(entry.ConfigId) : convoy.GetItemCount(entry.ConfigId);
            owned.text = entry == null ? "运输队已持有：—" : $"运输队已持有：{held} 件";
            description.text = entry?.Weapon?.Desc ?? entry?.Item?.Desc ?? "";
            bool compare = entry != null && unit != null && Weapons && Buying;
            details.gameObject.SetActive(compare);
            status.gameObject.SetActive(!compare);
            detailTitle.text = compare ? "◆ 装备后能力 ◆" : "◆ 商品详情 ◆";
            status.color = TextPrimary;
            if (entry == null)
            {
                status.text = "—";
                return;
            }
            if (!Weapons)
            {
                if (unit == null) status.text = $"{entry.Name}\n运输队保管";
                else
                {
                    var result = PrepShopService.ComputeItemApplicability(unit, entry.Item);
                    status.text = $"{entry.Name}\n{targetName}    {result.Status}";
                    status.color = result.CanUse ? SuccessGreen : TextSecondary;
                }
                return;
            }
            var weapon = entry.Weapon;
            string summary = $"{PrepUnitPanelCommon.WeaponCatLabel(weapon.Category)}    威力 {weapon.Might}    命中 {weapon.Hit}    重量 {weapon.Weight}";
            if (string.IsNullOrWhiteSpace(description.text)) description.text = summary;
            if (!compare)
            {
                string state = unit == null ? "运输队保管" : unit.CanEquipWeapon(weapon, out var reason) ? "可装备" : reason;
                if (entry is ShopSellableEntry sale && sale.IsLocked) state = sale.LockReason;
                status.text = $"{entry.Name}    {state}\n射程 {weapon.MinRange}-{weapon.MaxRange}    暴击 {weapon.Crit}";
                return;
            }

            var preview = PrepShopService.ComputeWeaponEquipPreview(unit, weapon);
            stats[0].text = Stat(weapon.DamageType == DamageTypeCfg.Magical ? "法攻" : "物攻", preview.Atk);
            stats[1].text = Stat("命中", preview.Hit);
            stats[2].text = Stat("暴击", preview.Crit);
            stats[3].text = Stat("攻速", preview.AttackSpeed);
            stats[4].text = Stat("回避", preview.Avoid);
            stats[5].text = Stat("必避", preview.Dodge);
            stats[6].text = Trait("特效", preview.EffLabel);
            stats[7].text = Trait("射程", preview.RangeLabel);
            stats[8].text = Stat("重量", preview.Weight, true);
        }

        private static string Trait(string name, ShopLabelComparison label) =>
            name + "\n" + (label.Changed ? $"{label.Current} > {label.Preview}" : label.Preview);

        private static string Stat(string name, ShopStatComparison value, bool lowerBetter = false)
        {
            if (value.Delta == 0) return $"{name}\n{value.Preview}";
            string change = (value.Delta > 0) != lowerBetter ? "<color=#62CAFF>▲" : "<color=#FF606A>▼";
            return $"{name}\n{value.Current}  {change} {value.Preview}</color>";
        }

        private void Ask()
        {
            if (CancelPressed || inputFrame == Time.frameCount || dialog.gameObject.activeSelf || BlockReason() != null) return;
            inputFrame = Time.frameCount;
            var item = Current;
            bool room = unit != null && unit.TotalInventoryCount < slots.Length;
            string reason = null;
            bool cannotEquip = Buying && Weapons && unit != null && !unit.CanEquipWeapon(item.Weapon, out reason);
            bool canEquip = Buying && Weapons && room && !cannotEquip;
            bool prepOnly = Buying && unit != null && item.Item != null && !item.Item.UsableInBattle;
            bool preferConvoy = prepOnly || cannotEquip;
            maximum = 1;
            if (item is ShopSellableEntry sale) maximum = sale.Quantity;
            else if (unit == null)
            {
                var offer = (ShopCatalogEntry)item;
                maximum = Math.Min(Gold / item.UnitPrice, int.MaxValue - offer.ConvoyOwnedCount);
                if (offer.RemainingStock >= 0) maximum = Math.Min(maximum, offer.RemainingStock);
                if (maximum == 0)
                {
                    Notice("运输队中该商品数量已达上限", false);
                    return;
                }
            }
            tradeName.text = $"{item.Name}      {(Buying ? "单价" : "回收价")}  {item.UnitPrice} G";
            warning.text = Buying && unit != null && !room ? "背包已满，可直接送入运输队" :
                cannotEquip ? $"{targetName}：{reason}，可送入运输队或放入背包代持" :
                prepOnly ? "仅限整备使用，放入背包后需先存库" :
                item is ShopSellableEntry equipped && equipped.IsEquipped ? $"提示：{targetName}正装备此武器" : "";
            bool showPack = Buying && room;
            bool compact = !showPack && maximum == 1;
            float height = canEquip ? .58f : compact ? .36f : .47f;
            Place(tradeCard, .28f, (1 - height) / 2, .44f, height);
            float buttonTop = compact ? .43f : canEquip ? .67f : .59f;
            float buttonHeight = compact ? .19f : canEquip ? .12f : .145f;
            bool sendFirst = showPack && preferConvoy;
            Place((RectTransform)send.transform, .09f, sendFirst ? .39f : buttonTop, .82f, buttonHeight);
            Place((RectTransform)sell.transform, .09f, buttonTop, .82f, buttonHeight);
            Place((RectTransform)pack.transform, .09f, sendFirst ? buttonTop : canEquip ? .52f : .39f, .82f, buttonHeight);
            stepper.gameObject.SetActive(maximum > 1);
            equip.gameObject.SetActive(canEquip);
            pack.gameObject.SetActive(showPack);
            send.gameObject.SetActive(Buying);
            sell.gameObject.SetActive(!Buying);
            if (canEquip) Caption(equip).text = $"购入并立即装备给 {targetName}";
            Caption(send).text = prepOnly ? "直接送入运输队仓库（推荐·整备直接使用）" : "直接送入运输队仓库";
            if (showPack) Caption(pack).text = $"放入 {targetName} 随身背包 ({unit.TotalInventoryCount}/{slots.Length})" +
                (preferConvoy ? "（仅作代持）" : "");

            destinations.Clear();
            if (canEquip) destinations.Add(ShopBuyDestination.UnitBagAndEquip);
            if (sendFirst) destinations.Add(ShopBuyDestination.Convoy);
            if (showPack) destinations.Add(ShopBuyDestination.UnitBag);
            if (!sendFirst) destinations.Add(ShopBuyDestination.Convoy);
            HighlightDestination(0);
            quantity = 1;
            Adjust(0);
            dialog.gameObject.SetActive(true);
        }

        private void HighlightDestination(int index)
        {
            primary = destinations[(index + destinations.Count) % destinations.Count];
            equip.image.color = primary == ShopBuyDestination.UnitBagAndEquip ? Accent : InkBgRow;
            pack.image.color = primary == ShopBuyDestination.UnitBag ? Accent : InkBgRow;
            send.image.color = primary == ShopBuyDestination.Convoy ? Accent : InkBgRow;
            sell.image.color = Accent;
        }

        private void Adjust(int delta)
        {
            quantity = (int)Math.Clamp((long)quantity + delta, 1, maximum);
            amount.text = $"数量  {quantity}";
            long total = (long)Current.UnitPrice * quantity;
            money.text = $"所持金  {Gold} G      交易后  {Gold + (Buying ? -total : total)} G";
        }

        private void Trade(ShopBuyDestination destination)
        {
            if (CancelPressed || inputFrame == Time.frameCount || !dialog.gameObject.activeSelf) return;
            inputFrame = Time.frameCount;
            bool convoy = Buying && destination == ShopBuyDestination.Convoy;
            string message;
            bool success = Buying
                ? shop.TryBuy(kind, Current.ConfigId, quantity, destination, convoy ? null : unit?.CharacterId, out message)
                : shop.TrySell(kind, unit?.CharacterId, ((ShopSellableEntry)Current).EntryIndex, quantity, out message);
            dialog.gameObject.SetActive(false);
            if (success)
            {
                InventoryChanged |= unit != null && !convoy;
                RefreshPeople();
                RefreshBag();
                RefreshShelf(selected);
            }
            Notice(message, success);
        }

        public bool CancelConfirmation()
        {
            if (inputFrame == Time.frameCount) return true;
            if (!dialog.gameObject.activeSelf) return false;
            inputFrame = Time.frameCount;
            dialog.gameObject.SetActive(false);
            return true;
        }

        private void Notice(string message, bool success)
        {
            guide.gameObject.SetActive(false);
            toast.color = success ? SuccessGreen : ErrorRed;
            toast.text = message;
            toastUntil = Time.unscaledTime + 2.5f;
        }

        private void ClearNotice()
        {
            toastUntil = 0;
            toast.text = string.Empty;
            guide.gameObject.SetActive(true);
        }

        private void Update()
        {
            if (toastUntil > 0 && Time.unscaledTime >= toastUntil) ClearNotice();
        }

        internal void Submit()
        {
            if (CancelPressed || inputFrame == Time.frameCount) return;
            if (dialog.gameObject.activeSelf) Trade(primary);
            else Ask();
        }

        internal void Navigate(GridDirection direction)
        {
            if (CancelPressed || inputFrame == Time.frameCount) return;
            bool vertical = direction == GridDirection.Up || direction == GridDirection.Down;
            int delta = direction == GridDirection.Up || direction == GridDirection.Left ? -1 : 1;
            if (dialog.gameObject.activeSelf)
            {
                if (vertical) HighlightDestination(destinations.IndexOf(primary) + delta);
                else if (maximum > 1) Adjust(delta);
            }
            else if (vertical && selected + delta >= 0 && selected + delta < goods.Count)
                SelectRow(selected + delta);
            else if (!vertical && Filtering)
                Filter((filter + delta + filters.Length) % filters.Length);
        }

        private void OnDestroy()
        {
            foreach (var button in captions.Keys)
                if (button != null) button.onClick.RemoveAllListeners();
            remember = null;
            back = null;
        }
    }
}
