using System;
using System.Collections.Generic;
using System.Text;
using FE.Core;
using FE.Core.Config;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// Fortune's Weave-inspired full unit inspection dossier.
    /// Docks translucent ink-teal cards along the left & right edges so the center
    /// 3D battlefield and the unit's blue/red range highlights remain clearly visible.
    /// Supports Q/E unit cycling, Tab/arrow right-panel switching, passive & item details,
    /// and hover breakdown tooltips for combat & base stats.
    /// </summary>
    public sealed class BattleUnitDetailView : MonoBehaviour
    {
        private const int MaxPassiveRows = 8;
        private const int MaxInventoryRows = BattleUnit.MaxInventoryCapacity;

        private static Sprite cachedCardFrameSprite;

        [SerializeField] private CanvasGroup canvasGroup;

        private RectTransform rootRect;
        private TMP_FontAsset safeFont;
        private bool isBuilt;

        private BattleUnit boundUnit;
        private BattleContext boundContext;
        private CardInstance boundStagedCard;
        private Action<int> onCycleUnitCallback;
        private Action onCloseCallback;

        // Card 1: Top-Left Header
        private Image headerBarImage;
        private TMP_Text headerUnitNameText;
        private Image headerMoveTypeIcon;
        private TMP_Text headerClassText;
        private GameObject headerCommanderBadge;
        private Image headerCommanderCrown;
        private TMP_Text headerCommanderLabel;
        private Image headerHpFill;
        private TMP_Text headerHpText;
        private TMP_Text headerFactionText;
        private TMP_Text headerLvText;
        private TMP_Text headerExpText;
        private GameObject headerExpBarRoot;
        private Image headerExpBarFill;
        private GameObject headerMasteryRoot;
        private TMP_Text headerMasteryText;
        private Image headerMasteryFill;
        private Outline headerMasteryOutline;
        private TMP_Text headerMoveValueText;
        private TMP_Text headerShieldValueText;
        private Image headerPortraitRing;
        private TMP_Text headerPortraitMonogram;

        // Card 2 & 3: Combat & Base Stats
        private TMP_Text atkLabelText;
        private readonly StatCell[] combatStatCells = new StatCell[10];
        private TMP_Text totalRatingValueText;
        private readonly StatCell[] baseStatCells = new StatCell[8];

        // Card 4: Passives
        private readonly List<PassiveRowUi> passiveRows = new();
        private readonly List<PassiveDisplayEntry> currentPassives = new();
        private readonly Image[] passiveGroupDividers = new Image[2];
        private TMP_Text passiveDetailTitleText;
        private TMP_Text passiveDetailMetaText;
        private TMP_Text passiveDetailDescText;
        private int selectedPassiveIndex = -1;

        // Card 5: Right Tabbed Card
        private Button tabInventoryButton;
        private Image tabInventoryBg;
        private TMP_Text tabInventoryLabel;
        private Button tabStatusButton;
        private Image tabStatusBg;
        private TMP_Text tabStatusLabel;
        private GameObject inventoryTabRoot;
        private GameObject statusTabRoot;

        private readonly List<InventoryRowUi> inventoryRows = new();
        private readonly List<InventoryDisplayEntry> currentInventory = new();
        private TMP_Text itemDetailTitleText;
        private TMP_Text itemDetailTagText;
        private TMP_Text itemDetailStatsText;
        private TMP_Text itemDetailDescText;
        private int selectedInventoryIndex = -1;

        private TMP_Text stagedCardDetailText;
        private TMP_Text fullStatusDetailText;
        private TMP_Text terrainAuraDetailText;

        // Card 6: Right Bottom Overview
        private TMP_Text statusOverviewBodyText;

        // Shared Stat Breakdown Tooltip
        private RectTransform tooltipRoot;
        private TMP_Text tooltipBodyText;

        public bool IsVisible { get; private set; }
        public BattleUnit CurrentUnit => boundUnit;
        public int ActiveRightTab { get; private set; }

        public string HeaderUnitNameText => headerUnitNameText != null ? headerUnitNameText.text : string.Empty;
        public string TotalRatingText => totalRatingValueText != null ? totalRatingValueText.text : string.Empty;
        public string SelectedPassiveNameText => passiveDetailTitleText != null ? passiveDetailTitleText.text : string.Empty;
        public string SelectedPassiveDescText => passiveDetailDescText != null ? passiveDetailDescText.text : string.Empty;
        public string SelectedItemDetailText => itemDetailStatsText != null ? $"{itemDetailTitleText?.text} {itemDetailStatsText.text} {itemDetailDescText?.text}".Trim() : string.Empty;
        public string StatusOverviewText => statusOverviewBodyText != null ? statusOverviewBodyText.text : string.Empty;
        public string StagedCardTabText => stagedCardDetailText != null ? stagedCardDetailText.text : string.Empty;
        public string FullStatusTabText => fullStatusDetailText != null ? fullStatusDetailText.text : string.Empty;
        public string TerrainAuraTabText => terrainAuraDetailText != null ? terrainAuraDetailText.text : string.Empty;
        public string ActiveTooltipText => tooltipRoot != null && tooltipRoot.gameObject.activeSelf && tooltipBodyText != null ? tooltipBodyText.text : string.Empty;
        public int VisiblePassiveRowCount { get; private set; }
        public int VisibleInventoryRowCount { get; private set; }

        private sealed class StatCell
        {
            public RectTransform Root;
            public TMP_Text Label;
            public TMP_Text Value;
            public TMP_Text DeltaArrow;
            public string TooltipContent;
        }

        private sealed class PassiveRowUi
        {
            public GameObject Root;
            public Image Background;
            public Image CategoryDot;
            public TMP_Text NameText;
            public TMP_Text TagText;
        }

        private struct PassiveDisplayEntry
        {
            public string Name;
            public string CategoryLabel;
            public Color CategoryColor;
            public string Meta;
            public string Description;
            public int GroupIndex; // 0 = Commander/Personal, 1 = Class, 2 = Equippable
        }

        private sealed class InventoryRowUi
        {
            public GameObject Root;
            public Image Background;
            public TMP_Text EquippedTag;
            public Image IconImage;
            public Image BreakSlashImage;
            public TMP_Text NameText;
            public TMP_Text RightValueText;
        }

        private struct InventoryDisplayEntry
        {
            public int SlotIndex;
            public InventoryItemEntry Item;
            public bool IsEquipped;
            public bool IsBroken;
        }

        private sealed class PointerHoverRelay :
            MonoBehaviour,
            IPointerEnterHandler,
            IPointerExitHandler,
            IPointerClickHandler
        {
            private Action onEnter;
            private Action onExit;
            private Action onClick;

            public void Bind(Action enter, Action exit = null, Action click = null)
            {
                onEnter = enter;
                onExit = exit;
                onClick = click;
            }

            public void OnPointerEnter(PointerEventData eventData)
            {
                onEnter?.Invoke();
            }

            public void OnPointerExit(PointerEventData eventData)
            {
                onExit?.Invoke();
            }

            public void OnPointerClick(PointerEventData eventData)
            {
                onClick?.Invoke();
            }
        }

        private void Awake()
        {
            EnsureBuilt();
            Hide();
        }

        public void Show(
            BattleUnit unit,
            BattleContext context,
            CardInstance stagedCardForUnit = null,
            Action<int> onCycleUnit = null,
            Action onClose = null)
        {
            if (unit == null || unit.IsDead)
            {
                Hide();
                return;
            }

            EnsureBuilt();
            boundUnit = unit;
            boundContext = context;
            boundStagedCard = stagedCardForUnit;
            onCycleUnitCallback = onCycleUnit;
            onCloseCallback = onClose;

            HideTooltip();

            TerrainProfile terrain =
                context?.Map != null && context.Map.IsInside(unit.CurGrid)
                    ? context.Map.GetTerrain(unit.CurGrid)
                    : TerrainCatalog.Get(TerrainType.Plain);

            PopulateHeader(unit);
            PopulateCombatStats(unit, terrain);
            PopulateBaseStats(unit);
            PopulatePassives(unit, context);
            PopulateInventory(unit);
            PopulateStatusAndCardTab(unit, context, terrain, stagedCardForUnit);
            PopulateBottomOverview(unit);

            SetRightTab(ActiveRightTab);
            SetVisible(true);
        }

        public void Hide()
        {
            if (this == null)
            {
                return;
            }

            EnsureBuilt();
            boundUnit = null;
            boundContext = null;
            boundStagedCard = null;
            onCycleUnitCallback = null;
            onCloseCallback = null;
            HideTooltip();
            SetVisible(false);
        }

        public void SetRightTab(int tabIndex)
        {
            EnsureBuilt();
            ActiveRightTab = tabIndex == 1 ? 1 : 0;

            if (inventoryTabRoot != null)
            {
                inventoryTabRoot.SetActive(ActiveRightTab == 0);
            }

            if (statusTabRoot != null)
            {
                statusTabRoot.SetActive(ActiveRightTab == 1);
            }

            UpdateTabVisuals();
        }

        public void SwitchRightTab(int delta)
        {
            int next = ((ActiveRightTab + delta) % 2 + 2) % 2;
            SetRightTab(next);
        }

        public void SelectPassiveRowForDisplay(int index)
        {
            if (index < 0 || index >= currentPassives.Count)
            {
                selectedPassiveIndex = -1;
                if (passiveDetailTitleText != null) passiveDetailTitleText.text = "暂无特技";
                if (passiveDetailMetaText != null) passiveDetailMetaText.text = string.Empty;
                if (passiveDetailDescText != null) passiveDetailDescText.text = "该单位当前未携带个人、职业或可装备特技。";
                RefreshPassiveRowHighlights();
                return;
            }

            selectedPassiveIndex = index;
            PassiveDisplayEntry entry = currentPassives[index];
            if (passiveDetailTitleText != null)
            {
                passiveDetailTitleText.text = entry.Name;
            }

            if (passiveDetailMetaText != null)
            {
                passiveDetailMetaText.text = $"{entry.CategoryLabel} · {entry.Meta}";
                passiveDetailMetaText.color = entry.CategoryColor;
            }

            if (passiveDetailDescText != null)
            {
                passiveDetailDescText.text = string.IsNullOrEmpty(entry.Description)
                    ? "无额外效果说明。"
                    : entry.Description;
            }

            RefreshPassiveRowHighlights();
        }

        public void SelectInventoryRowForDisplay(int index)
        {
            if (index < 0 || index >= currentInventory.Count)
            {
                selectedInventoryIndex = -1;
                if (itemDetailTitleText != null) itemDetailTitleText.text = "无持有物品";
                if (itemDetailTagText != null) itemDetailTagText.text = string.Empty;
                if (itemDetailStatsText != null) itemDetailStatsText.text = string.Empty;
                if (itemDetailDescText != null) itemDetailDescText.text = string.Empty;
                RefreshInventoryRowHighlights();
                return;
            }

            selectedInventoryIndex = index;
            InventoryDisplayEntry entry = currentInventory[index];

            if (entry.Item.Kind == BattleItemKind.Weapon && entry.Item.Weapon != null)
            {
                WeaponProfile weapon = entry.Item.Weapon;
                BattleHudIconCatalog.ResolveWeaponDisplayInfo(
                    weapon,
                    out WeaponTriangleColor displayColor,
                    out bool isReaver);

                if (itemDetailTitleText != null)
                {
                    itemDetailTitleText.text = entry.IsEquipped
                        ? $"{weapon.DisplayName} [已装备]"
                        : weapon.DisplayName;
                }

                if (itemDetailTagText != null)
                {
                    string colorName = FormatColorName(displayColor);
                    itemDetailTagText.text = isReaver ? $"{colorName} · 逆克制(×2)" : $"{colorName}系";
                    itemDetailTagText.color = BattleHudIconCatalog.GetTriangleDisplayColor(displayColor);
                }

                string dmgTypeLabel = weapon.DamageType == DamageType.Magical ? "魔法" : "物理";
                string rangeStr = weapon.MinRange == weapon.MaxRange
                    ? $"{weapon.MinRange}"
                    : $"{weapon.MinRange}~{weapon.MaxRange}";
                if (itemDetailStatsText != null)
                {
                    itemDetailStatsText.text =
                        $"{dmgTypeLabel}   威力 {weapon.Might}   命中 {weapon.Hit}   必杀 {weapon.Crit}   回避 {weapon.Avoid}   射程 {rangeStr}";
                }

                if (itemDetailDescText != null)
                {
                    string reaverDesc = isReaver
                        ? "逆武器：克制关系反转且修正翻倍（伤害±4 / 命中±40）。"
                        : "标准武器：克制时伤害+2、命中+20并触发Break。";
                    itemDetailDescText.text = entry.IsBroken
                        ? $"{reaverDesc}  当前处于破防状态，无法反击。"
                        : reaverDesc;
                }
            }
            else if (entry.Item.Consumable != null)
            {
                ConsumableProfile consumable = entry.Item.Consumable;
                if (itemDetailTitleText != null)
                {
                    itemDetailTitleText.text = consumable.DisplayName;
                }

                if (itemDetailTagText != null)
                {
                    itemDetailTagText.text = $"消耗品 · 剩余 {entry.Item.RemainingUses}/{consumable.MaxUses}";
                    itemDetailTagText.color = new Color(0.56f, 0.92f, 0.72f, 1f);
                }

                if (itemDetailStatsText != null)
                {
                    itemDetailStatsText.text = $"回复效果 +{consumable.Power} HP";
                }

                if (itemDetailDescText != null)
                {
                    itemDetailDescText.text = string.IsNullOrEmpty(consumable.Description)
                        ? "在行动菜单选择「物品」可使用。"
                        : consumable.Description;
                }
            }

            RefreshInventoryRowHighlights();
        }

        private void PopulateHeader(BattleUnit unit)
        {
            if (headerBarImage != null)
            {
                headerBarImage.color = unit.Fac == Faction.Player
                    ? new Color(0.11f, 0.35f, 0.58f, 0.96f)
                    : new Color(0.54f, 0.14f, 0.18f, 0.96f);
            }

            if (headerUnitNameText != null) headerUnitNameText.text = unit.DisplayName;
            if (headerMoveTypeIcon != null) headerMoveTypeIcon.sprite = BattleHudIconCatalog.GetMovementTypeSprite(unit.MovementType);
            if (headerClassText != null) headerClassText.text = unit.UnitClass != null ? unit.UnitClass.DisplayName : string.Empty;

            bool isImportant = unit.IsCommander || unit.IsBoss;
            if (headerCommanderBadge != null)
            {
                headerCommanderBadge.SetActive(isImportant);
                if (isImportant)
                {
                    if (headerCommanderCrown != null)
                    {
                        headerCommanderCrown.sprite = BattleHudIconCatalog.GetCommanderCrownSprite(unit.Fac == Faction.Enemy);
                    }

                    if (headerCommanderLabel != null)
                    {
                        headerCommanderLabel.text = unit.IsCommander ? "指挥官" : "敌方主将";
                        headerCommanderLabel.color = unit.IsCommander
                            ? new Color(0.99f, 0.85f, 0.36f, 1f)
                            : new Color(1f, 0.56f, 0.44f, 1f);
                    }
                }
            }

            int maxHp = Mathf.Max(1, unit.BaseStats.MaxHP);
            if (headerHpFill != null)
            {
                headerHpFill.fillAmount = Mathf.Clamp01(unit.CurHP / (float)maxHp);
                headerHpFill.color = unit.Fac == Faction.Player
                    ? new Color(0.18f, 0.72f, 1.0f, 1f)
                    : new Color(0.92f, 0.25f, 0.25f, 1f);
            }

            if (headerHpText != null) headerHpText.text = $"{unit.CurHP}/{unit.BaseStats.MaxHP}";
            if (headerFactionText != null) headerFactionText.text = unit.Fac == Faction.Player ? "我方军团" : "敌方部队";
            if (headerLvText != null) headerLvText.text = unit.Level.ToString();

            bool showExp = unit.Fac == Faction.Player && unit.HasBattleProgression;
            if (headerExpText != null)
            {
                headerExpText.gameObject.SetActive(showExp);
                if (showExp)
                {
                    headerExpText.text = $"EXP {unit.CurrentExp}/100";
                }
            }
            if (headerExpBarRoot != null)
            {
                headerExpBarRoot.SetActive(showExp);
                if (showExp && headerExpBarFill != null)
                {
                    headerExpBarFill.fillAmount = Mathf.Clamp01(unit.CurrentExp / 100f);
                }
            }
            if (headerMasteryRoot != null)
            {
                headerMasteryRoot.SetActive(showExp);
                if (showExp)
                {
                    int req = 0;
                    if (unit.ClassConfigId > 0 && Config.IsLoaded && Config.Class.TryGet(unit.ClassConfigId, out ClassConfig clsCfg))
                    {
                        req = Mathf.Max(0, clsCfg.MasteryReqExp);
                    }
                    if (headerMasteryText != null)
                    {
                        if (unit.ClassMastered)
                        {
                            headerMasteryText.text = "★";
                            headerMasteryText.fontSize = 19f;
                            headerMasteryText.color = new Color(0.961f, 0.824f, 0.420f, 1f);
                        }
                        else if (req > 0)
                        {
                            headerMasteryText.text = $"{unit.ClassMasteryExp}/{req}";
                            headerMasteryText.fontSize = 13f;
                            headerMasteryText.color = new Color(0.36f, 0.84f, 0.54f, 1f);
                        }
                        else
                        {
                            headerMasteryText.text = unit.ClassMasteryExp.ToString();
                            headerMasteryText.fontSize = 13f;
                            headerMasteryText.color = new Color(0.36f, 0.84f, 0.54f, 1f);
                        }
                    }
                    if (headerMasteryFill != null)
                    {
                        headerMasteryFill.fillAmount = unit.ClassMastered
                            ? 1f
                            : (req > 0 ? Mathf.Clamp01(unit.ClassMasteryExp / (float)req) : 0f);
                        headerMasteryFill.color = unit.ClassMastered
                            ? new Color(0.76f, 0.88f, 0.42f, 1f)
                            : new Color(0.36f, 0.84f, 0.54f, 1f);
                    }
                    if (headerMasteryOutline != null)
                    {
                        headerMasteryOutline.effectColor = unit.ClassMastered
                            ? new Color(0.961f, 0.824f, 0.420f, 0.78f)
                            : new Color(0.36f, 0.84f, 0.54f, 0.35f);
                    }
                }
            }

            if (headerMoveValueText != null)
            {
                headerMoveValueText.text = unit.Movement.ToString();
                int moveDelta = unit.IsRooted ? -1 : unit.TurnMovementBonus;
                ApplyValueTint(headerMoveValueText, moveDelta);
            }

            if (headerShieldValueText != null)
            {
                headerShieldValueText.text = unit.Shield.ToString();
                headerShieldValueText.color = unit.Shield > 0
                    ? new Color(0.56f, 0.94f, 1f, 1f)
                    : new Color(0.76f, 0.80f, 0.84f, 1f);
            }

            if (headerPortraitRing != null)
            {
                headerPortraitRing.color = unit.Fac == Faction.Player
                    ? new Color(0.28f, 0.72f, 0.96f, 0.95f)
                    : new Color(0.88f, 0.30f, 0.30f, 0.95f);
            }

            if (headerPortraitMonogram != null)
            {
                headerPortraitMonogram.text = string.IsNullOrEmpty(unit.DisplayName)
                    ? "?"
                    : unit.DisplayName.Substring(0, 1);
            }
        }

        private void PopulateCombatStats(BattleUnit unit, TerrainProfile terrain)
        {
            WeaponProfile weapon = unit.EquippedWeapon;
            bool isMagical = weapon != null && weapon.DamageType == DamageType.Magical;
            int allStatsDelta = unit.GetStatusSum(UnitStatusType.AllStatsDelta);

            if (atkLabelText != null)
            {
                atkLabelText.text = isMagical ? "魔攻" : "物攻";
            }

            // Left column: 0..4
            int atkVal = unit.GetAttackPower(terrain);
            int atkStatusDelta = allStatsDelta + unit.GetStatusSum(isMagical ? UnitStatusType.MAtkDelta : UnitStatusType.PAtkDelta);
            int baseStatAtk = isMagical ? unit.BaseStats.MAtk : unit.BaseStats.PAtk;
            int terrainAtk = terrain?.GetAttackBonus(isMagical ? DamageType.Magical : DamageType.Physical) ?? 0;
            SetStatCell(
                combatStatCells[0],
                atkVal.ToString(),
                atkStatusDelta,
                $"{(isMagical ? "魔法" : "物理")}攻击力\n基本 {baseStatAtk} + 武器 {weapon?.Might ?? 0} + 地形 {terrainAtk} + 状态 {atkStatusDelta:+#;-#;0}");

            int asVal = unit.AttackSpeed;
            int asDelta = allStatsDelta + unit.GetStatusSum(UnitStatusType.AttackSpeedBonus);
            SetStatCell(
                combatStatCells[1],
                asVal.ToString(),
                asDelta,
                $"攻击速度（差值 >=4 触发追击）\n基本速度 {unit.BaseStats.Speed} + 状态 {asDelta:+#;-#;0}");

            int hitVal = unit.GetPanelHit();
            SetStatCell(
                combatStatCells[2],
                hitVal.ToString(),
                allStatsDelta,
                $"武器攻击命中率\n武器命中 {weapon?.Hit ?? 0} + 属性贡献 + 全属性状态 {allStatsDelta:+#;-#;0}");

            int critVal = unit.GetPanelCrit();
            SetStatCell(
                combatStatCells[3],
                critVal.ToString(),
                allStatsDelta,
                $"必杀一击发生率（3倍伤害）\n武器必杀 {weapon?.Crit ?? 0} + 属性贡献 + 状态 {allStatsDelta:+#;-#;0}");

            string rangeStr = weapon == null
                ? "--"
                : weapon.MinRange == weapon.MaxRange
                    ? weapon.MinRange.ToString()
                    : $"{weapon.MinRange}~{weapon.MaxRange}";
            SetStatCell(
                combatStatCells[4],
                rangeStr,
                0,
                "当前装备武器的可攻击距离格数。");

            // Right column: 5..9
            int pdefVal = unit.GetEffectiveDefense(DamageType.Physical, terrain);
            int pdefDelta = allStatsDelta + unit.GetStatusSum(UnitStatusType.PhyDefDelta);
            int terrainPdef = terrain?.GetDefenseBonus(DamageType.Physical) ?? 0;
            SetStatCell(
                combatStatCells[5],
                pdefVal.ToString(),
                pdefDelta,
                $"物理减伤能力\n基本防守 {unit.BaseStats.PhyDef} + 地形 {terrainPdef} + 状态 {pdefDelta:+#;-#;0}");

            int mdefVal = unit.GetEffectiveDefense(DamageType.Magical, terrain);
            int mdefDelta = allStatsDelta + unit.GetStatusSum(UnitStatusType.MagicDefDelta);
            int terrainMdef = terrain?.GetDefenseBonus(DamageType.Magical) ?? 0;
            SetStatCell(
                combatStatCells[6],
                mdefVal.ToString(),
                mdefDelta,
                $"魔法减伤能力\n基本魔防 {unit.BaseStats.MagicDef} + 地形 {terrainMdef} + 状态 {mdefDelta:+#;-#;0}");

            DamageType ownDmg = weapon?.DamageType ?? DamageType.Physical;
            int avoidVal = unit.GetPanelAvoid(ownDmg, terrain);
            int terrainAvoid = terrain?.GetAvoidBonus(ownDmg) ?? 0;
            SetStatCell(
                combatStatCells[7],
                avoidVal.ToString(),
                allStatsDelta,
                $"回避率（受地形回避加成影响）\n属性回避 + 武器 {weapon?.Avoid ?? 0} + 地形 {terrainAvoid} + 状态 {allStatsDelta:+#;-#;0}");

            int critAvoidVal = unit.GetCritAvoid();
            SetStatCell(
                combatStatCells[8],
                critAvoidVal.ToString(),
                allStatsDelta,
                $"降低敌人必杀的概率\n幸运 {unit.BaseStats.Luck} + 状态 {allStatsDelta:+#;-#;0}");

            BattleHudIconCatalog.ResolveWeaponDisplayInfo(
                weapon,
                out WeaponTriangleColor triColor,
                out bool isReaver);
            string triText = triColor == WeaponTriangleColor.None
                ? "无"
                : isReaver ? $"{FormatColorName(triColor)}(逆)" : FormatColorName(triColor);
            SetStatCell(
                combatStatCells[9],
                triText,
                0,
                isReaver
                    ? "逆克制武器：克制对应颜色且修正翻倍（伤害±4 / 命中±40）。"
                    : "红(剑/书) > 绿(斧/弓) > 蓝(枪/弩) > 红。");
            if (combatStatCells[9]?.Value != null)
            {
                combatStatCells[9].Value.color = BattleHudIconCatalog.GetTriangleDisplayColor(triColor);
            }
        }

        private void PopulateBaseStats(BattleUnit unit)
        {
            UnitStats s = unit.BaseStats;
            int allDelta = unit.GetStatusSum(UnitStatusType.AllStatsDelta);
            int total = s.MaxHP + s.PAtk + s.MAtk + s.Speed + s.Dexterity + s.PhyDef + s.MagicDef + s.Luck;

            if (totalRatingValueText != null)
            {
                totalRatingValueText.text = total.ToString();
            }

            // Left col: 力量/魔力/速度/技巧; Right col: 防守/魔防/幸运/体力
            int patkDelta = allDelta + unit.GetStatusSum(UnitStatusType.PAtkDelta);
            SetStatCell(baseStatCells[0], (s.PAtk + patkDelta).ToString(), patkDelta, BuildBaseTip("物理力量基础值", s.PAtk, patkDelta));

            int matkDelta = allDelta + unit.GetStatusSum(UnitStatusType.MAtkDelta);
            SetStatCell(baseStatCells[1], (s.MAtk + matkDelta).ToString(), matkDelta, BuildBaseTip("魔法魔力基础值", s.MAtk, matkDelta));

            int spdDelta = allDelta + unit.GetStatusSum(UnitStatusType.AttackSpeedBonus);
            SetStatCell(baseStatCells[2], (s.Speed + spdDelta).ToString(), spdDelta, BuildBaseTip("速度影响追击与回避", s.Speed, spdDelta));

            SetStatCell(baseStatCells[3], (s.Dexterity + allDelta).ToString(), allDelta, BuildBaseTip("技巧影响命中、必杀与特技触发率", s.Dexterity, allDelta));

            int pdefDelta = allDelta + unit.GetStatusSum(UnitStatusType.PhyDefDelta);
            SetStatCell(baseStatCells[4], (s.PhyDef + pdefDelta).ToString(), pdefDelta, BuildBaseTip("物理防御基础值", s.PhyDef, pdefDelta));

            int mdefDelta = allDelta + unit.GetStatusSum(UnitStatusType.MagicDefDelta);
            SetStatCell(baseStatCells[5], (s.MagicDef + mdefDelta).ToString(), mdefDelta, BuildBaseTip("魔法防御基础值", s.MagicDef, mdefDelta));

            SetStatCell(baseStatCells[6], (s.Luck + allDelta).ToString(), allDelta, BuildBaseTip("幸运影响必杀回避与特技概率", s.Luck, allDelta));
            SetStatCell(baseStatCells[7], s.MaxHP.ToString(), 0, $"最大生命值上限\n当前 {unit.CurHP} / 上限 {s.MaxHP}");
        }

        private void PopulatePassives(BattleUnit unit, BattleContext context)
        {
            currentPassives.Clear();

            // Group 0: Commander skill (if applicable) + Personal passives
            if (unit.IsCommander && context?.Rules?.Modifiers != null)
            {
                IReadOnlyList<IBattleRuleModifier> modifiers = context.Rules.Modifiers;
                for (int i = 0; i < modifiers.Count; i++)
                {
                    if (TryDescribeCommanderModifier(modifiers[i], out string cmdName, out string cmdDesc))
                    {
                        currentPassives.Add(new PassiveDisplayEntry
                        {
                            Name = cmdName,
                            CategoryLabel = "指挥官技",
                            CategoryColor = new Color(0.99f, 0.82f, 0.30f, 1f),
                            Meta = "全军常驻 · 指挥官光环",
                            Description = cmdDesc,
                            GroupIndex = 0
                        });
                    }
                }
            }

            AppendConfiguredPassives(unit.PersonalPassiveIds, "个人特技", new Color(0.56f, 0.88f, 1f, 1f), 0);
            AppendConfiguredPassives(unit.ClassPassiveIds, "职业特技", new Color(0.72f, 0.94f, 0.62f, 1f), 1);
            AppendConfiguredPassives(unit.EquippedPassiveIds, "装备特技", new Color(0.94f, 0.76f, 0.96f, 1f), 2);

            VisiblePassiveRowCount = Mathf.Min(MaxPassiveRows, currentPassives.Count);

            for (int i = 0; i < passiveRows.Count; i++)
            {
                PassiveRowUi row = passiveRows[i];
                if (i < VisiblePassiveRowCount)
                {
                    PassiveDisplayEntry entry = currentPassives[i];
                    row.Root.SetActive(true);
                    row.CategoryDot.color = entry.CategoryColor;
                    row.NameText.text = entry.Name;
                    row.TagText.text = entry.CategoryLabel;
                    row.TagText.color = entry.CategoryColor;
                }
                else
                {
                    row.Root.SetActive(false);
                }
            }

            // Place group separators smoothly between Group 0->1 and Group 1->2
            UpdatePassiveGroupDividers();
            SelectPassiveRowForDisplay(VisiblePassiveRowCount > 0 ? 0 : -1);
        }

        private void AppendConfiguredPassives(
            IReadOnlyList<int> ids,
            string fallbackLabel,
            Color tint,
            int groupIndex)
        {
            if (ids == null)
            {
                return;
            }

            for (int i = 0; i < ids.Count; i++)
            {
                int id = ids[i];
                if (Config.IsLoaded && Config.Passive.TryGet(id, out PassiveConfig cfg))
                {
                    string procText = cfg.ProcMode switch
                    {
                        PassiveProcMode.Always => "必触发",
                        PassiveProcMode.Fixed => $"概率 {cfg.ProcValue}%",
                        _ => $"{cfg.ProcMode.GetDisplayName()}%"
                    };
                    string scopeText = cfg.Scope == PassiveScope.Self
                        ? "自身"
                        : $"{cfg.Scope.GetDisplayName()}({cfg.MinRange}~{cfg.MaxRange}格)";
                    currentPassives.Add(new PassiveDisplayEntry
                    {
                        Name = string.IsNullOrEmpty(cfg.Name) ? $"特技#{id}" : cfg.Name,
                        CategoryLabel = $"{cfg.Category.GetDisplayName()}特技",
                        CategoryColor = tint,
                        Meta = $"{procText} · {scopeText}",
                        Description = string.IsNullOrEmpty(cfg.Desc) ? cfg.ShortTag : cfg.Desc,
                        GroupIndex = groupIndex
                    });
                }
                else
                {
                    currentPassives.Add(new PassiveDisplayEntry
                    {
                        Name = $"特技 #{id}",
                        CategoryLabel = fallbackLabel,
                        CategoryColor = tint,
                        Meta = "未加载配置说明",
                        Description = $"特技编号 {id}",
                        GroupIndex = groupIndex
                    });
                }
            }
        }

        private void UpdatePassiveGroupDividers()
        {
            if (passiveGroupDividers[0] != null)
            {
                passiveGroupDividers[0].gameObject.SetActive(false);
            }

            if (passiveGroupDividers[1] != null)
            {
                passiveGroupDividers[1].gameObject.SetActive(false);
            }

            int dividerIdx = 0;
            for (int i = 1; i < VisiblePassiveRowCount && dividerIdx < passiveGroupDividers.Length; i++)
            {
                if (currentPassives[i].GroupIndex != currentPassives[i - 1].GroupIndex)
                {
                    Image div = passiveGroupDividers[dividerIdx++];
                    if (div != null)
                    {
                        div.gameObject.SetActive(true);
                        div.rectTransform.anchoredPosition = new Vector2(14f, -54f - i * 42f + 2f);
                    }
                }
            }
        }

        private void PopulateInventory(BattleUnit unit)
        {
            currentInventory.Clear();
            IReadOnlyList<InventoryItemEntry> inv = unit.Inventory;
            int defaultSelect = 0;

            for (int i = 0; i < inv.Count && i < MaxInventoryRows; i++)
            {
                bool isEq = inv[i].Kind == BattleItemKind.Weapon && i == unit.EquippedWeaponIndex;
                if (isEq)
                {
                    defaultSelect = i;
                }

                currentInventory.Add(new InventoryDisplayEntry
                {
                    SlotIndex = i,
                    Item = inv[i],
                    IsEquipped = isEq,
                    IsBroken = isEq && unit.IsBroken
                });
            }

            VisibleInventoryRowCount = currentInventory.Count;

            for (int i = 0; i < inventoryRows.Count; i++)
            {
                InventoryRowUi row = inventoryRows[i];
                if (i < currentInventory.Count)
                {
                    InventoryDisplayEntry entry = currentInventory[i];
                    row.Root.SetActive(true);
                    row.EquippedTag.text = entry.IsEquipped ? "E" : string.Empty;

                    if (entry.Item.Kind == BattleItemKind.Weapon && entry.Item.Weapon != null)
                    {
                        WeaponProfile w = entry.Item.Weapon;
                        row.IconImage.gameObject.SetActive(true);
                        row.IconImage.sprite = BattleHudIconCatalog.GetWeaponDiamondSprite(w);
                        row.BreakSlashImage.gameObject.SetActive(entry.IsBroken);
                        if (entry.IsBroken)
                        {
                            row.BreakSlashImage.sprite = BattleHudIconCatalog.GetBreakSlashSprite();
                        }

                        row.NameText.text = w.ReversesWeaponTriangle ? $"{w.DisplayName}(逆)" : w.DisplayName;
                        row.RightValueText.text = w.MinRange == w.MaxRange
                            ? $"{w.MinRange}格"
                            : $"{w.MinRange}~{w.MaxRange}格";
                    }
                    else if (entry.Item.Consumable != null)
                    {
                        row.IconImage.gameObject.SetActive(false);
                        row.BreakSlashImage.gameObject.SetActive(false);
                        row.NameText.text = entry.Item.Consumable.DisplayName;
                        row.RightValueText.text = $"{entry.Item.RemainingUses}/{entry.Item.Consumable.MaxUses}";
                    }
                }
                else
                {
                    row.Root.SetActive(true);
                    row.EquippedTag.text = string.Empty;
                    row.IconImage.gameObject.SetActive(false);
                    row.BreakSlashImage.gameObject.SetActive(false);
                    row.NameText.text = "— 空槽 —";
                    row.RightValueText.text = string.Empty;
                }
            }

            SelectInventoryRowForDisplay(currentInventory.Count > 0 ? defaultSelect : -1);
        }

        private void PopulateStatusAndCardTab(
            BattleUnit unit,
            BattleContext context,
            TerrainProfile terrain,
            CardInstance stagedCardForUnit)
        {
            if (stagedCardDetailText != null)
            {
                if (stagedCardForUnit != null && stagedCardForUnit.Profile != null)
                {
                    stagedCardDetailText.text =
                        $"{stagedCardForUnit.Profile.DisplayName}（费用 {stagedCardForUnit.Profile.EnergyCost}）\n{stagedCardForUnit.Profile.Description}";
                }
                else
                {
                    stagedCardDetailText.text = "当前未挂载待发单位技卡牌";
                }
            }

            if (fullStatusDetailText != null)
            {
                if (unit.Statuses == null || unit.Statuses.Count == 0)
                {
                    fullStatusDetailText.text = "当前无生效中的临时Buff / Debuff。";
                }
                else
                {
                    var sb = new StringBuilder();
                    for (int i = 0; i < unit.Statuses.Count; i++)
                    {
                        if (i > 0) sb.AppendLine();
                        sb.Append("• ").Append(FormatDetailedStatusLine(unit.Statuses[i]));
                    }

                    fullStatusDetailText.text = sb.ToString();
                }
            }

            if (terrainAuraDetailText != null)
            {
                var sb = new StringBuilder();
                sb.Append($"所在地形：{terrain.DisplayName}（物避+{terrain.PhysicalAvoidBonus}% / 魔避+{terrain.MagicalAvoidBonus}%）");
                if (context?.Map != null && context.Map.TryGetOverlay(unit.CurGrid, out TileOverlayInstance overlay))
                {
                    sb.Append($" · 覆盖[{overlay.Type}]");
                }

                if (context != null)
                {
                    List<TileAuraEntry> auras = PassiveRuleEvaluator.QueryTileAuras(context, unit.CurGrid);
                    if (auras.Count > 0)
                    {
                        sb.AppendLine();
                        for (int i = 0; i < auras.Count && i < 4; i++)
                        {
                            TileAuraEntry aura = auras[i];
                            string prefix = aura.Scope == PassiveScope.AuraAll
                                ? "[全]"
                                : aura.SourceFaction == Faction.Player ? "[友]" : "[敌]";
                            sb.Append(i > 0 ? "   " : "").Append($"{prefix}{aura.PassiveName}");
                        }
                    }
                }

                terrainAuraDetailText.text = sb.ToString();
            }
        }

        private void PopulateBottomOverview(BattleUnit unit)
        {
            if (statusOverviewBodyText == null)
            {
                return;
            }

            string summary = UnitInfoView.FormatStatusSummary(unit);
            if (unit.Shield > 0)
            {
                summary = string.IsNullOrEmpty(summary)
                    ? $"状态：护盾 +{unit.Shield}"
                    : $"护盾 +{unit.Shield} · {summary}";
            }

            statusOverviewBodyText.text = string.IsNullOrEmpty(summary)
                ? "状态正常：无特殊异常或临时属性增减。"
                : summary;
        }

        private static bool TryDescribeCommanderModifier(
            IBattleRuleModifier modifier,
            out string name,
            out string desc)
        {
            if (modifier is ArcherTrapRangePassive)
            {
                name = "猎手指挥：陷阱远投";
                desc = "所有带有【陷阱】标签的卡牌最大释放射程 +1。";
                return true;
            }

            if (modifier is MageFirstPurpleDiscountPassive)
            {
                name = "法师指挥：奥术节流";
                desc = "每回合首次打出紫色【单位技】卡牌时消耗能量 -1。";
                return true;
            }

            name = string.Empty;
            desc = string.Empty;
            return false;
        }

        private static string FormatDetailedStatusLine(UnitStatusInstance status)
        {
            string turns = status.IsPermanent || status.Scope == StatusScope.NextStrike
                ? status.Scope == StatusScope.NextStrike ? "下次战斗生效" : "永久"
                : $"剩余 {status.RemainingTurns} 回合";

            return status.Type switch
            {
                UnitStatusType.Shield => $"护盾 +{status.Value}（优先抵挡伤害 · {turns}）",
                UnitStatusType.Broken => $"破防（武器失效，无法反击 · {turns}）",
                UnitStatusType.Rooted => $"禁足（移动力降为 0 · {turns}）",
                UnitStatusType.Poisoned => $"中毒（回合开始受 {status.Value} 点伤害 · {turns}）",
                UnitStatusType.PercentMaxHpDot => $"流血（回合开始受最大HP {status.Value}% 伤害 · {turns}）",
                UnitStatusType.NextStrikeDamageBonus => $"下次攻击伤害 +{status.Value}",
                UnitStatusType.NextStrikeCritBonus => $"下次攻击必杀 +{status.Value}%",
                UnitStatusType.AttackSpeedBonus => $"攻速 {status.Value:+#;-#;0}（{turns}）",
                UnitStatusType.ApplyPoisonOnHit => $"下次命中附带中毒 {status.Value} 层",
                UnitStatusType.PAtkDelta => $"物攻 {status.Value:+#;-#;0}（{turns}）",
                UnitStatusType.MAtkDelta => $"魔攻 {status.Value:+#;-#;0}（{turns}）",
                UnitStatusType.PhyDefDelta => $"物防 {status.Value:+#;-#;0}（{turns}）",
                UnitStatusType.MagicDefDelta => $"魔防 {status.Value:+#;-#;0}（{turns}）",
                UnitStatusType.AllStatsDelta => $"全属性 {status.Value:+#;-#;0}（{turns}）",
                UnitStatusType.MovementDelta => $"移动力 {status.Value:+#;-#;0}（{turns}）",
                _ => $"{status.Type} {status.Value}（{turns}）"
            };
        }

        private void RefreshPassiveRowHighlights()
        {
            for (int i = 0; i < passiveRows.Count; i++)
            {
                if (passiveRows[i].Background != null)
                {
                    passiveRows[i].Background.color = i == selectedPassiveIndex
                        ? new Color(0.24f, 0.30f, 0.22f, 0.92f)
                        : new Color(0.08f, 0.13f, 0.17f, 0.65f);
                }
            }
        }

        private void RefreshInventoryRowHighlights()
        {
            for (int i = 0; i < inventoryRows.Count; i++)
            {
                bool occupied = i < currentInventory.Count;
                if (inventoryRows[i].Background != null)
                {
                    inventoryRows[i].Background.color = i == selectedInventoryIndex && occupied
                        ? new Color(0.26f, 0.30f, 0.18f, 0.94f)
                        : new Color(0.08f, 0.13f, 0.17f, 0.58f);
                }
            }
        }

        private void UpdateTabVisuals()
        {
            if (tabInventoryBg != null && tabInventoryLabel != null)
            {
                bool active = ActiveRightTab == 0;
                tabInventoryBg.color = active
                    ? new Color(0.26f, 0.29f, 0.18f, 0.96f)
                    : new Color(0.08f, 0.12f, 0.16f, 0.78f);
                tabInventoryLabel.color = active
                    ? new Color(0.99f, 0.92f, 0.68f, 1f)
                    : new Color(0.68f, 0.73f, 0.77f, 1f);
            }

            if (tabStatusBg != null && tabStatusLabel != null)
            {
                bool active = ActiveRightTab == 1;
                tabStatusBg.color = active
                    ? new Color(0.26f, 0.29f, 0.18f, 0.96f)
                    : new Color(0.08f, 0.12f, 0.16f, 0.78f);
                tabStatusLabel.color = active
                    ? new Color(0.99f, 0.92f, 0.68f, 1f)
                    : new Color(0.68f, 0.73f, 0.77f, 1f);
            }
        }

        private void SetStatCell(StatCell cell, string valueText, int delta, string tooltip)
        {
            if (cell == null)
            {
                return;
            }

            cell.TooltipContent = tooltip;
            if (cell.Value != null)
            {
                cell.Value.text = valueText;
                ApplyValueTint(cell.Value, delta);
            }

            if (cell.DeltaArrow != null)
            {
                if (delta > 0)
                {
                    cell.DeltaArrow.text = "▲";
                    cell.DeltaArrow.color = new Color(0.99f, 0.84f, 0.30f, 1f);
                }
                else if (delta < 0)
                {
                    cell.DeltaArrow.text = "▼";
                    cell.DeltaArrow.color = new Color(1.0f, 0.38f, 0.38f, 1f);
                }
                else
                {
                    cell.DeltaArrow.text = string.Empty;
                }
            }
        }

        private void ShowTooltip(StatCell cell)
        {
            if (cell == null || string.IsNullOrEmpty(cell.TooltipContent) || tooltipRoot == null || tooltipBodyText == null)
            {
                return;
            }

            tooltipBodyText.text = cell.TooltipContent;
            tooltipRoot.gameObject.SetActive(true);
        }

        private void HideTooltip()
        {
            if (tooltipRoot != null)
            {
                tooltipRoot.gameObject.SetActive(false);
            }
        }

        private void EnsureBuilt()
        {
            if (isBuilt && rootRect != null)
            {
                return;
            }

            rootRect = transform as RectTransform ?? gameObject.AddComponent<RectTransform>();
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;

            canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup == null)
            {
                canvasGroup = gameObject.AddComponent<CanvasGroup>();
            }

            safeFont = BattleHudIconCatalog.ResolveSafeFont();
            BuildHierarchy();
            isBuilt = true;
        }

        private void BuildHierarchy()
        {
            BuildTopLeftHeaderCard();
            BuildCombatStatsCard();
            BuildBaseStatsCard();
            BuildPassivesCard();
            BuildRightTabbedCard();
            BuildRightOverviewCard();
            BuildTooltipPopup();
        }

        private void BuildTopLeftHeaderCard()
        {
            RectTransform card = CreateFramedCard("DetailHeaderCard", rootRect, new Vector2(0f, 1f), new Vector2(22f, -18f), new Vector2(644f, 198f));

            // Header bar with clickable Q / E unit cycling
            GameObject headerGo = CreateUiObject("HeaderBar", card);
            var hRect = TopLeftRect(headerGo, Vector2.zero, new Vector2(644f, 38f));
            headerBarImage = headerGo.AddComponent<Image>();
            headerBarImage.sprite = BattleHudIconCatalog.GetFactionHeaderSprite();
            headerBarImage.raycastTarget = false;

            Button prevBtn = CreateHeaderCycleButton("PrevUnitBtn", hRect, new Vector2(10f, -4f), "≪ [Q]", () => onCycleUnitCallback?.Invoke(-1));
            headerUnitNameText = CreateText("UnitName", hRect, new Vector2(96f, -3f), new Vector2(360f, 32f), "角色名", 24f, TextAlignmentOptions.MidlineLeft, Color.white, FontStyles.Bold);
            Button nextBtn = CreateHeaderCycleButton("NextUnitBtn", hRect, new Vector2(544f, -4f), "[E] ≫", () => onCycleUnitCallback?.Invoke(1));
            _ = prevBtn;
            _ = nextBtn;

            // Class + Movement Type + Commander Badge
            GameObject moveGo = CreateUiObject("MoveIcon", card);
            TopLeftRect(moveGo, new Vector2(16f, -46f), new Vector2(22f, 22f));
            headerMoveTypeIcon = moveGo.AddComponent<Image>();
            headerMoveTypeIcon.preserveAspect = true;
            headerMoveTypeIcon.raycastTarget = false;

            headerClassText = CreateText("ClassName", card, new Vector2(44f, -43f), new Vector2(160f, 28f), "职业", 18f, TextAlignmentOptions.MidlineLeft, new Color(0.92f, 0.88f, 0.78f, 1f));

            headerCommanderBadge = CreateUiObject("CommanderBadge", card);
            TopLeftRect(headerCommanderBadge, new Vector2(210f, -45f), new Vector2(126f, 24f));
            GameObject crownGo = CreateUiObject("Crown", headerCommanderBadge.transform);
            TopLeftRect(crownGo, Vector2.zero, new Vector2(20f, 20f));
            headerCommanderCrown = crownGo.AddComponent<Image>();
            headerCommanderCrown.preserveAspect = true;
            headerCommanderCrown.raycastTarget = false;
            headerCommanderLabel = CreateText("CmdLabel", headerCommanderBadge.transform, new Vector2(24f, -1f), new Vector2(100f, 22f), "指挥官", 14.5f, TextAlignmentOptions.MidlineLeft, new Color(0.99f, 0.84f, 0.32f, 1f), FontStyles.Bold);
            headerCommanderBadge.SetActive(false);

            // HP + Faction
            CreateText("HpCaption", card, new Vector2(16f, -80f), new Vector2(36f, 24f), "HP", 16f, TextAlignmentOptions.MidlineLeft, new Color(0.72f, 0.77f, 0.81f, 1f));
            headerHpText = CreateText("HpValue", card, new Vector2(56f, -76f), new Vector2(196f, 40f), "25/25", 32f, TextAlignmentOptions.MidlineRight, Color.white, FontStyles.Bold | FontStyles.Italic);

            GameObject hpBgGo = CreateUiObject("HpBarBg", card);
            var hpBgRect = TopLeftRect(hpBgGo, new Vector2(16f, -122f), new Vector2(236f, 12f));
            Image hpBg = hpBgGo.AddComponent<Image>();
            hpBg.sprite = BattleHudIconCatalog.GetHpBarFrameSprite();
            hpBg.type = Image.Type.Sliced;
            hpBg.raycastTarget = false;

            GameObject hpFillGo = CreateUiObject("HpFill", hpBgRect);
            var hpFillRect = hpFillGo.GetComponent<RectTransform>();
            StretchRect(hpFillRect);
            hpFillRect.offsetMin = new Vector2(2f, 2f);
            hpFillRect.offsetMax = new Vector2(-2f, -2f);
            headerHpFill = hpFillGo.AddComponent<Image>();
            headerHpFill.type = Image.Type.Filled;
            headerHpFill.fillMethod = Image.FillMethod.Horizontal;
            headerHpFill.raycastTarget = false;

            headerFactionText = CreateText("FactionName", card, new Vector2(16f, -150f), new Vector2(220f, 28f), "我方军团", 17f, TextAlignmentOptions.MidlineLeft, new Color(0.84f, 0.82f, 0.74f, 1f));

            // Middle column: LV + EXP bar + Class Mastery bar + compact Move/Shield row
            CreateText("LvCap", card, new Vector2(274f, -74f), new Vector2(28f, 24f), "LV", 15f, TextAlignmentOptions.MidlineLeft, new Color(0.72f, 0.77f, 0.81f, 1f));
            headerLvText = CreateText("LvVal", card, new Vector2(302f, -74f), new Vector2(42f, 24f), "1", 20f, TextAlignmentOptions.MidlineLeft, Color.white, FontStyles.Bold);

            headerExpText = CreateText("ExpVal", card, new Vector2(350f, -74f), new Vector2(126f, 24f), "EXP 0/100", 14.5f, TextAlignmentOptions.MidlineRight, new Color(0.286f, 0.773f, 0.910f, 1f), FontStyles.Bold);
            headerExpText.gameObject.SetActive(false);

            headerExpBarRoot = CreateUiObject("ExpBarBg", card);
            var expBgRect = TopLeftRect(headerExpBarRoot, new Vector2(274f, -101f), new Vector2(202f, 8f));
            Image expBgImg = headerExpBarRoot.AddComponent<Image>();
            expBgImg.color = new Color(0.03f, 0.05f, 0.09f, 0.95f);
            expBgImg.raycastTarget = false;
            Outline expOutline = headerExpBarRoot.AddComponent<Outline>();
            expOutline.effectColor = new Color(0.83f, 0.69f, 0.22f, 0.45f);
            expOutline.effectDistance = new Vector2(1f, -1f);

            GameObject expFillGo = CreateUiObject("ExpFill", expBgRect);
            var expFillRect = expFillGo.GetComponent<RectTransform>();
            StretchRect(expFillRect);
            expFillRect.offsetMin = new Vector2(1f, 1f);
            expFillRect.offsetMax = new Vector2(-1f, -1f);
            headerExpBarFill = expFillGo.AddComponent<Image>();
            headerExpBarFill.sprite = BattleHudIconCatalog.GetSolidWhiteSprite();
            headerExpBarFill.type = Image.Type.Filled;
            headerExpBarFill.fillMethod = Image.FillMethod.Horizontal;
            headerExpBarFill.color = new Color(0.286f, 0.773f, 0.910f, 1f);
            headerExpBarFill.raycastTarget = false;

            for (int t = 1; t <= 9; t++)
            {
                GameObject tickGo = CreateUiObject($"Tick_{t}", expBgRect);
                var tr = tickGo.GetComponent<RectTransform>();
                float x = t / 10f;
                tr.anchorMin = new Vector2(x, 0f);
                tr.anchorMax = new Vector2(x, 1f);
                tr.offsetMin = new Vector2(-0.5f, 0f);
                tr.offsetMax = new Vector2(0.5f, 0f);
                Image ti = tickGo.AddComponent<Image>();
                ti.color = new Color(0.03f, 0.05f, 0.08f, 0.72f);
                ti.raycastTarget = false;
            }
            headerExpBarRoot.SetActive(false);

            headerMasteryRoot = CreateUiObject("MasterySection", card);
            TopLeftRect(headerMasteryRoot, new Vector2(274f, -118f), new Vector2(202f, 24f));
            CreateText("MasteryCap", headerMasteryRoot.transform, new Vector2(0f, -1f), new Vector2(58f, 22f), "职业精通", 13f, TextAlignmentOptions.MidlineLeft, new Color(0.72f, 0.77f, 0.81f, 1f));

            GameObject mBgGo = CreateUiObject("MasteryBarBg", headerMasteryRoot.transform);
            var mBgRect = TopLeftRect(mBgGo, new Vector2(62f, -8f), new Vector2(94f, 7f));
            Image mBgImg = mBgGo.AddComponent<Image>();
            mBgImg.color = new Color(0.03f, 0.05f, 0.09f, 0.95f);
            mBgImg.raycastTarget = false;
            headerMasteryOutline = mBgGo.AddComponent<Outline>();
            headerMasteryOutline.effectColor = new Color(0.36f, 0.84f, 0.54f, 0.35f);
            headerMasteryOutline.effectDistance = new Vector2(1f, -1f);

            GameObject mFillGo = CreateUiObject("MasteryFill", mBgRect);
            var mFillRect = mFillGo.GetComponent<RectTransform>();
            StretchRect(mFillRect);
            mFillRect.offsetMin = new Vector2(1f, 1f);
            mFillRect.offsetMax = new Vector2(-1f, -1f);
            headerMasteryFill = mFillGo.AddComponent<Image>();
            headerMasteryFill.sprite = BattleHudIconCatalog.GetSolidWhiteSprite();
            headerMasteryFill.type = Image.Type.Filled;
            headerMasteryFill.fillMethod = Image.FillMethod.Horizontal;
            headerMasteryFill.color = new Color(0.36f, 0.84f, 0.54f, 1f);
            headerMasteryFill.raycastTarget = false;

            headerMasteryText = CreateText("MasteryVal", headerMasteryRoot.transform, new Vector2(160f, 0f), new Vector2(42f, 24f), "0/60", 13f, TextAlignmentOptions.MidlineRight, new Color(0.36f, 0.84f, 0.54f, 1f), FontStyles.Bold);
            headerMasteryRoot.SetActive(false);

            CreateText("MoveCap", card, new Vector2(274f, -152f), new Vector2(46f, 28f), "移动", 15.5f, TextAlignmentOptions.MidlineLeft, new Color(0.72f, 0.77f, 0.81f, 1f));
            headerMoveValueText = CreateText("MoveVal", card, new Vector2(320f, -152f), new Vector2(40f, 28f), "4", 19f, TextAlignmentOptions.MidlineRight, Color.white, FontStyles.Bold);

            CreateText("ShieldCap", card, new Vector2(374f, -152f), new Vector2(46f, 28f), "护盾", 15.5f, TextAlignmentOptions.MidlineLeft, new Color(0.72f, 0.77f, 0.81f, 1f));
            headerShieldValueText = CreateText("ShieldVal", card, new Vector2(420f, -152f), new Vector2(56f, 28f), "0", 19f, TextAlignmentOptions.MidlineRight, Color.white, FontStyles.Bold);

            // Portrait Medallion
            GameObject portGo = CreateUiObject("PortraitMedallion", card);
            var portRect = TopLeftRect(portGo, new Vector2(494f, -46f), new Vector2(126f, 126f));
            headerPortraitRing = portGo.AddComponent<Image>();
            headerPortraitRing.sprite = BattleHudIconCatalog.GetPortraitFrameSprite();
            headerPortraitRing.preserveAspect = true;
            headerPortraitRing.raycastTarget = false;
            headerPortraitMonogram = CreateText("PortraitMono", portRect, new Vector2(0f, -14f), new Vector2(126f, 96f), "?", 52f, TextAlignmentOptions.Center, Color.white, FontStyles.Bold);
        }

        private void BuildCombatStatsCard()
        {
            RectTransform card = CreateFramedCard("CombatStatsCard", rootRect, new Vector2(0f, 1f), new Vector2(22f, -228f), new Vector2(312f, 310f));
            CreateText("Title", card, new Vector2(14f, -8f), new Vector2(160f, 26f), "战斗能力", 17f, TextAlignmentOptions.MidlineLeft, new Color(0.84f, 0.80f, 0.68f, 1f), FontStyles.Bold);
            CreateDivider(card, -38f, 284f);

            string[] leftNames = { "物攻", "攻速", "命中", "必杀", "射程" };
            string[] rightNames = { "耐物", "耐魔", "回避", "必避", "克制" };

            for (int row = 0; row < 5; row++)
            {
                float y = -52f - row * 48f;
                combatStatCells[row] = CreateStatCell(card, new Vector2(14f, y), leftNames[row], out TMP_Text leftLabel);
                if (row == 0) atkLabelText = leftLabel;

                combatStatCells[5 + row] = CreateStatCell(card, new Vector2(164f, y), rightNames[row], out _);
            }
        }

        private void BuildBaseStatsCard()
        {
            RectTransform card = CreateFramedCard("BaseStatsCard", rootRect, new Vector2(0f, 1f), new Vector2(22f, -550f), new Vector2(312f, 248f));
            CreateText("Title", card, new Vector2(14f, -8f), new Vector2(130f, 26f), "基本能力", 17f, TextAlignmentOptions.MidlineLeft, new Color(0.84f, 0.80f, 0.68f, 1f), FontStyles.Bold);
            CreateText("RatingCap", card, new Vector2(150f, -8f), new Vector2(88f, 26f), "综合能力", 15f, TextAlignmentOptions.MidlineRight, new Color(0.72f, 0.77f, 0.81f, 1f));
            totalRatingValueText = CreateText("RatingVal", card, new Vector2(242f, -8f), new Vector2(56f, 26f), "0", 19f, TextAlignmentOptions.MidlineRight, new Color(0.99f, 0.88f, 0.46f, 1f), FontStyles.Bold);
            CreateDivider(card, -38f, 284f);

            string[] leftNames = { "力量", "魔力", "速度", "技巧" };
            string[] rightNames = { "防守", "魔防", "幸运", "体力" };

            for (int row = 0; row < 4; row++)
            {
                float y = -52f - row * 46f;
                baseStatCells[row] = CreateStatCell(card, new Vector2(14f, y), leftNames[row], out _);
                baseStatCells[4 + row] = CreateStatCell(card, new Vector2(164f, y), rightNames[row], out _);
            }
        }

        private void BuildPassivesCard()
        {
            RectTransform card = CreateFramedCard("PassivesCard", rootRect, new Vector2(0f, 1f), new Vector2(346f, -228f), new Vector2(320f, 570f));
            CreateText("Title", card, new Vector2(14f, -8f), new Vector2(140f, 26f), "特技", 17f, TextAlignmentOptions.MidlineLeft, new Color(0.84f, 0.80f, 0.68f, 1f), FontStyles.Bold);
            CreateDivider(card, -38f, 292f);

            for (int i = 0; i < MaxPassiveRows; i++)
            {
                int index = i;
                GameObject rowGo = CreateUiObject($"PassiveRow_{i}", card);
                TopLeftRect(rowGo, new Vector2(12f, -54f - i * 42f), new Vector2(296f, 36f));

                Image bg = rowGo.AddComponent<Image>();
                bg.color = new Color(0.08f, 0.13f, 0.17f, 0.65f);
                bg.raycastTarget = true;

                GameObject dotGo = CreateUiObject("Dot", rowGo.transform);
                TopLeftRect(dotGo, new Vector2(10f, -11f), new Vector2(14f, 14f));
                Image dot = dotGo.AddComponent<Image>();
                dot.color = Color.white;
                dot.raycastTarget = false;

                TMP_Text nameTxt = CreateText("Name", rowGo.transform, new Vector2(32f, -4f), new Vector2(168f, 28f), string.Empty, 16.5f, TextAlignmentOptions.MidlineLeft, Color.white);
                TMP_Text tagTxt = CreateText("Tag", rowGo.transform, new Vector2(204f, -4f), new Vector2(82f, 28f), string.Empty, 13.5f, TextAlignmentOptions.MidlineRight, new Color(0.75f, 0.85f, 0.92f, 1f));

                PointerHoverRelay relay = rowGo.AddComponent<PointerHoverRelay>();
                relay.Bind(
                    enter: () => SelectPassiveRowForDisplay(index),
                    click: () => SelectPassiveRowForDisplay(index));

                passiveRows.Add(new PassiveRowUi
                {
                    Root = rowGo,
                    Background = bg,
                    CategoryDot = dot,
                    NameText = nameTxt,
                    TagText = tagTxt
                });
            }

            passiveGroupDividers[0] = CreateDivider(card, -138f, 292f);
            passiveGroupDividers[1] = CreateDivider(card, -222f, 292f);
            passiveGroupDividers[0].gameObject.SetActive(false);
            passiveGroupDividers[1].gameObject.SetActive(false);

            // Embedded Passive Detail Box at bottom of 特技 card
            RectTransform detailBox = CreateFramedCard("PassiveDetailBox", card, new Vector2(0f, 1f), new Vector2(12f, -402f), new Vector2(296f, 154f));
            passiveDetailTitleText = CreateText("PassiveDetailTitle", detailBox, new Vector2(12f, -8f), new Vector2(272f, 26f), "暂无特技", 17f, TextAlignmentOptions.MidlineLeft, new Color(0.99f, 0.88f, 0.46f, 1f), FontStyles.Bold);
            passiveDetailMetaText = CreateText("PassiveDetailMeta", detailBox, new Vector2(12f, -36f), new Vector2(272f, 22f), string.Empty, 13.5f, TextAlignmentOptions.MidlineLeft, new Color(0.68f, 0.86f, 0.96f, 1f));
            passiveDetailDescText = CreateWrappedText("PassiveDetailDesc", detailBox, new Vector2(12f, -64f), new Vector2(272f, 82f), string.Empty, 15f, new Color(0.93f, 0.94f, 0.92f, 1f));
        }

        private void BuildRightTabbedCard()
        {
            RectTransform card = CreateFramedCard("RightTabbedCard", rootRect, new Vector2(1f, 1f), new Vector2(-22f, -18f), new Vector2(460f, 550f));

            // Tab Buttons + Close Button
            CreateTabButton("TabInventoryBtn", card, new Vector2(12f, -10f), new Vector2(138f, 32f), "持有物品", out tabInventoryButton, out tabInventoryBg, out tabInventoryLabel);
            tabInventoryButton.onClick.AddListener(() => SetRightTab(0));

            CreateTabButton("TabStatusBtn", card, new Vector2(156f, -10f), new Vector2(138f, 32f), "状态与卡牌", out tabStatusButton, out tabStatusBg, out tabStatusLabel);
            tabStatusButton.onClick.AddListener(() => SetRightTab(1));

            CreateText("TabHint", card, new Vector2(300f, -13f), new Vector2(78f, 26f), "[← / →]", 13.5f, TextAlignmentOptions.MidlineRight, new Color(0.72f, 0.77f, 0.81f, 1f));

            CreateTabButton("CloseBtn", card, new Vector2(384f, -10f), new Vector2(64f, 32f), "× 关闭", out Button closeBtn, out Image closeBg, out TMP_Text closeLabel);
            closeBg.color = new Color(0.40f, 0.14f, 0.16f, 0.92f);
            closeLabel.color = new Color(1f, 0.86f, 0.84f, 1f);
            closeBtn.onClick.AddListener(() => onCloseCallback?.Invoke());

            CreateDivider(card, -48f, 436f);

            // Tab 0: Inventory
            inventoryTabRoot = CreateUiObject("InventoryTabRoot", card);
            var invRect = TopLeftRect(inventoryTabRoot, new Vector2(0f, -52f), new Vector2(460f, 498f));

            CreateText("InvColName", invRect, new Vector2(16f, -4f), new Vector2(200f, 24f), "持有物品", 14.5f, TextAlignmentOptions.MidlineLeft, new Color(0.72f, 0.77f, 0.81f, 1f));
            CreateText("InvColStat", invRect, new Vector2(346f, -4f), new Vector2(96f, 24f), "射程 / 次数", 14.5f, TextAlignmentOptions.MidlineRight, new Color(0.72f, 0.77f, 0.81f, 1f));

            for (int i = 0; i < MaxInventoryRows; i++)
            {
                int index = i;
                GameObject rowGo = CreateUiObject($"InvRow_{i}", invRect);
                TopLeftRect(rowGo, new Vector2(14f, -34f - i * 50f), new Vector2(432f, 44f));

                Image bg = rowGo.AddComponent<Image>();
                bg.color = new Color(0.08f, 0.13f, 0.17f, 0.58f);
                bg.raycastTarget = true;

                TMP_Text eqTag = CreateText("EqTag", rowGo.transform, new Vector2(6f, -8f), new Vector2(22f, 28f), string.Empty, 15f, TextAlignmentOptions.Center, new Color(0.99f, 0.84f, 0.30f, 1f), FontStyles.Bold);

                GameObject iconGo = CreateUiObject("WeaponIcon", rowGo.transform);
                var iconRect = TopLeftRect(iconGo, new Vector2(32f, -8f), new Vector2(28f, 28f));
                Image iconImg = iconGo.AddComponent<Image>();
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;

                GameObject slashGo = CreateUiObject("BreakSlash", iconRect);
                StretchRect(slashGo.GetComponent<RectTransform>());
                Image slashImg = slashGo.AddComponent<Image>();
                slashImg.preserveAspect = true;
                slashImg.raycastTarget = false;
                slashGo.SetActive(false);

                TMP_Text nameTxt = CreateText("Name", rowGo.transform, new Vector2(68f, -8f), new Vector2(256f, 28f), string.Empty, 17.5f, TextAlignmentOptions.MidlineLeft, Color.white);
                TMP_Text rightTxt = CreateText("RightVal", rowGo.transform, new Vector2(328f, -8f), new Vector2(94f, 28f), string.Empty, 16f, TextAlignmentOptions.MidlineRight, new Color(0.86f, 0.88f, 0.90f, 1f));

                PointerHoverRelay relay = rowGo.AddComponent<PointerHoverRelay>();
                relay.Bind(
                    enter: () => { if (index < currentInventory.Count) SelectInventoryRowForDisplay(index); },
                    click: () => { if (index < currentInventory.Count) SelectInventoryRowForDisplay(index); });

                inventoryRows.Add(new InventoryRowUi
                {
                    Root = rowGo,
                    Background = bg,
                    EquippedTag = eqTag,
                    IconImage = iconImg,
                    BreakSlashImage = slashImg,
                    NameText = nameTxt,
                    RightValueText = rightTxt
                });
            }

            RectTransform itemBox = CreateFramedCard("ItemDetailBox", invRect, new Vector2(0f, 1f), new Vector2(14f, -304f), new Vector2(432f, 178f));
            itemDetailTitleText = CreateText("ItemTitle", itemBox, new Vector2(14f, -10f), new Vector2(260f, 28f), string.Empty, 18f, TextAlignmentOptions.MidlineLeft, new Color(0.99f, 0.94f, 0.80f, 1f), FontStyles.Bold);
            itemDetailTagText = CreateText("ItemTag", itemBox, new Vector2(276f, -10f), new Vector2(142f, 28f), string.Empty, 14.5f, TextAlignmentOptions.MidlineRight, Color.white, FontStyles.Bold);
            itemDetailStatsText = CreateWrappedText("ItemStats", itemBox, new Vector2(14f, -46f), new Vector2(404f, 52f), string.Empty, 15.5f, new Color(0.88f, 0.92f, 0.96f, 1f));
            itemDetailDescText = CreateWrappedText("ItemDesc", itemBox, new Vector2(14f, -106f), new Vector2(404f, 64f), string.Empty, 14.5f, new Color(0.76f, 0.81f, 0.85f, 1f));

            // Tab 1: Status & Staged Card & Terrain Auras
            statusTabRoot = CreateUiObject("StatusTabRoot", card);
            var stRect = TopLeftRect(statusTabRoot, new Vector2(0f, -52f), new Vector2(460f, 498f));

            CreateText("CardHdr", stRect, new Vector2(16f, -8f), new Vector2(200f, 24f), "待发单位技卡牌", 15.5f, TextAlignmentOptions.MidlineLeft, new Color(0.84f, 0.80f, 0.68f, 1f), FontStyles.Bold);
            stagedCardDetailText = CreateWrappedText("StagedCardText", stRect, new Vector2(16f, -36f), new Vector2(428f, 74f), string.Empty, 15f, new Color(0.86f, 0.92f, 1f, 1f));
            CreateDivider(stRect, -118f, 428f);

            CreateText("StatusHdr", stRect, new Vector2(16f, -126f), new Vector2(200f, 24f), "临时状态明细", 15.5f, TextAlignmentOptions.MidlineLeft, new Color(0.84f, 0.80f, 0.68f, 1f), FontStyles.Bold);
            fullStatusDetailText = CreateWrappedText("FullStatusText", stRect, new Vector2(16f, -154f), new Vector2(428f, 186f), string.Empty, 15f, new Color(0.97f, 0.88f, 0.62f, 1f));
            CreateDivider(stRect, -348f, 428f);

            CreateText("TerrainHdr", stRect, new Vector2(16f, -356f), new Vector2(200f, 24f), "脚下地形与光环", 15.5f, TextAlignmentOptions.MidlineLeft, new Color(0.84f, 0.80f, 0.68f, 1f), FontStyles.Bold);
            terrainAuraDetailText = CreateWrappedText("TerrainAuraText", stRect, new Vector2(16f, -384f), new Vector2(428f, 100f), string.Empty, 15f, new Color(0.76f, 0.94f, 0.84f, 1f));

            statusTabRoot.SetActive(false);
        }

        private void BuildRightOverviewCard()
        {
            RectTransform card = CreateFramedCard("RightOverviewCard", rootRect, new Vector2(1f, 1f), new Vector2(-22f, -580f), new Vector2(460f, 218f));
            CreateText("StatusCap", card, new Vector2(16f, -10f), new Vector2(200f, 24f), "当前状态速览", 16f, TextAlignmentOptions.MidlineLeft, new Color(0.84f, 0.80f, 0.68f, 1f), FontStyles.Bold);
            statusOverviewBodyText = CreateWrappedText("StatusOverview", card, new Vector2(16f, -38f), new Vector2(428f, 64f), string.Empty, 15f, new Color(0.97f, 0.85f, 0.50f, 1f));

            CreateDivider(card, -110f, 428f);

            CreateText("TriangleCap", card, new Vector2(16f, -118f), new Vector2(200f, 24f), "武器克制速查", 16f, TextAlignmentOptions.MidlineLeft, new Color(0.84f, 0.80f, 0.68f, 1f), FontStyles.Bold);
            CreateWrappedText(
                "TriangleBody",
                card,
                new Vector2(16f, -146f),
                new Vector2(428f, 60f),
                "<color=#EB474D>红(剑/书)</color> ＞ <color=#3DCC70>绿(斧/弓)</color> ＞ <color=#4DA3FA>蓝(枪/弩)</color> ＞ <color=#EB474D>红</color>\n克制：伤害 +2 / 命中 +20 / 触发破防（逆武器反克且×2）",
                14.5f,
                new Color(0.86f, 0.89f, 0.92f, 1f));
        }

        private void BuildTooltipPopup()
        {
            tooltipRoot = CreateFramedCard("StatTooltipPopup", rootRect, new Vector2(0f, 1f), new Vector2(680f, -228f), new Vector2(310f, 108f));
            foreach (Graphic g in tooltipRoot.GetComponentsInChildren<Graphic>(true))
            {
                g.raycastTarget = false;
            }

            tooltipBodyText = CreateWrappedText("TooltipBody", tooltipRoot, new Vector2(14f, -12f), new Vector2(282f, 84f), string.Empty, 15f, new Color(0.96f, 0.95f, 0.88f, 1f));
            tooltipRoot.gameObject.SetActive(false);
        }

        private StatCell CreateStatCell(
            RectTransform parent,
            Vector2 pos,
            string labelText,
            out TMP_Text labelTmp)
        {
            GameObject go = CreateUiObject($"Stat_{labelText}", parent);
            RectTransform rect = TopLeftRect(go, pos, new Vector2(134f, 32f));

            // Invisible hit surface for pointer hover tooltips
            Image hitBg = go.AddComponent<Image>();
            hitBg.color = new Color(1f, 1f, 1f, 0.001f);
            hitBg.raycastTarget = true;

            labelTmp = CreateText("Lbl", rect, new Vector2(0f, -2f), new Vector2(54f, 28f), labelText, 16.5f, TextAlignmentOptions.MidlineLeft, new Color(0.73f, 0.78f, 0.82f, 1f));
            TMP_Text valTmp = CreateText("Val", rect, new Vector2(56f, -2f), new Vector2(58f, 28f), "0", 19f, TextAlignmentOptions.MidlineRight, Color.white, FontStyles.Bold);
            TMP_Text arrowTmp = CreateText("Arr", rect, new Vector2(116f, -4f), new Vector2(18f, 24f), string.Empty, 13f, TextAlignmentOptions.Center, Color.yellow, FontStyles.Bold);

            var cell = new StatCell
            {
                Root = rect,
                Label = labelTmp,
                Value = valTmp,
                DeltaArrow = arrowTmp
            };

            PointerHoverRelay relay = go.AddComponent<PointerHoverRelay>();
            relay.Bind(
                enter: () => ShowTooltip(cell),
                exit: HideTooltip);
            return cell;
        }

        private RectTransform CreateFramedCard(
            string name,
            Transform parent,
            Vector2 cornerAnchor,
            Vector2 anchoredPos,
            Vector2 size)
        {
            GameObject cardGo = CreateUiObject(name, parent);
            var rect = cardGo.GetComponent<RectTransform>();
            rect.anchorMin = cornerAnchor;
            rect.anchorMax = cornerAnchor;
            rect.pivot = cornerAnchor;
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;

            Image bg = cardGo.AddComponent<Image>();
            bg.sprite = GetOrCreateFramedCardSprite();
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.055f, 0.10f, 0.13f, 0.94f);
            bg.raycastTarget = true;
            return rect;
        }

        private Button CreateHeaderCycleButton(
            string name,
            Transform parent,
            Vector2 pos,
            string text,
            Action onClick)
        {
            GameObject go = CreateUiObject(name, parent);
            TopLeftRect(go, pos, new Vector2(86f, 30f));
            Image bg = go.AddComponent<Image>();
            bg.color = new Color(1f, 1f, 1f, 0.10f);
            bg.raycastTarget = true;
            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = bg;
            btn.onClick.AddListener(() => onClick?.Invoke());
            CreateText("Label", go.transform, Vector2.zero, new Vector2(86f, 30f), text, 14.5f, TextAlignmentOptions.Center, new Color(0.95f, 0.90f, 0.72f, 1f), FontStyles.Bold);
            return btn;
        }

        private void CreateTabButton(
            string name,
            Transform parent,
            Vector2 pos,
            Vector2 size,
            string text,
            out Button button,
            out Image background,
            out TMP_Text label)
        {
            GameObject go = CreateUiObject(name, parent);
            TopLeftRect(go, pos, size);
            background = go.AddComponent<Image>();
            background.sprite = GetOrCreateFramedCardSprite();
            background.type = Image.Type.Sliced;
            background.raycastTarget = true;

            button = go.AddComponent<Button>();
            button.targetGraphic = background;
            label = CreateText("Label", go.transform, Vector2.zero, size, text, 15.5f, TextAlignmentOptions.Center, Color.white, FontStyles.Bold);
        }

        private Image CreateDivider(Transform parent, float posY, float width)
        {
            GameObject go = CreateUiObject("GoldDivider", parent);
            TopLeftRect(go, new Vector2(14f, posY), new Vector2(width, 2f));
            Image img = go.AddComponent<Image>();
            img.sprite = BattleHudIconCatalog.GetHorizontalDividerSprite();
            img.color = new Color(0.68f, 0.58f, 0.36f, 0.80f);
            img.raycastTarget = false;
            return img;
        }

        private TMP_Text CreateText(
            string name,
            Transform parent,
            Vector2 anchoredPos,
            Vector2 size,
            string text,
            float fontSize,
            TextAlignmentOptions alignment,
            Color color,
            FontStyles style = FontStyles.Normal)
        {
            GameObject go = CreateUiObject(name, parent);
            TopLeftRect(go, anchoredPos, size);
            go.AddComponent<CanvasRenderer>();
            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            if (safeFont != null)
            {
                tmp.font = safeFont;
            }

            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.alignment = alignment;
            tmp.color = color;
            tmp.enableWordWrapping = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            return tmp;
        }

        private TMP_Text CreateWrappedText(
            string name,
            Transform parent,
            Vector2 anchoredPos,
            Vector2 size,
            string text,
            float fontSize,
            Color color)
        {
            GameObject go = CreateUiObject(name, parent);
            TopLeftRect(go, anchoredPos, size);
            go.AddComponent<CanvasRenderer>();
            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            if (safeFont != null)
            {
                tmp.font = safeFont;
            }

            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = TextAlignmentOptions.TopLeft;
            tmp.color = color;
            tmp.enableWordWrapping = true;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static string BuildBaseTip(string title, int baseValue, int delta)
        {
            return delta == 0
                ? $"{title}\n基本值 {baseValue}"
                : $"{title}\n基本值 {baseValue}   赋予 {delta:+#;-#;0}";
        }

        private static string FormatColorName(WeaponTriangleColor color)
        {
            return color switch
            {
                WeaponTriangleColor.Red => "红",
                WeaponTriangleColor.Green => "绿",
                WeaponTriangleColor.Blue => "蓝",
                _ => "无"
            };
        }

        private static void ApplyValueTint(TMP_Text text, int delta)
        {
            if (text == null)
            {
                return;
            }

            if (delta > 0)
            {
                text.color = new Color(0.99f, 0.88f, 0.42f, 1f);
            }
            else if (delta < 0)
            {
                text.color = new Color(1.0f, 0.46f, 0.46f, 1f);
            }
            else
            {
                text.color = Color.white;
            }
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

        private static GameObject CreateUiObject(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static RectTransform TopLeftRect(GameObject go, Vector2 anchoredPos, Vector2 size)
        {
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;
            return rect;
        }

        private static void StretchRect(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static Sprite GetOrCreateFramedCardSprite()
        {
            if (cachedCardFrameSprite != null)
            {
                return cachedCardFrameSprite;
            }

            const int size = 16;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "FortuneWeaveDetailCardFrame",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point
            };

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool border = x == 0 || y == 0 || x == size - 1 || y == size - 1;
                    tex.SetPixel(
                        x,
                        y,
                        border
                            ? new Color(0.68f, 0.58f, 0.38f, 0.96f)
                            : Color.white);
                }
            }

            tex.Apply();
            cachedCardFrameSprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(2f, 2f, 2f, 2f));
            return cachedCardFrameSprite;
        }
    }
}
