using System.Collections.Generic;
using FE.Core;
using FE.Core.Config;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// Fortune's Weave-inspired top-left compact unit dossier card.
    /// Shows faction header, movement type & class, level, HP bar + shield,
    /// compact 6-stat grid, equipped weapon diamond + Break slash, portrait placeholder,
    /// detail hotkey hint, and collapsible status/passive strips above TerrainInfoView.
    /// </summary>
    public class UnitInfoView : MonoBehaviour
    {
        private const float PanelWidth = 436f;
        private const float BasePanelHeight = 254f;
        private const float ExtraStripHeight = 28f;
        private const float TopMarginY = 18f;
        private const float LeftMarginX = 18f;

        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private TMP_Text m_UnitName;
        [SerializeField] private TMP_Text m_OccupationName;
        [SerializeField] private TMP_Text m_Lv;
        [SerializeField] private TMP_Text m_HP;
        [SerializeField] private TMP_Text m_ATKLabel;
        [SerializeField] private TMP_Text m_ATK;
        [SerializeField] private TMP_Text m_Hit;
        [SerializeField] private TMP_Text m_PDEF;
        [SerializeField] private TMP_Text m_MDEF;
        [SerializeField] private TMP_Text m_SPDLabel;
        [SerializeField] private TMP_Text m_SPD;
        [SerializeField] private TMP_Text m_StatusSummary;
        [SerializeField] private TMP_Text m_PassiveSummary;

        private RectTransform panelRect;
        private RectTransform fwRoot;
        private Image factionHeaderImage;
        private Image movementTypeIcon;
        private GameObject commanderBadgeRoot;
        private Image commanderCrownIcon;
        private Image hpBarFillImage;
        private TMP_Text expValueText;
        private GameObject expBarBgRoot;
        private Image expBarFillImage;
        private GameObject shieldPillRoot;
        private TMP_Text shieldValueText;
        private TMP_Text movementValueText;
        private Image weaponDiamondImage;
        private Image weaponBreakSlashImage;
        private TMP_Text weaponNameText;
        private TMP_Text weaponRangeText;
        private Image portraitRingImage;
        private TMP_Text portraitMonogramText;
        private TMP_Text portraitFactionText;
        private TMP_Text detailHintText;
        private TMP_FontAsset safeFont;
        private bool isBuilt;
        private TMP_Text lootLine;
        private BattleMapEventState mapEvents;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private TMP_Text aiDebugLine;
        private BattleUnit displayedUnit;

        internal bool RefreshAiDebug()
        {
            if (!IsVisible || displayedUnit == null || panelRect == null) return false;
            float previousHeight = panelRect.sizeDelta.y;
            ApplyBottomStrips(displayedUnit);
            return !Mathf.Approximately(previousHeight, panelRect.sizeDelta.y);
        }
#endif

        public bool IsVisible { get; private set; }
        public RectTransform PanelRect => panelRect != null ? panelRect : (transform as RectTransform);
        public TMP_Text StatusSummaryText => m_StatusSummary;
        public TMP_Text PassiveSummaryText => m_PassiveSummary;

        public string AttackLabelText => m_ATKLabel != null ? m_ATKLabel.text : string.Empty;
        public string WeaponNameText => weaponNameText != null ? weaponNameText.text : string.Empty;
        public string MovementText => movementValueText != null ? movementValueText.text : string.Empty;
        public string ShieldText => shieldValueText != null ? shieldValueText.text : string.Empty;
        public Image WeaponIconImage => weaponDiamondImage;
        public bool IsBrokenIconVisible => weaponBreakSlashImage != null && weaponBreakSlashImage.gameObject.activeSelf;
        public bool IsCommanderBadgeVisible => commanderBadgeRoot != null && commanderBadgeRoot.activeSelf;

        private void Awake()
        {
            EnsureBuilt();
            Hide();
        }

        public void Show(BattleUnit unit)
        {
            Show(unit, null);
        }

        public void Show(BattleUnit unit, BattleMap map) => Show(unit, map, null);

        internal void Show(BattleUnit unit, BattleMap map, BattleMapEventState events)
        {
            mapEvents = events;
            if (unit == null || !unit.IsOnBoard)
            {
                Hide();
                return;
            }

            EnsureBuilt();

            TerrainProfile terrain =
                map != null && map.IsInside(unit.CurGrid)
                    ? map.GetTerrain(unit.CurGrid)
                    : TerrainCatalog.Get(TerrainType.Plain);

            ApplyHeaderAndIdentity(unit);
            ApplyHpAndShield(unit);
            ApplyCompactStats(unit, terrain);
            ApplyWeaponRow(unit);
            ApplyPortraitPlaceholder(unit);
            ApplyBottomStrips(unit);

            SetVisible(true);
        }

        public void Hide()
        {
            EnsureBuilt();
            SetVisible(false);
        }

        public static string FormatPassiveSummary(BattleUnit unit)
        {
            if (unit?.AllPassiveIds == null || unit.AllPassiveIds.Count == 0 || !Config.IsLoaded)
            {
                return string.Empty;
            }

            var names = new List<string>(unit.AllPassiveIds.Count);
            for (int i = 0; i < unit.AllPassiveIds.Count; i++)
            {
                if (Config.Passive.TryGet(unit.AllPassiveIds[i], out PassiveConfig cfg) &&
                    !string.IsNullOrEmpty(cfg.Name))
                {
                    names.Add(cfg.Name);
                }
            }

            return names.Count == 0
                ? string.Empty
                : $"特技：{string.Join(" · ", names)}";
        }

        public static string FormatStatusSummary(BattleUnit unit)
        {
            if (unit?.Statuses == null || unit.Statuses.Count == 0)
            {
                return string.Empty;
            }

            var parts = new List<string>();
            for (int i = 0; i < unit.Statuses.Count; i++)
            {
                UnitStatusInstance status = unit.Statuses[i];
                if (status.Type == UnitStatusType.Shield ||
                    (status.Type == UnitStatusType.MovementDelta && status.Value == 0))
                {
                    continue;
                }

                string turnSuffix = status.IsPermanent || status.Scope == StatusScope.NextStrike
                    ? string.Empty
                    : $"({status.RemainingTurns}回合)";

                string entry = status.Type switch
                {
                    UnitStatusType.Rooted => $"禁足{turnSuffix}",
                    UnitStatusType.PercentMaxHpDot => $"流血{status.Value}%{turnSuffix}",
                    UnitStatusType.Poisoned => $"中毒{status.Value}{turnSuffix}",
                    UnitStatusType.NextStrikeDamageBonus => $"下次攻击+{status.Value}",
                    UnitStatusType.NextStrikeCritBonus => $"下次暴击+{status.Value}%",
                    UnitStatusType.AttackSpeedBonus => $"攻速+{status.Value}{turnSuffix}",
                    UnitStatusType.ApplyPoisonOnHit => $"下次攻击淬毒({status.Value})",
                    UnitStatusType.Broken => "破防(无法反击)",
                    UnitStatusType.PAtkDelta when status.Value >= 0 => $"物攻+{status.Value}{turnSuffix}",
                    UnitStatusType.PAtkDelta => $"物攻{status.Value}{turnSuffix}",
                    UnitStatusType.MAtkDelta when status.Value >= 0 => $"魔攻+{status.Value}{turnSuffix}",
                    UnitStatusType.MAtkDelta => $"魔攻{status.Value}{turnSuffix}",
                    UnitStatusType.PhyDefDelta when status.Value >= 0 => $"物防+{status.Value}{turnSuffix}",
                    UnitStatusType.PhyDefDelta => $"物防{status.Value}{turnSuffix}",
                    UnitStatusType.MagicDefDelta when status.Value >= 0 => $"魔防+{status.Value}{turnSuffix}",
                    UnitStatusType.MagicDefDelta => $"魔防{status.Value}{turnSuffix}",
                    UnitStatusType.AllStatsDelta when status.Value >= 0 => $"全属性+{status.Value}{turnSuffix}",
                    UnitStatusType.AllStatsDelta => $"全属性{status.Value}{turnSuffix}",
                    UnitStatusType.MovementDelta when status.Value > 0 => $"移动+{status.Value}{turnSuffix}",
                    UnitStatusType.MovementDelta when status.Value < 0 => $"移动{status.Value}{turnSuffix}",
                    _ => string.Empty
                };

                if (!string.IsNullOrEmpty(entry))
                {
                    parts.Add(entry);
                }
            }

            return parts.Count == 0
                ? string.Empty
                : $"状态：{string.Join(" · ", parts)}";
        }

        private void ApplyHeaderAndIdentity(BattleUnit unit)
        {
            if (factionHeaderImage != null)
            {
                factionHeaderImage.color = unit.Fac == Faction.Player
                    ? new Color(0.11f, 0.34f, 0.56f, 0.96f)
                    : new Color(0.52f, 0.13f, 0.17f, 0.96f);
            }

            SetText(m_UnitName, unit.DisplayName);
            SetText(m_OccupationName, unit.UnitClass != null ? unit.UnitClass.DisplayName : string.Empty);
            SetText(m_Lv, unit.Level.ToString());

            bool showExp = unit.Fac == Faction.Player && unit.HasBattleProgression;
            if (expValueText != null)
            {
                expValueText.gameObject.SetActive(showExp);
                if (showExp)
                {
                    expValueText.text = $"EXP {unit.CurrentExp}";
                }
            }
            if (expBarBgRoot != null)
            {
                expBarBgRoot.SetActive(showExp);
            }
            if (showExp && expBarFillImage != null)
            {
                expBarFillImage.fillAmount = Mathf.Clamp01(unit.CurrentExp / 100f);
            }

            if (movementTypeIcon != null)
            {
                movementTypeIcon.sprite = BattleHudIconCatalog.GetMovementTypeSprite(unit.MovementType);
            }

            bool isImportant = unit.IsCommander || unit.IsBoss;
            if (commanderBadgeRoot != null)
            {
                commanderBadgeRoot.SetActive(isImportant);
                if (isImportant && commanderCrownIcon != null)
                {
                    commanderCrownIcon.sprite = BattleHudIconCatalog.GetCommanderCrownSprite(unit.Fac == Faction.Enemy);
                }
            }
        }

        private void ApplyHpAndShield(BattleUnit unit)
        {
            int maxHp = Mathf.Max(1, unit.BaseStats.MaxHP);
            float ratio = Mathf.Clamp01(unit.CurHP / (float)maxHp);

            if (hpBarFillImage != null)
            {
                hpBarFillImage.fillAmount = ratio;
                hpBarFillImage.color = unit.Fac == Faction.Player
                    ? new Color(0.18f, 0.72f, 1.0f, 1f)
                    : new Color(0.92f, 0.25f, 0.25f, 1f);
            }

            SetText(m_HP, $"{unit.CurHP}/{unit.BaseStats.MaxHP}");

            bool hasShield = unit.Shield > 0;
            if (shieldPillRoot != null)
            {
                shieldPillRoot.SetActive(hasShield);
            }

            if (shieldValueText != null)
            {
                shieldValueText.text = hasShield ? $"+{unit.Shield}" : string.Empty;
            }
        }

        private void ApplyCompactStats(BattleUnit unit, TerrainProfile terrain)
        {
            WeaponProfile weapon = unit.EquippedWeapon;
            bool isMagical = weapon != null && weapon.DamageType == DamageType.Magical;
            int allStatsDelta = unit.GetStatusSum(UnitStatusType.AllStatsDelta);

            SetText(m_ATKLabel, isMagical ? "魔攻" : "物攻");
            SetText(m_ATK, unit.GetAttackPower(terrain).ToString());
            int atkDelta = allStatsDelta + unit.GetStatusSum(isMagical ? UnitStatusType.MAtkDelta : UnitStatusType.PAtkDelta);
            ApplyStatTint(m_ATK, atkDelta);

            SetText(m_Hit, unit.GetPanelHit().ToString());
            ApplyStatTint(m_Hit, allStatsDelta);

            SetText(m_PDEF, unit.GetEffectiveDefense(DamageType.Physical, terrain).ToString());
            ApplyStatTint(m_PDEF, allStatsDelta + unit.GetStatusSum(UnitStatusType.PhyDefDelta));

            SetText(m_MDEF, unit.GetEffectiveDefense(DamageType.Magical, terrain).ToString());
            ApplyStatTint(m_MDEF, allStatsDelta + unit.GetStatusSum(UnitStatusType.MagicDefDelta));

            SetText(m_SPDLabel, "攻速");
            SetText(m_SPD, unit.AttackSpeed.ToString());
            ApplyStatTint(m_SPD, allStatsDelta + unit.GetStatusSum(UnitStatusType.AttackSpeedBonus));

            SetText(movementValueText, unit.Movement.ToString());
            ApplyStatTint(movementValueText, unit.IsRooted ? -1 : unit.TurnMovementBonus);
        }

        private void ApplyWeaponRow(BattleUnit unit)
        {
            WeaponProfile weapon = unit.EquippedWeapon;
            if (weapon != null)
            {
                if (weaponDiamondImage != null)
                {
                    weaponDiamondImage.gameObject.SetActive(true);
                    weaponDiamondImage.sprite = BattleHudIconCatalog.GetWeaponDiamondSprite(weapon);
                }

                if (weaponBreakSlashImage != null)
                {
                    weaponBreakSlashImage.gameObject.SetActive(unit.IsBroken);
                    if (unit.IsBroken)
                    {
                        weaponBreakSlashImage.sprite = BattleHudIconCatalog.GetBreakSlashSprite();
                    }
                }

                string reaverSuffix = weapon.ReversesWeaponTriangle ? " (逆)" : string.Empty;
                SetText(weaponNameText, $"{weapon.DisplayName}{reaverSuffix}");
                string rangeText = weapon.MinRange == weapon.MaxRange
                    ? $"{weapon.MinRange}格"
                    : $"{weapon.MinRange}~{weapon.MaxRange}格";
                SetText(weaponRangeText, rangeText);
            }
            else
            {
                if (weaponDiamondImage != null) weaponDiamondImage.gameObject.SetActive(false);
                if (weaponBreakSlashImage != null) weaponBreakSlashImage.gameObject.SetActive(false);
                SetText(weaponNameText, "未装备");
                SetText(weaponRangeText, "--");
            }
        }

        private void ApplyPortraitPlaceholder(BattleUnit unit)
        {
            if (portraitRingImage != null)
            {
                portraitRingImage.color = unit.Fac == Faction.Player
                    ? new Color(0.28f, 0.72f, 0.96f, 0.92f)
                    : new Color(0.88f, 0.30f, 0.30f, 0.92f);
            }

            if (portraitMonogramText != null)
            {
                string name = unit.DisplayName;
                portraitMonogramText.text = string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1);
                portraitMonogramText.color = unit.Fac == Faction.Player
                    ? new Color(0.82f, 0.94f, 1f, 0.95f)
                    : new Color(1f, 0.80f, 0.76f, 0.95f);
            }

            if (portraitFactionText != null)
            {
                if (unit.IsCommander) portraitFactionText.text = "我方指挥官";
                else if (unit.IsBoss) portraitFactionText.text = "敌方主将";
                else portraitFactionText.text = unit.Fac == Faction.Player ? "我方部队" : "敌方部队";
            }
        }

        private void ApplyBottomStrips(BattleUnit unit)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            displayedUnit = unit;
#endif
            string statusSummary = FormatStatusSummary(unit);
            bool hasStatus = !string.IsNullOrEmpty(statusSummary);
            if (m_StatusSummary != null)
            {
                m_StatusSummary.text = statusSummary;
                m_StatusSummary.gameObject.SetActive(hasStatus);
            }

            string passiveSummary = FormatPassiveSummary(unit);
            bool hasPassives = !string.IsNullOrEmpty(passiveSummary);
            if (m_PassiveSummary != null)
            {
                m_PassiveSummary.text = passiveSummary;
                m_PassiveSummary.gameObject.SetActive(hasPassives);
            }

            float nextY = -242f;
            if (hasStatus && m_StatusSummary != null)
            {
                m_StatusSummary.rectTransform.anchoredPosition = new Vector2(14f, nextY);
                nextY -= ExtraStripHeight;
            }

            if (hasPassives && m_PassiveSummary != null)
            {
                m_PassiveSummary.rectTransform.anchoredPosition = new Vector2(14f, nextY);
                nextY -= ExtraStripHeight;
            }

            float totalHeight = BasePanelHeight +
                (hasStatus ? ExtraStripHeight : 0f) +
                (hasPassives ? ExtraStripHeight : 0f);
            if (unit.IsOnBoard && unit.StolenChestIds.Count > 0)
            {
                if (lootLine == null)
                {
                    lootLine = CreateText("StolenChest", fwRoot, Vector2.zero, new Vector2(PanelWidth - 28f, 26f),
                        string.Empty, 17f, TextAlignmentOptions.MidlineLeft, PrepUiTheme.GoldBright, FontStyles.Bold);
                    lootLine.enableAutoSizing = true;
                    lootLine.fontSizeMin = 11;
                    lootLine.fontSizeMax = 17;
                }
                var chest = mapEvents?.GetInteractable(unit.StolenChestIds[0]);
                string reward = chest == null ? "宝箱" :
                    BattleInventoryOverflowModalView.RewardSummary(chest.Config, compact: true);
                lootLine.text = $"◆ 携带赃物：《{reward}》  [击杀可夺回]";
                lootLine.rectTransform.anchoredPosition = new Vector2(14f, nextY);
                lootLine.gameObject.SetActive(true);
                nextY -= ExtraStripHeight;
                totalHeight += ExtraStripHeight;
            }
            else if (lootLine != null) lootLine.gameObject.SetActive(false);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (BattleAiDebugOptions.ShowEnemyAiDebugInfo && unit.Fac == Faction.Enemy)
            {
                if (aiDebugLine == null)
                    aiDebugLine = CreateText("AiDebug", fwRoot, Vector2.zero, new Vector2(PanelWidth - 28f, 26f),
                        string.Empty, 13f, TextAlignmentOptions.MidlineLeft, Color.yellow);
                aiDebugLine.rectTransform.anchoredPosition = new Vector2(14f, nextY);
                aiDebugLine.text = BattleAiDebugOptions.Describe(unit);
                aiDebugLine.gameObject.SetActive(true);
                totalHeight += ExtraStripHeight;
            }
            else if (aiDebugLine != null) aiDebugLine.gameObject.SetActive(false);
#endif
            if (panelRect != null)
            {
                panelRect.sizeDelta = new Vector2(PanelWidth, totalHeight);
            }
        }

        private void EnsureBuilt()
        {
            if (isBuilt && fwRoot != null)
            {
                return;
            }

            panelRect = transform as RectTransform;
            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
                if (canvasGroup == null)
                {
                    canvasGroup = gameObject.AddComponent<CanvasGroup>();
                }
            }

            HarvestSafeFontBeforeCleanup();
            HideLegacySceneVisuals();

            if (panelRect != null)
            {
                panelRect.anchorMin = new Vector2(0f, 1f);
                panelRect.anchorMax = new Vector2(0f, 1f);
                panelRect.pivot = new Vector2(0f, 1f);
                panelRect.anchoredPosition = new Vector2(LeftMarginX, -TopMarginY);
                panelRect.sizeDelta = new Vector2(PanelWidth, BasePanelHeight);
            }

            Transform existingRoot = transform.Find("FWUnitInfoRoot");
            if (existingRoot is RectTransform existingRect)
            {
                fwRoot = existingRect;
            }
            else
            {
                fwRoot = BuildFortuneWeaveHierarchy();
            }

            isBuilt = true;
        }

        private void HarvestSafeFontBeforeCleanup()
        {
            TMP_FontAsset candidate = BattleHudIconCatalog.ResolveSafeFont(
                m_UnitName != null ? m_UnitName.font : null);
            if (candidate == null)
            {
                TMP_Text[] existingTexts = GetComponentsInChildren<TMP_Text>(true);
                for (int i = 0; i < existingTexts.Length; i++)
                {
                    candidate = BattleHudIconCatalog.ResolveSafeFont(existingTexts[i].font);
                    if (candidate != null)
                    {
                        break;
                    }
                }
            }

            safeFont = candidate ?? BattleHudIconCatalog.ResolveSafeFont();
        }

        private void HideLegacySceneVisuals()
        {
            // Disable any legacy opaque box directly on the root object
            Image rootImage = GetComponent<Image>();
            if (rootImage != null)
            {
                rootImage.enabled = false;
            }

            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (child.name != "FWUnitInfoRoot")
                {
                    child.gameObject.SetActive(false);
                }
            }
        }

        private RectTransform BuildFortuneWeaveHierarchy()
        {
            GameObject rootGo = CreateUiObject("FWUnitInfoRoot", transform);
            var root = rootGo.GetComponent<RectTransform>();
            StretchRect(root);

            // 1. Feathered Ink-Wash Backdrop
            Image backdrop = rootGo.AddComponent<Image>();
            backdrop.sprite = BattleHudIconCatalog.GetInkWashPanelSprite();
            backdrop.type = Image.Type.Simple;
            backdrop.raycastTarget = false;

            // 2. Top Faction Header Bar
            GameObject headerGo = CreateUiObject("HeaderBar", root);
            var headerRect = headerGo.GetComponent<RectTransform>();
            headerRect.anchorMin = new Vector2(0f, 1f);
            headerRect.anchorMax = new Vector2(1f, 1f);
            headerRect.pivot = new Vector2(0f, 1f);
            headerRect.anchoredPosition = Vector2.zero;
            headerRect.sizeDelta = new Vector2(0f, 36f);

            factionHeaderImage = headerGo.AddComponent<Image>();
            factionHeaderImage.sprite = BattleHudIconCatalog.GetFactionHeaderSprite();
            factionHeaderImage.raycastTarget = false;

            m_UnitName = CreateText("UnitName", headerRect, new Vector2(14f, -1f), new Vector2(256f, 34f), "角色名", 22f, TextAlignmentOptions.MidlineLeft, new Color(0.97f, 0.96f, 0.92f, 1f), FontStyles.Bold);
            CreateGoldDivider("HeaderDivider", root, -36f, 274f);

            // 3. Class & Level Row (y -40..-68)
            GameObject moveGo = CreateUiObject("MoveTypeIcon", root);
            TopLeftRect(moveGo, new Vector2(14f, -43f), new Vector2(20f, 20f));
            movementTypeIcon = moveGo.AddComponent<Image>();
            movementTypeIcon.preserveAspect = true;
            movementTypeIcon.raycastTarget = false;

            m_OccupationName = CreateText("OccupationName", root, new Vector2(38f, -40f), new Vector2(108f, 26f), "职业", 16f, TextAlignmentOptions.MidlineLeft, new Color(0.91f, 0.87f, 0.77f, 1f));

            commanderBadgeRoot = CreateUiObject("CommanderBadge", root);
            TopLeftRect(commanderBadgeRoot, new Vector2(148f, -44f), new Vector2(18f, 18f));
            commanderCrownIcon = commanderBadgeRoot.AddComponent<Image>();
            commanderCrownIcon.preserveAspect = true;
            commanderCrownIcon.raycastTarget = false;
            commanderBadgeRoot.SetActive(false);

            CreateText("LvLabel", root, new Vector2(170f, -41f), new Vector2(22f, 22f), "LV", 13.5f, TextAlignmentOptions.MidlineLeft, new Color(0.72f, 0.76f, 0.80f, 1f));
            m_Lv = CreateText("LvText", root, new Vector2(190f, -40f), new Vector2(26f, 24f), "1", 17f, TextAlignmentOptions.MidlineRight, Color.white, FontStyles.Bold);

            expValueText = CreateText("ExpText", root, new Vector2(218f, -41f), new Vector2(66f, 22f), "EXP 0", 13f, TextAlignmentOptions.MidlineRight, new Color(0.286f, 0.773f, 0.910f, 1f), FontStyles.Bold);
            expValueText.gameObject.SetActive(false);

            expBarBgRoot = CreateUiObject("ExpBarBg", root);
            var expBgRect = TopLeftRect(expBarBgRoot, new Vector2(170f, -64f), new Vector2(114f, 4f));
            Image expBgImg = expBarBgRoot.AddComponent<Image>();
            expBgImg.color = new Color(0.03f, 0.05f, 0.09f, 0.95f);
            expBgImg.raycastTarget = false;
            Outline expBgOutline = expBarBgRoot.AddComponent<Outline>();
            expBgOutline.effectColor = new Color(0.83f, 0.69f, 0.22f, 0.35f);
            expBgOutline.effectDistance = new Vector2(0.8f, -0.8f);

            GameObject expFillGo = CreateUiObject("ExpBarFill", expBgRect);
            var expFillRect = expFillGo.GetComponent<RectTransform>();
            StretchRect(expFillRect);
            expBarFillImage = expFillGo.AddComponent<Image>();
            expBarFillImage.sprite = BattleHudIconCatalog.GetSolidWhiteSprite();
            expBarFillImage.type = Image.Type.Filled;
            expBarFillImage.fillMethod = Image.FillMethod.Horizontal;
            expBarFillImage.color = new Color(0.286f, 0.773f, 0.910f, 1f);
            expBarFillImage.fillAmount = 0f;
            expBarFillImage.raycastTarget = false;
            expBarBgRoot.SetActive(false);

            // 4. HP Bar + Large Italic HP + Shield Pill (y -70..-110)
            CreateText("HpLabel", root, new Vector2(14f, -70f), new Vector2(36f, 22f), "HP", 14f, TextAlignmentOptions.MidlineLeft, new Color(0.72f, 0.76f, 0.80f, 1f));

            GameObject hpBgGo = CreateUiObject("HpBarBg", root);
            var hpBgRect = TopLeftRect(hpBgGo, new Vector2(14f, -94f), new Vector2(116f, 10f));
            Image hpBg = hpBgGo.AddComponent<Image>();
            hpBg.sprite = BattleHudIconCatalog.GetHpBarFrameSprite();
            hpBg.type = Image.Type.Sliced;
            hpBg.raycastTarget = false;

            GameObject hpFillGo = CreateUiObject("HpBarFill", hpBgRect);
            var hpFillRect = hpFillGo.GetComponent<RectTransform>();
            hpFillRect.anchorMin = Vector2.zero;
            hpFillRect.anchorMax = Vector2.one;
            hpFillRect.offsetMin = new Vector2(1.5f, 1.5f);
            hpFillRect.offsetMax = new Vector2(-1.5f, -1.5f);
            hpBarFillImage = hpFillGo.AddComponent<Image>();
            hpBarFillImage.type = Image.Type.Filled;
            hpBarFillImage.fillMethod = Image.FillMethod.Horizontal;
            hpBarFillImage.fillAmount = 1f;
            hpBarFillImage.raycastTarget = false;

            m_HP = CreateText("HPText", root, new Vector2(134f, -71f), new Vector2(104f, 34f), "25/25", 25f, TextAlignmentOptions.MidlineRight, Color.white, FontStyles.Bold | FontStyles.Italic);

            shieldPillRoot = CreateUiObject("ShieldPill", root);
            TopLeftRect(shieldPillRoot, new Vector2(240f, -76f), new Vector2(44f, 24f));
            Image shieldBg = shieldPillRoot.AddComponent<Image>();
            shieldBg.color = new Color(0.14f, 0.36f, 0.48f, 0.92f);
            shieldBg.raycastTarget = false;
            shieldValueText = CreateText("ShieldValue", shieldPillRoot.transform, new Vector2(0f, 0f), new Vector2(44f, 24f), "", 15f, TextAlignmentOptions.Center, new Color(0.70f, 0.94f, 1f, 1f), FontStyles.Bold);
            shieldPillRoot.SetActive(false);

            CreateGoldDivider("MidDivider", root, -110f, 260f);

            // 5. Compact 2-Column x 3-Row Stats (y -116..-198)
            Color labelCol = new Color(0.74f, 0.78f, 0.81f, 1f);
            Color valueCol = new Color(0.97f, 0.98f, 0.99f, 1f);

            m_ATKLabel = CreateText("Atk", root, new Vector2(14f, -116f), new Vector2(58f, 26f), "物攻", 17f, TextAlignmentOptions.MidlineLeft, labelCol);
            m_ATK = CreateText("AtkText", root, new Vector2(74f, -116f), new Vector2(56f, 26f), "0", 19f, TextAlignmentOptions.MidlineRight, valueCol, FontStyles.Bold);

            CreateText("PdefLabel", root, new Vector2(144f, -116f), new Vector2(58f, 26f), "耐物", 17f, TextAlignmentOptions.MidlineLeft, labelCol);
            m_PDEF = CreateText("PDEFText", root, new Vector2(204f, -116f), new Vector2(56f, 26f), "0", 19f, TextAlignmentOptions.MidlineRight, valueCol, FontStyles.Bold);

            CreateText("HitLabel", root, new Vector2(14f, -144f), new Vector2(58f, 26f), "命中", 17f, TextAlignmentOptions.MidlineLeft, labelCol);
            m_Hit = CreateText("HitText", root, new Vector2(74f, -144f), new Vector2(56f, 26f), "0", 19f, TextAlignmentOptions.MidlineRight, valueCol, FontStyles.Bold);

            CreateText("MdefLabel", root, new Vector2(144f, -144f), new Vector2(58f, 26f), "耐魔", 17f, TextAlignmentOptions.MidlineLeft, labelCol);
            m_MDEF = CreateText("MDEFText", root, new Vector2(204f, -144f), new Vector2(56f, 26f), "0", 19f, TextAlignmentOptions.MidlineRight, valueCol, FontStyles.Bold);

            m_SPDLabel = CreateText("SPD", root, new Vector2(14f, -172f), new Vector2(58f, 26f), "攻速", 17f, TextAlignmentOptions.MidlineLeft, labelCol);
            m_SPD = CreateText("SPDText", root, new Vector2(74f, -172f), new Vector2(56f, 26f), "0", 19f, TextAlignmentOptions.MidlineRight, valueCol, FontStyles.Bold);

            CreateText("MoveLabel", root, new Vector2(144f, -172f), new Vector2(58f, 26f), "移动", 17f, TextAlignmentOptions.MidlineLeft, labelCol);
            movementValueText = CreateText("MoveText", root, new Vector2(204f, -172f), new Vector2(56f, 26f), "0", 19f, TextAlignmentOptions.MidlineRight, valueCol, FontStyles.Bold);

            CreateGoldDivider("WeaponDivider", root, -201f, 260f);

            // 6. Equipped Weapon Row (y -206..-234)
            GameObject wIconGo = CreateUiObject("WeaponDiamondIcon", root);
            var wIconRect = TopLeftRect(wIconGo, new Vector2(14f, -207f), new Vector2(26f, 26f));
            weaponDiamondImage = wIconGo.AddComponent<Image>();
            weaponDiamondImage.preserveAspect = true;
            weaponDiamondImage.raycastTarget = false;

            GameObject slashGo = CreateUiObject("WeaponBreakSlash", wIconRect);
            var slashRect = slashGo.GetComponent<RectTransform>();
            StretchRect(slashRect);
            slashRect.offsetMin = new Vector2(-2f, -2f);
            slashRect.offsetMax = new Vector2(2f, 2f);
            weaponBreakSlashImage = slashGo.AddComponent<Image>();
            weaponBreakSlashImage.preserveAspect = true;
            weaponBreakSlashImage.raycastTarget = false;
            slashGo.SetActive(false);

            weaponNameText = CreateText("WeaponName", root, new Vector2(46f, -207f), new Vector2(156f, 26f), "武器", 17f, TextAlignmentOptions.MidlineLeft, new Color(0.96f, 0.95f, 0.90f, 1f));
            weaponRangeText = CreateText("WeaponRange", root, new Vector2(204f, -207f), new Vector2(58f, 26f), "1格", 15f, TextAlignmentOptions.MidlineRight, new Color(0.78f, 0.81f, 0.84f, 1f));

            // 7. Right Portrait Medallion & Detail Hint (x 286..420)
            GameObject portGo = CreateUiObject("PortraitMedallion", root);
            var portRect = TopLeftRect(portGo, new Vector2(298f, -42f), new Vector2(110f, 110f));
            portraitRingImage = portGo.AddComponent<Image>();
            portraitRingImage.sprite = BattleHudIconCatalog.GetPortraitFrameSprite();
            portraitRingImage.preserveAspect = true;
            portraitRingImage.raycastTarget = false;

            portraitMonogramText = CreateText("PortraitMonogram", portRect, new Vector2(0f, -12f), new Vector2(110f, 84f), "?", 46f, TextAlignmentOptions.Center, Color.white, FontStyles.Bold);
            portraitFactionText = CreateText("PortraitFaction", root, new Vector2(286f, -158f), new Vector2(134f, 24f), "我方部队", 14.5f, TextAlignmentOptions.Center, new Color(0.86f, 0.83f, 0.74f, 0.96f));
            detailHintText = CreateText("DetailHint", root, new Vector2(286f, -190f), new Vector2(134f, 24f), "[I / 右键] 详情", 14.5f, TextAlignmentOptions.Center, new Color(0.92f, 0.79f, 0.44f, 0.98f));

            // 8. Collapsible Status & Passive Strips
            m_StatusSummary = CreateText("StatusSummaryText", root, new Vector2(14f, -242f), new Vector2(PanelWidth - 28f, 26f), string.Empty, 15f, TextAlignmentOptions.MidlineLeft, new Color(0.97f, 0.84f, 0.46f, 1f));
            m_StatusSummary.overflowMode = TextOverflowModes.Ellipsis;
            m_StatusSummary.gameObject.SetActive(false);

            m_PassiveSummary = CreateText("PassiveSummaryText", root, new Vector2(14f, -270f), new Vector2(PanelWidth - 28f, 26f), string.Empty, 15f, TextAlignmentOptions.MidlineLeft, new Color(0.68f, 0.90f, 1f, 1f));
            m_PassiveSummary.overflowMode = TextOverflowModes.Ellipsis;
            m_PassiveSummary.gameObject.SetActive(false);

            return root;
        }

        private void CreateGoldDivider(string name, Transform parent, float posY, float width)
        {
            GameObject go = CreateUiObject(name, parent);
            TopLeftRect(go, new Vector2(12f, posY), new Vector2(width, 2f));
            Image img = go.AddComponent<Image>();
            img.sprite = BattleHudIconCatalog.GetHorizontalDividerSprite();
            img.color = new Color(0.64f, 0.56f, 0.36f, 0.75f);
            img.raycastTarget = false;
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

        private static void ApplyStatTint(TMP_Text text, int delta)
        {
            if (text == null)
            {
                return;
            }

            if (delta > 0)
            {
                text.color = new Color(0.56f, 0.96f, 0.64f, 1f);
            }
            else if (delta < 0)
            {
                text.color = new Color(1.0f, 0.48f, 0.48f, 1f);
            }
            else
            {
                text.color = new Color(0.96f, 0.97f, 0.98f, 1f);
            }
        }

        private static void SetText(TMP_Text text, string value)
        {
            if (text != null)
            {
                text.text = value;
            }
        }

        private void SetVisible(bool isVisible)
        {
            IsVisible = isVisible;
            if (canvasGroup == null)
            {
                return;
            }

            canvasGroup.alpha = isVisible ? 1f : 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }
    }
}
