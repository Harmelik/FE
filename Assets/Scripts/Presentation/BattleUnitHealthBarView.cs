using System.Collections.Generic;
using DG.Tweening;
using FE.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// Updates a unit health bar with a Slay the Spire-style shield badge,
    /// Fire Emblem Engage-style colored weapon diamond + Reaver rim + Break slash overlay,
    /// compact Poison/Rooted markers, and Buff/Debuff status arrows.
    /// </summary>
    public class BattleUnitHealthBarView : MonoBehaviour
    {
        [SerializeField] private Image fillImage;
        [SerializeField] private Image shieldFillImage;
        [SerializeField] private Image previewFillImage;
        [Header("StS Shield Badge")]
        [SerializeField] private GameObject shieldBadgeRoot;
        [SerializeField] private Image shieldBadgeImage;
        [SerializeField] private TMP_Text shieldValueText;
        [SerializeField] private Image shieldFrameImage;
        [SerializeField] private Color damagePreviewColor =
            new Color(1f, 0.78f, 0.24f, 0.92f);
        [SerializeField] private Color healPreviewColor =
            new Color(0.35f, 1f, 0.52f, 0.92f);
        [SerializeField] private Color shieldPreviewColor =
            new Color(0.58f, 0.94f, 1f, 0.92f);
        [SerializeField] private Color shieldBreakPreviewColor =
            new Color(1f, 0.42f, 0.34f, 0.96f);
        [SerializeField, Min(0.1f)] private float flashHalfPeriod = 0.38f;
        [SerializeField, Min(0.25f)] private float arrowAlternateInterval = 0.65f;

        private const float WeaponBadgeSize = 38f;
        private const float SpecialIconSize = 22f;

        private readonly List<string> visibleStatusLabels = new();

        private Image rootBarBackground;
        private Image engageFrameOverlay;
        private RectTransform weaponBadgeRoot;
        private Image weaponDiamondImage;
        private Image breakSlashImage;
        private Image commanderCrownImage;

        private RectTransform breakPreviewRoot;
        private Image breakPreviewBg;
        private TMP_Text breakPreviewText;

        private Image statusArrowImage;
        private RectTransform specialStatusRow;
        private Image poisonIconImage;
        private Image rootedIconImage;

        private Tween previewTween;
        private Tween shieldTween;
        private Tween breakPreviewTween;
        private int cachedCurrentHp;
        private int cachedMaxHp;
        private int cachedShield;
        private bool showingAlternatingBuff = true;
        private float nextArrowToggleTime;

        public int VisibleStatusBadgeCount { get; private set; }
        public IReadOnlyList<string> VisibleStatusLabels => visibleStatusLabels;

        public WeaponCategory DisplayedWeaponCategory { get; private set; }
        public WeaponTriangleColor DisplayedWeaponColor { get; private set; }
        public bool DisplayedWeaponIsReaver { get; private set; }
        public bool IsCommanderCrownVisible { get; private set; }
        public bool IsBrokenSlashVisible { get; private set; }
        public bool IsBreakPreviewVisible { get; private set; }
        public bool HasBuffArrow { get; private set; }
        public bool HasDebuffArrow { get; private set; }
        public bool IsAlternatingBuffDebuff => HasBuffArrow && HasDebuffArrow;
        public bool IsPoisonIconVisible { get; private set; }
        public bool IsRootedIconVisible { get; private set; }

        private void Awake()
        {
            ResolveReferences();
            ClearPreview();
        }

        private void Update()
        {
            if (!IsAlternatingBuffDebuff || statusArrowImage == null || !statusArrowImage.gameObject.activeSelf)
            {
                return;
            }

            if (Time.unscaledTime >= nextArrowToggleTime)
            {
                showingAlternatingBuff = !showingAlternatingBuff;
                nextArrowToggleTime = Time.unscaledTime + arrowAlternateInterval;
                statusArrowImage.sprite = showingAlternatingBuff
                    ? BattleHudIconCatalog.GetBuffArrowSprite()
                    : BattleHudIconCatalog.GetDebuffArrowSprite();
            }
        }

        public void Init(Faction faction)
        {
            ResolveReferences();
            EnsureEngageVisuals();

            if (fillImage != null)
            {
                fillImage.color = GetFactionColor(faction);
            }

            ClearPreview();
        }

        public void SetUnitIdentity(WeaponProfile equippedWeapon, bool isCommanderOrBoss, Faction faction)
        {
            ResolveReferences();
            EnsureEngageVisuals();

            if (equippedWeapon != null && equippedWeapon.Category != WeaponCategory.None)
            {
                BattleHudIconCatalog.ResolveWeaponDisplayInfo(
                    equippedWeapon,
                    out WeaponTriangleColor displayColor,
                    out bool isReaver);

                DisplayedWeaponCategory = equippedWeapon.Category;
                DisplayedWeaponColor = displayColor;
                DisplayedWeaponIsReaver = isReaver;

                if (weaponBadgeRoot != null)
                {
                    weaponBadgeRoot.gameObject.SetActive(true);
                }

                if (weaponDiamondImage != null)
                {
                    weaponDiamondImage.sprite = BattleHudIconCatalog.GetWeaponDiamondSprite(
                        equippedWeapon.Category,
                        displayColor,
                        isReaver);
                }
            }
            else
            {
                DisplayedWeaponCategory = WeaponCategory.None;
                DisplayedWeaponColor = WeaponTriangleColor.None;
                DisplayedWeaponIsReaver = false;

                if (weaponBadgeRoot != null)
                {
                    weaponBadgeRoot.gameObject.SetActive(false);
                }
            }

            IsCommanderCrownVisible = isCommanderOrBoss;
            if (commanderCrownImage != null)
            {
                commanderCrownImage.gameObject.SetActive(isCommanderOrBoss);
                if (isCommanderOrBoss)
                {
                    commanderCrownImage.sprite = BattleHudIconCatalog.GetCommanderCrownSprite(
                        faction == Faction.Enemy);
                }
            }
        }

        public void SetHealth(int currentHp, int maxHp, int shield = 0)
        {
            ResolveReferences();
            cachedCurrentHp = Mathf.Max(0, currentHp);
            cachedMaxHp = Mathf.Max(0, maxHp);
            cachedShield = Mathf.Max(0, shield);

            if (fillImage != null)
            {
                fillImage.fillAmount = cachedMaxHp <= 0
                    ? 0f
                    : Mathf.Clamp01(cachedCurrentHp / (float)cachedMaxHp);
            }

            ApplyShieldFill(cachedShield, 1f);
        }

        public void SetStatuses(IReadOnlyList<UnitStatusInstance> statuses)
        {
            ResolveReferences();
            EnsureEngageVisuals();

            visibleStatusLabels.Clear();
            bool hasBuff = false;
            bool hasDebuff = false;
            bool isBroken = false;
            bool isPoisoned = false;
            bool isRooted = false;

            if (statuses != null)
            {
                for (int i = 0; i < statuses.Count; i++)
                {
                    ClassifyActiveStatus(
                        statuses[i],
                        ref hasBuff,
                        ref hasDebuff,
                        ref isBroken,
                        ref isPoisoned,
                        ref isRooted);
                }
            }

            HasBuffArrow = hasBuff;
            HasDebuffArrow = hasDebuff;
            IsBrokenSlashVisible = isBroken;
            IsPoisonIconVisible = isPoisoned;
            IsRootedIconVisible = isRooted;

            // Order matches FE Engage icon priority + preserves single-"破" test assertion
            if (IsRootedIconVisible)
            {
                visibleStatusLabels.Add("禁");
            }

            if (IsPoisonIconVisible)
            {
                visibleStatusLabels.Add("毒");
            }

            if (IsBrokenSlashVisible)
            {
                visibleStatusLabels.Add("破");
            }

            if (HasBuffArrow && HasDebuffArrow)
            {
                visibleStatusLabels.Add("↑↓");
            }
            else if (HasBuffArrow)
            {
                visibleStatusLabels.Add("↑");
            }
            else if (HasDebuffArrow)
            {
                visibleStatusLabels.Add("↓");
            }

            if (breakSlashImage != null)
            {
                breakSlashImage.gameObject.SetActive(IsBrokenSlashVisible);
                if (IsBrokenSlashVisible)
                {
                    breakSlashImage.sprite = BattleHudIconCatalog.GetBreakSlashSprite();
                }
            }

            if (statusArrowImage != null)
            {
                bool showArrow = HasBuffArrow || HasDebuffArrow;
                statusArrowImage.gameObject.SetActive(showArrow);
                if (showArrow)
                {
                    if (HasBuffArrow && HasDebuffArrow)
                    {
                        showingAlternatingBuff = true;
                        nextArrowToggleTime = Time.unscaledTime + arrowAlternateInterval;
                        statusArrowImage.sprite = BattleHudIconCatalog.GetBuffArrowSprite();
                    }
                    else
                    {
                        statusArrowImage.sprite = HasBuffArrow
                            ? BattleHudIconCatalog.GetBuffArrowSprite()
                            : BattleHudIconCatalog.GetDebuffArrowSprite();
                    }
                }
            }

            bool showSpecialRow = IsPoisonIconVisible || IsRootedIconVisible;
            if (specialStatusRow != null)
            {
                specialStatusRow.gameObject.SetActive(showSpecialRow);
            }

            if (rootedIconImage != null)
            {
                rootedIconImage.gameObject.SetActive(IsRootedIconVisible);
                if (IsRootedIconVisible)
                {
                    rootedIconImage.sprite = BattleHudIconCatalog.GetRootedIconSprite();
                }
            }

            if (poisonIconImage != null)
            {
                poisonIconImage.gameObject.SetActive(IsPoisonIconVisible);
                if (IsPoisonIconVisible)
                {
                    poisonIconImage.sprite = BattleHudIconCatalog.GetPoisonIconSprite();
                }
            }

            VisibleStatusBadgeCount = visibleStatusLabels.Count;
        }

        public void ShowBreakPreview(bool willBreak)
        {
            ResolveReferences();
            EnsureEngageVisuals();

            breakPreviewTween?.Kill();
            breakPreviewTween = null;

            IsBreakPreviewVisible = willBreak;
            if (breakPreviewRoot == null)
            {
                return;
            }

            breakPreviewRoot.gameObject.SetActive(willBreak);
            if (!willBreak || breakPreviewBg == null)
            {
                return;
            }

            breakPreviewBg.color = new Color(0.95f, 0.36f, 0.14f, 0.96f);
            breakPreviewTween = breakPreviewBg
                .DOFade(0.50f, flashHalfPeriod)
                .SetLoops(-1, LoopType.Yoyo)
                .SetEase(Ease.InOutSine)
                .SetUpdate(true);
        }

        public void ShowDamagePreview(
            int currentHp,
            int maxHp,
            int currentShield,
            int incomingRawDamage)
        {
            ResolveReferences();
            ClearPreview();

            if (maxHp <= 0 || incomingRawDamage <= 0)
            {
                return;
            }

            int clampedShield = Mathf.Max(0, currentShield);
            int shieldAbsorbed = Mathf.Min(clampedShield, incomingRawDamage);
            int remainingShield = clampedShield - shieldAbsorbed;
            int hpDamage = Mathf.Max(0, incomingRawDamage - shieldAbsorbed);
            int projectedHp = Mathf.Max(0, currentHp - hpDamage);

            float currentRatio = Mathf.Clamp01(currentHp / (float)maxHp);
            float projectedRatio = Mathf.Clamp01(projectedHp / (float)maxHp);

            if (shieldAbsorbed > 0)
            {
                if (shieldBadgeRoot != null)
                {
                    StartShieldBadgePulse(
                        remainingShield,
                        remainingShield == 0 ? shieldBreakPreviewColor : shieldPreviewColor);
                }
                else if (shieldFillImage != null)
                {
                    StartShieldPulse(remainingShield);
                }
            }

            if (hpDamage > 0 && previewFillImage != null)
            {
                StartSegmentFlash(projectedRatio, currentRatio, damagePreviewColor);
            }
        }

        public void ShowHealPreview(int currentHp, int maxHp, int healAmount)
        {
            ResolveReferences();
            ClearPreview();

            if (maxHp <= 0 || healAmount <= 0 || previewFillImage == null)
            {
                return;
            }

            float currentRatio = Mathf.Clamp01(currentHp / (float)maxHp);
            int projectedHp = Mathf.Min(maxHp, currentHp + healAmount);
            float projectedRatio = Mathf.Clamp01(projectedHp / (float)maxHp);

            if (projectedRatio > currentRatio)
            {
                StartSegmentFlash(currentRatio, projectedRatio, healPreviewColor);
            }
        }

        public void ShowShieldPreview(
            int currentHp,
            int maxHp,
            int currentShield,
            int shieldAmount,
            int healAmount = 0)
        {
            ResolveReferences();
            if (healAmount > 0) ShowHealPreview(currentHp, maxHp, healAmount);
            else ClearPreview();

            if (maxHp <= 0 || shieldAmount <= 0)
            {
                return;
            }

            cachedCurrentHp = Mathf.Max(0, currentHp);
            cachedMaxHp = Mathf.Max(0, maxHp);
            cachedShield = Mathf.Max(0, currentShield);

            int projectedShield = cachedShield + shieldAmount;
            if (shieldBadgeRoot != null)
            {
                StartShieldBadgePulse(projectedShield, shieldPreviewColor);
            }
            else if (shieldFillImage != null)
            {
                StartShieldPulse(projectedShield);
            }
        }

        public void ClearPreview()
        {
            previewTween?.Kill();
            previewTween = null;
            shieldTween?.Kill();
            shieldTween = null;
            breakPreviewTween?.Kill();
            breakPreviewTween = null;

            IsBreakPreviewVisible = false;
            if (breakPreviewRoot != null)
            {
                breakPreviewRoot.gameObject.SetActive(false);
            }

            if (previewFillImage != null)
            {
                previewFillImage.enabled = false;
            }

            ApplyShieldDisplay(cachedShield, 1f);
        }

        public static Color GetFactionColor(Faction faction)
        {
            return faction == Faction.Player
                ? new Color(0.20f, 0.72f, 1.0f, 1f)
                : new Color(0.95f, 0.24f, 0.22f, 1f);
        }

        private static void ClassifyActiveStatus(
            UnitStatusInstance status,
            ref bool hasBuff,
            ref bool hasDebuff,
            ref bool isBroken,
            ref bool isPoisoned,
            ref bool isRooted)
        {
            switch (status.Type)
            {
                case UnitStatusType.Shield:
                    return;
                case UnitStatusType.Broken:
                    isBroken = true;
                    return;
                case UnitStatusType.Poisoned:
                case UnitStatusType.PercentMaxHpDot:
                    isPoisoned = true;
                    return;
                case UnitStatusType.Rooted:
                    isRooted = true;
                    return;
                case UnitStatusType.NextStrikeDamageBonus:
                case UnitStatusType.NextStrikeCritBonus:
                    if (status.Value > 0) hasBuff = true;
                    else if (status.Value < 0) hasDebuff = true;
                    return;
                case UnitStatusType.ApplyPoisonOnHit:
                    hasBuff = true;
                    return;
                case UnitStatusType.AttackSpeedBonus:
                case UnitStatusType.MovementDelta:
                case UnitStatusType.PAtkDelta:
                case UnitStatusType.MAtkDelta:
                case UnitStatusType.PhyDefDelta:
                case UnitStatusType.MagicDefDelta:
                case UnitStatusType.AllStatsDelta:
                    if (status.Value > 0) hasBuff = true;
                    else if (status.Value < 0) hasDebuff = true;
                    return;
            }
        }

        private void StartSegmentFlash(
            float startRatio,
            float endRatio,
            Color color)
        {
            RectTransform rect = previewFillImage.rectTransform;
            rect.anchorMin = new Vector2(Mathf.Clamp01(startRatio), 0f);
            rect.anchorMax = new Vector2(Mathf.Clamp01(endRatio), 1f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            previewFillImage.color = color;
            previewFillImage.enabled = true;
            previewTween = previewFillImage
                .DOFade(0.12f, flashHalfPeriod)
                .SetLoops(-1, LoopType.Yoyo)
                .SetEase(Ease.InOutSine)
                .SetUpdate(true);
        }

        private void StartShieldPulse(int displayedShield)
        {
            ApplyShieldFill(displayedShield, shieldPreviewColor.a);
            if (!shieldFillImage.enabled)
            {
                return;
            }

            shieldTween = shieldFillImage
                .DOFade(0.25f, flashHalfPeriod)
                .SetLoops(-1, LoopType.Yoyo)
                .SetEase(Ease.InOutSine)
                .SetUpdate(true);
        }

        private void StartShieldBadgePulse(int displayedShield, Color flashTint)
        {
            if (shieldBadgeRoot == null)
            {
                return;
            }

            shieldBadgeRoot.SetActive(true);
            if (shieldValueText != null)
            {
                shieldValueText.text = Mathf.Max(0, displayedShield).ToString();
            }

            if (shieldFrameImage != null)
            {
                shieldFrameImage.enabled = displayedShield > 0;
            }

            if (shieldBadgeImage != null)
            {
                shieldBadgeImage.color = Color.white;
                shieldTween = shieldBadgeImage
                    .DOColor(flashTint, flashHalfPeriod)
                    .SetLoops(-1, LoopType.Yoyo)
                    .SetEase(Ease.InOutSine)
                    .SetUpdate(true);
            }
        }

        private void ApplyShieldFill(int shieldAmount, float alpha)
        {
            ApplyShieldDisplay(shieldAmount, alpha);
        }

        private void ApplyShieldDisplay(int shieldAmount, float alpha)
        {
            bool hasShield = cachedMaxHp > 0 && shieldAmount > 0;

            if (shieldBadgeRoot != null)
            {
                shieldBadgeRoot.SetActive(hasShield);
                if (shieldBadgeImage != null)
                {
                    Color badgeColor = Color.white;
                    badgeColor.a = alpha;
                    shieldBadgeImage.color = badgeColor;
                }

                if (shieldValueText != null)
                {
                    shieldValueText.text = hasShield ? shieldAmount.ToString() : string.Empty;
                }

                if (shieldFrameImage != null)
                {
                    shieldFrameImage.enabled = hasShield;
                }

                if (shieldFillImage != null)
                {
                    shieldFillImage.enabled = false;
                    shieldFillImage.fillAmount = 0f;
                }

                return;
            }

            if (shieldFillImage == null)
            {
                return;
            }

            shieldFillImage.enabled = hasShield;
            if (!hasShield)
            {
                shieldFillImage.fillAmount = 0f;
                return;
            }

            shieldFillImage.fillAmount = Mathf.Clamp01(
                shieldAmount / (float)cachedMaxHp);
            Color color = shieldPreviewColor;
            color.a = alpha;
            shieldFillImage.color = color;
        }

        private void ResolveReferences()
        {
            if (fillImage == null)
            {
                Transform fill = transform.Find("Fill");
                if (fill != null)
                {
                    fillImage = fill.GetComponent<Image>();
                }
            }

            if (shieldFillImage == null)
            {
                Transform shield = transform.Find("ShieldFill");
                if (shield != null)
                {
                    shieldFillImage = shield.GetComponent<Image>();
                }
            }

            if (previewFillImage == null)
            {
                Transform preview = transform.Find("Fill/PreviewFill");
                if (preview != null)
                {
                    previewFillImage = preview.GetComponent<Image>();
                }
            }

            if (shieldBadgeRoot == null)
            {
                Transform badge = transform.Find("ShieldBadge");
                if (badge != null)
                {
                    shieldBadgeRoot = badge.gameObject;
                }
            }

            if (shieldBadgeImage == null && shieldBadgeRoot != null)
            {
                shieldBadgeImage = shieldBadgeRoot.GetComponent<Image>();
            }

            if (shieldValueText == null && shieldBadgeRoot != null)
            {
                shieldValueText = shieldBadgeRoot.GetComponentInChildren<TMP_Text>(true);
            }

            if (shieldFrameImage == null)
            {
                Transform frame = transform.Find("ShieldFrame");
                if (frame != null)
                {
                    shieldFrameImage = frame.GetComponent<Image>();
                }
            }
        }

        private void EnsureEngageVisuals()
        {
            rootBarBackground ??= GetComponent<Image>();
            if (rootBarBackground != null)
            {
                rootBarBackground.color = new Color(0.08f, 0.11f, 0.14f, 0.94f);
            }

            if (engageFrameOverlay == null)
            {
                Transform existingFrame = transform.Find("EngageBarFrame");
                if (existingFrame != null)
                {
                    engageFrameOverlay = existingFrame.GetComponent<Image>();
                }
                else
                {
                    var frameGo = new GameObject("EngageBarFrame", typeof(RectTransform), typeof(Image));
                    var frameRect = frameGo.GetComponent<RectTransform>();
                    frameRect.SetParent(transform, false);
                    frameRect.anchorMin = Vector2.zero;
                    frameRect.anchorMax = Vector2.one;
                    frameRect.offsetMin = new Vector2(-1f, -1f);
                    frameRect.offsetMax = new Vector2(1f, 1f);
                    frameGo.transform.SetAsFirstSibling();

                    engageFrameOverlay = frameGo.GetComponent<Image>();
                    engageFrameOverlay.sprite = BattleHudIconCatalog.GetHpBarFrameSprite();
                    engageFrameOverlay.type = Image.Type.Sliced;
                    engageFrameOverlay.color = Color.white;
                    engageFrameOverlay.raycastTarget = false;
                }
            }

            EnsureWeaponBadge();
            EnsureCommanderCrown();
            EnsureBreakPreviewPill();
            EnsureStatusArrow();
            EnsureSpecialStatusRow();
        }

        private void EnsureWeaponBadge()
        {
            if (weaponBadgeRoot != null)
            {
                return;
            }

            Transform existing = transform.Find("EngageWeaponBadge");
            if (existing is RectTransform existingRect)
            {
                weaponBadgeRoot = existingRect;
                weaponDiamondImage = existingRect.GetComponent<Image>();
                Transform slash = existingRect.Find("BreakSlashOverlay");
                if (slash != null)
                {
                    breakSlashImage = slash.GetComponent<Image>();
                }
                return;
            }

            var badgeGo = new GameObject("EngageWeaponBadge", typeof(RectTransform), typeof(Image));
            weaponBadgeRoot = badgeGo.GetComponent<RectTransform>();
            weaponBadgeRoot.SetParent(transform, false);
            weaponBadgeRoot.anchorMin = new Vector2(0f, 1f);
            weaponBadgeRoot.anchorMax = new Vector2(0f, 1f);
            weaponBadgeRoot.pivot = new Vector2(0f, 0f);
            weaponBadgeRoot.anchoredPosition = new Vector2(-6f, 6f);
            weaponBadgeRoot.sizeDelta = new Vector2(WeaponBadgeSize, WeaponBadgeSize);

            weaponDiamondImage = badgeGo.GetComponent<Image>();
            weaponDiamondImage.preserveAspect = true;
            weaponDiamondImage.raycastTarget = false;

            var slashGo = new GameObject("BreakSlashOverlay", typeof(RectTransform), typeof(Image));
            var slashRect = slashGo.GetComponent<RectTransform>();
            slashRect.SetParent(weaponBadgeRoot, false);
            slashRect.anchorMin = Vector2.zero;
            slashRect.anchorMax = Vector2.one;
            slashRect.offsetMin = new Vector2(-2f, -2f);
            slashRect.offsetMax = new Vector2(2f, 2f);

            breakSlashImage = slashGo.GetComponent<Image>();
            breakSlashImage.sprite = BattleHudIconCatalog.GetBreakSlashSprite();
            breakSlashImage.preserveAspect = true;
            breakSlashImage.raycastTarget = false;
            slashGo.SetActive(false);

            badgeGo.SetActive(false);
        }

        private void EnsureCommanderCrown()
        {
            if (commanderCrownImage != null)
            {
                return;
            }

            Transform existing = transform.Find("CommanderCrown");
            if (existing != null)
            {
                commanderCrownImage = existing.GetComponent<Image>();
                return;
            }

            var crownGo = new GameObject("CommanderCrown", typeof(RectTransform), typeof(Image));
            var crownRect = crownGo.GetComponent<RectTransform>();
            crownRect.SetParent(transform, false);
            crownRect.anchorMin = new Vector2(0f, 1f);
            crownRect.anchorMax = new Vector2(0f, 1f);
            crownRect.pivot = new Vector2(0f, 0f);
            crownRect.anchoredPosition = new Vector2(34f, 10f);
            crownRect.sizeDelta = new Vector2(22f, 22f);

            commanderCrownImage = crownGo.GetComponent<Image>();
            commanderCrownImage.preserveAspect = true;
            commanderCrownImage.raycastTarget = false;
            crownGo.SetActive(false);
        }

        private void EnsureBreakPreviewPill()
        {
            if (breakPreviewRoot != null)
            {
                return;
            }

            Transform existing = transform.Find("BreakPreviewBadge");
            if (existing is RectTransform existingRect)
            {
                breakPreviewRoot = existingRect;
                breakPreviewBg = existingRect.GetComponent<Image>();
                breakPreviewText = existingRect.GetComponentInChildren<TMP_Text>(true);
                return;
            }

            var pillGo = new GameObject("BreakPreviewBadge", typeof(RectTransform), typeof(Image));
            breakPreviewRoot = pillGo.GetComponent<RectTransform>();
            breakPreviewRoot.SetParent(transform, false);
            breakPreviewRoot.anchorMin = new Vector2(0.5f, 1f);
            breakPreviewRoot.anchorMax = new Vector2(0.5f, 1f);
            breakPreviewRoot.pivot = new Vector2(0.5f, 0f);
            breakPreviewRoot.anchoredPosition = new Vector2(4f, 44f);
            breakPreviewRoot.sizeDelta = new Vector2(64f, 20f);

            breakPreviewBg = pillGo.GetComponent<Image>();
            breakPreviewBg.color = new Color(0.95f, 0.36f, 0.14f, 0.96f);
            breakPreviewBg.raycastTarget = false;

            var textGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            var textRect = textGo.GetComponent<RectTransform>();
            textRect.SetParent(breakPreviewRoot, false);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            breakPreviewText = textGo.GetComponent<TextMeshProUGUI>();
            TMP_FontAsset font = BattleHudIconCatalog.ResolveSafeFont(
                shieldValueText != null ? shieldValueText.font : null);
            if (font != null)
            {
                breakPreviewText.font = font;
            }

            breakPreviewText.text = "BREAK!";
            breakPreviewText.fontSize = 11.5f;
            breakPreviewText.fontStyle = FontStyles.Bold;
            breakPreviewText.alignment = TextAlignmentOptions.Center;
            breakPreviewText.color = Color.white;
            breakPreviewText.enableWordWrapping = false;
            breakPreviewText.raycastTarget = false;

            pillGo.SetActive(false);
        }

        private void EnsureStatusArrow()
        {
            if (statusArrowImage != null)
            {
                return;
            }

            Transform existing = transform.Find("EngageStatusArrow");
            if (existing != null)
            {
                statusArrowImage = existing.GetComponent<Image>();
                return;
            }

            var arrowGo = new GameObject("EngageStatusArrow", typeof(RectTransform), typeof(Image));
            var arrowRect = arrowGo.GetComponent<RectTransform>();
            arrowRect.SetParent(transform, false);
            arrowRect.anchorMin = new Vector2(1f, 1f);
            arrowRect.anchorMax = new Vector2(1f, 1f);
            arrowRect.pivot = new Vector2(1f, 0f);
            arrowRect.anchoredPosition = new Vector2(2f, 5f);
            arrowRect.sizeDelta = new Vector2(22f, 22f);

            statusArrowImage = arrowGo.GetComponent<Image>();
            statusArrowImage.preserveAspect = true;
            statusArrowImage.raycastTarget = false;
            arrowGo.SetActive(false);
        }

        private void EnsureSpecialStatusRow()
        {
            if (specialStatusRow != null)
            {
                return;
            }

            Transform existing = transform.Find("SpecialStatusRow");
            if (existing is RectTransform existingRect)
            {
                specialStatusRow = existingRect;
                Transform rooted = existingRect.Find("RootedIcon");
                if (rooted != null) rootedIconImage = rooted.GetComponent<Image>();
                Transform poison = existingRect.Find("PoisonIcon");
                if (poison != null) poisonIconImage = poison.GetComponent<Image>();
                return;
            }

            var rowGo = new GameObject(
                "SpecialStatusRow",
                typeof(RectTransform),
                typeof(HorizontalLayoutGroup));
            specialStatusRow = rowGo.GetComponent<RectTransform>();
            specialStatusRow.SetParent(transform, false);
            specialStatusRow.anchorMin = new Vector2(1f, 0.5f);
            specialStatusRow.anchorMax = new Vector2(1f, 0.5f);
            specialStatusRow.pivot = new Vector2(0f, 0.5f);
            specialStatusRow.anchoredPosition = new Vector2(5f, 0f);
            specialStatusRow.sizeDelta = new Vector2(52f, SpecialIconSize);

            HorizontalLayoutGroup layout = rowGo.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 3f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            rootedIconImage = CreateSpecialStatusIcon("RootedIcon", specialStatusRow);
            poisonIconImage = CreateSpecialStatusIcon("PoisonIcon", specialStatusRow);

            rowGo.SetActive(false);
        }

        private static Image CreateSpecialStatusIcon(string objectName, Transform parent)
        {
            var go = new GameObject(objectName, typeof(RectTransform), typeof(Image));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(SpecialIconSize, SpecialIconSize);

            Image image = go.GetComponent<Image>();
            image.preserveAspect = true;
            image.raycastTarget = false;
            go.SetActive(false);
            return image;
        }

        private void OnDestroy()
        {
            previewTween?.Kill();
            previewTween = null;
            shieldTween?.Kill();
            shieldTween = null;
            breakPreviewTween?.Kill();
            breakPreviewTween = null;
        }
    }
}
