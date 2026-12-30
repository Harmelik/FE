using System;
using System.Collections.Generic;
using FE.Core;
using FE.Core.Config;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// Fortune's Weave-inspired real-time Combat EXP Strip (bottom-center safe zone above hand cards)
    /// with a synchronized Class Mastery mini-bar + golden star pop burst animation (NO modal for mastery!),
    /// and Option A centered LEVEL UP 9-stat confirmation modal (waits for click / Space / Enter).
    /// Automatically hides on Rewind and lets pending Victory Level-Up modals finish before settlement.
    /// </summary>
    public sealed class BattleLevelUpToastView : MonoBehaviour
    {
        private enum ViewState
        {
            Idle,
            EnteringStrip,
            RollingExp,
            HoldingSimpleStrip,
            FlashingOverflow,
            ExitingStrip,
            ShowingLevelUpModal
        }

        private const float EnterDuration = 0.22f;
        private const float RollDuration = 0.55f;
        private const float SimpleHoldDuration = 0.78f;
        private const float MasteryHoldDuration = 1.15f;
        private const float OverflowFlashDuration = 0.48f;
        private const float OverflowFlashWithMasteryDuration = 0.58f;
        private const float ExitDuration = 0.18f;
        private const float StripPostCombatY = 112f;
        private const float StripIdleMapY = 240f;
        private const float StarPopDuration = 0.52f;
        private const float StarRingDuration = 0.58f;
        private const float MasteryBarFlashDuration = 0.45f;
        private const float StatStaggerInterval = 0.035f;
        private const float ModalConfirmGuardDuration = 0.22f;

        private const float StripNormalHeight = 98f;
        private const float StripUnlockHeight = 120f;

        private static readonly Color StripBgColor = new Color(0.045f, 0.075f, 0.12f, 0.96f);
        private static readonly Color ModalBgColor = new Color(0.04f, 0.068f, 0.11f, 0.98f);
        private static readonly Color ExpCyanColor = new Color(0.286f, 0.773f, 0.910f, 1f);
        private static readonly Color ExpGoldColor = new Color(0.961f, 0.824f, 0.420f, 1f);
        private static readonly Color MasteryEmeraldColor = new Color(0.36f, 0.84f, 0.54f, 1f);
        private static readonly Color MasteryMasteredColor = new Color(0.74f, 0.88f, 0.42f, 1f);
        private static readonly Color MasteryTrackBorder = new Color(0.36f, 0.84f, 0.54f, 0.42f);
        private static readonly Color MasteryMasteredBorder = new Color(0.961f, 0.824f, 0.420f, 0.78f);
        private static readonly Color StarUnmasteredColor = new Color(0.24f, 0.30f, 0.37f, 0.70f);
        private static readonly Color GainGreenBg = new Color(0.10f, 0.28f, 0.20f, 0.88f);
        private static readonly Color GainGreenBorder = new Color(0.36f, 0.84f, 0.54f, 0.82f);
        private static readonly Color NormalCellBg = new Color(0.03f, 0.06f, 0.10f, 0.78f);
        private static readonly Color NormalCellBorder = new Color(0.83f, 0.69f, 0.22f, 0.28f);
        private static readonly Color TextEmerald = new Color(0.36f, 0.84f, 0.54f, 1f);
        private static readonly Color TextMutedSlate = new Color(0.39f, 0.46f, 0.55f, 1f);

        private sealed class StatCellUi
        {
            public Image Bg;
            public Outline Border;
            public TMP_Text Label;
            public TMP_Text Value;
            public TMP_Text Delta;
            public CanvasGroup Group;
        }

        private BattleCommandProcessor commandProcessor;
        private BattleContext battleContext;
        private BattleInputRouter inputRouter;
        private Action onLevelUpConfirmedCallback;
        private Action pendingPostLevelUpCallback;
        private int lastObservedRewindCount;
        private bool suspendedWorldInput;
        private bool prevWorldInputEnabled;

        private Canvas toastCanvas;
        private bool isBuilt;

        // Floating Combat EXP Strip (bottom-center after Clash or above BattleCardHudView)
        private GameObject stripRoot;
        private RectTransform stripRect;
        private CanvasGroup stripCanvasGroup;
        private Image stripBg;
        private Image[] stripBorderLines;
        private TMP_Text stripPortraitGlyph;
        private TMP_Text stripNameText;
        private TMP_Text stripLvText;
        private GameObject stripLevelUpPillRoot;
        private TMP_Text stripExpDeltaText;
        private TMP_Text stripExpNumText;
        private Image stripExpFill;
        private GameObject stripMasteryRowRoot;
        private TMP_Text stripMasteryClassText;
        private Image[] stripMasteryTrackBorders;
        private Image stripMasteryFill;
        private TMP_Text stripMasteryNumText;
        private TMP_Text stripStarText;
        private Image stripStarRingImage;
        private TMP_Text stripUnlockHintText;

        // Centered Option A Level-Up Modal
        private GameObject modalOverlayRoot;
        private RectTransform modalCardRect;
        private TMP_Text modalPortraitGlyph;
        private TMP_Text modalKickerText;
        private TMP_Text modalNameText;
        private TMP_Text modalClassText;
        private TMP_Text modalLvChangeText;
        private readonly StatCellUi[] modalStatCells = new StatCellUi[9];
        private GameObject modalZeroNoteRoot;
        private GameObject modalMasteryBannerRoot;
        private TMP_Text modalMasteryBannerText;
        private TMP_Text modalFooterExpText;
        private TMP_Text modalFooterPromptText;

        // State machine
        private readonly Queue<BattleProgressionGainEvent> pendingQueue = new Queue<BattleProgressionGainEvent>();
        private BattleProgressionGainEvent currentEvent;
        private ViewState viewState = ViewState.Idle;
        private float stateTimer;
        private float modalElapsed;
        private int displayedExp, displayedMastery;
        private int rollStartExp;
        private int rollTargetExp;
        private int rollStartMastery;
        private int rollTargetMastery;
        private int requiredMastery;
        private bool wasAlreadyMastered;
        private bool starAnimActive;
        private float starAnimTimer;
        private bool isCombatDeferred;
        private bool useLowerPostCombatAnchor;
        private float stripTargetY = StripIdleMapY;

        private int modalClosedFrame = -1;
        public bool BlocksBattleInput => viewState == ViewState.ShowingLevelUpModal || modalClosedFrame == Time.frameCount;

        public bool IsBusyOrPending => viewState != ViewState.Idle || pendingQueue.Count > 0;

        public bool HasActiveOrPendingLevelUp
        {
            get
            {
                if (currentEvent != null && currentEvent.HasLevelUp)
                {
                    return true;
                }

                foreach (BattleProgressionGainEvent evt in pendingQueue)
                {
                    if (evt != null && evt.HasLevelUp)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public void Bind(
            BattleCommandProcessor processor,
            BattleContext context = null,
            BattleInputRouter router = null,
            Action onLevelUpConfirmed = null)
        {
            Unbind();
            commandProcessor = processor;
            battleContext = context;
            inputRouter = router;
            onLevelUpConfirmedCallback = onLevelUpConfirmed;
            lastObservedRewindCount = processor != null ? processor.RewindCount : 0;

            if (commandProcessor != null)
            {
                commandProcessor.ProgressionGained += OnProgressionGained;
                commandProcessor.StateChanged += OnProcessorStateChanged;
            }

            EnsureBuilt();
            HideImmediate();
        }

        public void RunAfterPendingLevelUpOrNow(Action callback)
        {
            if (HasActiveOrPendingLevelUp)
            {
                pendingPostLevelUpCallback = callback;
                return;
            }

            HideImmediate();
            callback?.Invoke();
        }

        public void SetCombatDeferred(bool deferred)
        {
            isCombatDeferred = deferred;
            if (!deferred && viewState == ViewState.Idle && pendingQueue.Count > 0)
            {
                useLowerPostCombatAnchor = false;
                StartNextEventOrFinish();
            }
        }

        public System.Collections.IEnumerator FlushAndWaitForCurrentSequenceRoutine(bool lowerPostCombatAnchor = true)
        {
            useLowerPostCombatAnchor = lowerPostCombatAnchor;
            isCombatDeferred = false;
            if (viewState == ViewState.Idle && pendingQueue.Count > 0)
            {
                StartNextEventOrFinish();
            }

            while (viewState != ViewState.Idle || pendingQueue.Count > 0)
            {
                yield return null;
            }

            useLowerPostCombatAnchor = false;
        }

        public void HideImmediate()
        {
            if (viewState == ViewState.ShowingLevelUpModal) modalClosedFrame = Time.frameCount;
            pendingQueue.Clear();
            pendingPostLevelUpCallback = null;
            currentEvent = null;
            viewState = ViewState.Idle;
            stateTimer = 0f;
            modalElapsed = 0f;
            starAnimActive = false;
            starAnimTimer = 0f;
            isCombatDeferred = false;
            useLowerPostCombatAnchor = false;
            RestoreWorldInputIfSuspended();

            if (stripRoot != null)
            {
                stripRoot.SetActive(false);
            }

            if (modalOverlayRoot != null)
            {
                modalOverlayRoot.SetActive(false);
            }
        }

        private void OnProcessorStateChanged(BattleContext _)
        {
            if (commandProcessor == null)
            {
                return;
            }

            if (commandProcessor.RewindCount != lastObservedRewindCount)
            {
                lastObservedRewindCount = commandProcessor.RewindCount;
                HideImmediate();
            }
        }

        private void OnProgressionGained(IReadOnlyList<BattleProgressionGainEvent> events)
        {
            if (events == null || events.Count == 0)
            {
                return;
            }

            EnsureBuilt();
            for (int i = 0; i < events.Count; i++)
            {
                if (events[i] != null)
                {
                    pendingQueue.Enqueue(events[i]);
                }
            }

            if (!isCombatDeferred && viewState == ViewState.Idle)
            {
                StartNextEventOrFinish();
            }
        }

        private void StartNextEventOrFinish()
        {
            starAnimActive = false;
            starAnimTimer = 0f;

            if (pendingQueue.Count == 0)
            {
                currentEvent = null;
                viewState = ViewState.Idle;
                stateTimer = 0f;
                modalElapsed = 0f;
                RestoreWorldInputIfSuspended();
                if (stripRoot != null) stripRoot.SetActive(false);
                if (modalOverlayRoot != null) modalOverlayRoot.SetActive(false);
                TryFlushPostLevelUpCallback();
                return;
            }

            currentEvent = pendingQueue.Dequeue();
            if (modalOverlayRoot != null)
            {
                modalOverlayRoot.SetActive(false);
            }

            RestoreWorldInputIfSuspended();

            if (!HasActiveOrPendingLevelUp && pendingPostLevelUpCallback != null)
            {
                Action cb = pendingPostLevelUpCallback;
                pendingPostLevelUpCallback = null;
                HideImmediate();
                cb.Invoke();
                return;
            }

            SetupAndShowExpStrip(currentEvent);
            rollStartExp = Mathf.Clamp(currentEvent.OldExp, 0, 100);
            rollTargetExp = currentEvent.HasLevelUp ? 100 : Mathf.Clamp(currentEvent.NewExp, 0, 100);
            stateTimer = 0f;
            viewState = ViewState.EnteringStrip;
        }

        private void TryFlushPostLevelUpCallback()
        {
            if (pendingPostLevelUpCallback != null && !HasActiveOrPendingLevelUp)
            {
                Action cb = pendingPostLevelUpCallback;
                pendingPostLevelUpCallback = null;
                cb.Invoke();
            }
        }

        private void SetupAndShowExpStrip(BattleProgressionGainEvent evt)
        {
            BattleUnit unit = battleContext?.Units?.GetUnitById(evt.UnitId);
            string className = ResolveClassName(evt.UnitId);
            if (stripPortraitGlyph != null) stripPortraitGlyph.text = GetMonogram(evt.UnitName);
            if (stripNameText != null) stripNameText.text = evt.UnitName;
            if (stripLvText != null) stripLvText.text = $"LV.{evt.OldLevel}";
            if (stripLevelUpPillRoot != null) stripLevelUpPillRoot.SetActive(false);

            stripTargetY = useLowerPostCombatAnchor ? StripPostCombatY : StripIdleMapY;
            if (stripCanvasGroup != null)
            {
                stripCanvasGroup.alpha = 0f;
            }
            if (stripRect != null)
            {
                stripRect.anchoredPosition = new Vector2(0f, stripTargetY - 18f);
            }

            if (stripExpDeltaText != null)
            {
                stripExpDeltaText.gameObject.SetActive(evt.ExpGained > 0);
                stripExpDeltaText.text = $"EXP +{evt.ExpGained}";
            }

            if (stripExpNumText != null)
            {
                displayedExp = evt.OldExp;
                stripExpNumText.SetText("<b>{0}</b><color=#94A3B8>/100</color>", displayedExp);
            }

            if (stripExpFill != null)
            {
                float ratio = Mathf.Clamp01(evt.OldExp / 100f);
                stripExpFill.fillAmount = ratio;
                stripExpFill.color = Color.Lerp(ExpCyanColor, ExpGoldColor, ratio * 0.65f);
            }

            SetBordersColor(
                stripBorderLines,
                evt.HasLevelUp || evt.NewlyMasteredClass
                    ? PrepUiTheme.GoldBright
                    : PrepUiTheme.GoldBorder);

            // Class mastery mini-bar initialization
            requiredMastery = Math.Max(0, evt.RequiredMasteryExp);
            bool alreadyMastered = !evt.NewlyMasteredClass &&
                                   ((requiredMastery > 0 && evt.NewMasteryExp >= requiredMastery) ||
                                    (unit != null && unit.ClassMastered));
            wasAlreadyMastered = alreadyMastered;
            rollStartMastery = alreadyMastered
                ? Math.Max(1, requiredMastery)
                : Math.Max(0, evt.NewMasteryExp - evt.MasteryGained);
            rollTargetMastery = alreadyMastered
                ? Math.Max(1, requiredMastery)
                : (requiredMastery > 0 ? Math.Min(requiredMastery, evt.NewMasteryExp) : Math.Max(0, evt.NewMasteryExp));

            bool showMasteryRow = requiredMastery > 0 || !string.IsNullOrEmpty(className);
            if (stripMasteryRowRoot != null)
            {
                stripMasteryRowRoot.SetActive(showMasteryRow);
            }

            if (stripMasteryClassText != null)
            {
                stripMasteryClassText.text = string.IsNullOrEmpty(className) ? "职业精通" : className;
            }

            if (stripMasteryFill != null)
            {
                float mRatio = alreadyMastered
                    ? 1f
                    : (requiredMastery > 0 ? Mathf.Clamp01(rollStartMastery / (float)requiredMastery) : 0f);
                stripMasteryFill.fillAmount = mRatio;
                stripMasteryFill.color = alreadyMastered ? MasteryMasteredColor : MasteryEmeraldColor;
            }

            SetBordersColor(stripMasteryTrackBorders, alreadyMastered ? MasteryMasteredBorder : MasteryTrackBorder);

            if (stripMasteryNumText != null)
            {
                if (requiredMastery > 0)
                {
                    displayedMastery = alreadyMastered ? requiredMastery : rollStartMastery;
                    stripMasteryNumText.SetText("{0}/{1}", displayedMastery, requiredMastery);
                }
                else
                {
                    stripMasteryNumText.text = evt.NewMasteryExp.ToString();
                }

                stripMasteryNumText.color = alreadyMastered ? ExpGoldColor : MasteryEmeraldColor;
            }

            if (stripStarText != null)
            {
                stripStarText.rectTransform.localScale = Vector3.one;
                stripStarText.rectTransform.localRotation = Quaternion.identity;
                stripStarText.color = alreadyMastered ? ExpGoldColor : StarUnmasteredColor;
            }

            if (stripStarRingImage != null)
            {
                stripStarRingImage.gameObject.SetActive(false);
                stripStarRingImage.rectTransform.localScale = Vector3.one;
            }

            if (stripUnlockHintText != null)
            {
                stripUnlockHintText.gameObject.SetActive(false);
            }

            if (stripRect != null)
            {
                stripRect.sizeDelta = new Vector2(540f, StripNormalHeight);
            }

            if (stripRoot != null)
            {
                stripRoot.SetActive(true);
            }
        }

        private void StartStarPopAnimation(BattleProgressionGainEvent evt)
        {
            starAnimActive = true;
            starAnimTimer = 0f;

            if (stripMasteryFill != null)
            {
                stripMasteryFill.fillAmount = 1f;
                stripMasteryFill.color = MasteryMasteredColor;
            }

            SetBordersColor(stripMasteryTrackBorders, MasteryMasteredBorder);

            if (stripMasteryNumText != null)
            {
                if (requiredMastery > 0)
                {
                    stripMasteryNumText.text = $"{requiredMastery}/{requiredMastery}";
                }
                stripMasteryNumText.color = ExpGoldColor;
            }

            if (stripStarText != null)
            {
                stripStarText.color = ExpGoldColor;
                stripStarText.rectTransform.localScale = Vector3.zero;
                stripStarText.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -36f);
            }

            if (stripStarRingImage != null)
            {
                stripStarRingImage.gameObject.SetActive(true);
                stripStarRingImage.rectTransform.localScale = Vector3.one * 0.35f;
                Color rc = ExpGoldColor;
                rc.a = 0.95f;
                stripStarRingImage.color = rc;
            }

            if (stripUnlockHintText != null)
            {
                string skillName = Config.IsLoaded && Config.Passive.TryGet(evt.UnlockedMasteryPassiveId, out PassiveConfig p)
                    ? p.Name
                    : "精通特技";
                stripUnlockHintText.text = $"★ 精通达成 · 解锁可继承特技《{skillName}》";
                stripUnlockHintText.gameObject.SetActive(true);
            }

            if (stripRect != null)
            {
                stripRect.sizeDelta = new Vector2(540f, StripUnlockHeight);
            }
        }

        private void UpdateStarPopAnimation(float dt)
        {
            if (!starAnimActive)
            {
                return;
            }

            starAnimTimer += dt;

            // Star scale & rotation bounce: 0 -> 1.42 -> 0.92 -> 1.0
            if (stripStarText != null)
            {
                float p = Mathf.Clamp01(starAnimTimer / StarPopDuration);
                float scale;
                float rotZ;
                if (p < 0.52f)
                {
                    float u = p / 0.52f;
                    scale = Mathf.Lerp(0f, 1.42f, 1f - Mathf.Pow(1f - u, 2f));
                    rotZ = Mathf.Lerp(-36f, 10f, u);
                }
                else if (p < 0.78f)
                {
                    float u = (p - 0.52f) / 0.26f;
                    scale = Mathf.Lerp(1.42f, 0.92f, u);
                    rotZ = Mathf.Lerp(10f, -4f, u);
                }
                else
                {
                    float u = (p - 0.78f) / 0.22f;
                    scale = Mathf.Lerp(0.92f, 1f, u);
                    rotZ = Mathf.Lerp(-4f, 0f, u);
                }

                stripStarText.rectTransform.localScale = Vector3.one * scale;
                stripStarText.rectTransform.localRotation = Quaternion.Euler(0f, 0f, rotZ);
            }

            // Expanding golden ring burst
            if (stripStarRingImage != null)
            {
                float rp = Mathf.Clamp01(starAnimTimer / StarRingDuration);
                float rScale = Mathf.Lerp(0.35f, 2.35f, 1f - Mathf.Pow(1f - rp, 2f));
                stripStarRingImage.rectTransform.localScale = Vector3.one * rScale;
                Color rc = ExpGoldColor;
                rc.a = Mathf.Lerp(0.95f, 0f, rp);
                stripStarRingImage.color = rc;
                if (rp >= 1f)
                {
                    stripStarRingImage.gameObject.SetActive(false);
                }
            }

            // Mastery bar flash pulse
            if (stripMasteryFill != null)
            {
                if (starAnimTimer < MasteryBarFlashDuration)
                {
                    float pulse = Mathf.PingPong(starAnimTimer * 4.5f, 1f);
                    stripMasteryFill.color = Color.Lerp(MasteryMasteredColor, Color.white, pulse * 0.55f);
                }
                else
                {
                    stripMasteryFill.color = MasteryMasteredColor;
                }
            }

            if (starAnimTimer >= Mathf.Max(StarPopDuration, StarRingDuration))
            {
                if (stripMasteryFill != null)
                {
                    stripMasteryFill.color = MasteryMasteredColor;
                }
                if (stripStarRingImage != null)
                {
                    stripStarRingImage.gameObject.SetActive(false);
                }
                starAnimActive = false;
            }
        }

        private void OpenLevelUpModal(BattleProgressionGainEvent evt)
        {
            if (stripRoot != null)
            {
                stripRoot.SetActive(false);
            }
            starAnimActive = false;

            SuspendWorldInput();

            string className = ResolveClassName(evt.UnitId);
            if (modalPortraitGlyph != null) modalPortraitGlyph.text = GetMonogram(evt.UnitName);
            if (modalNameText != null) modalNameText.text = evt.UnitName;
            if (modalClassText != null) modalClassText.text = className;

            modalKickerText.text = evt.NewlyMasteredClass ? "★ LEVEL UP! & CLASS MASTERED" : "★ LEVEL UP!";
            modalLvChangeText.text = $"Lv.{evt.OldLevel} <color=#94A3B8>→</color> <color=#5CD68A>Lv.{evt.NewLevel}</color>";

            StatBlock9Runtime totalGains = SumLevelUpGains(evt.LevelUps);
            BattleUnit unit = battleContext?.Units?.GetUnitById(evt.UnitId);
            int[] values = unit != null
                ? new[]
                {
                    unit.BaseStats.MaxHP,
                    unit.BaseStats.PAtk,
                    unit.BaseStats.MAtk,
                    unit.BaseStats.PhyDef,
                    unit.BaseStats.MagicDef,
                    unit.BaseStats.Speed,
                    unit.BaseStats.Dexterity,
                    unit.BaseStats.Luck,
                    unit.BaseStats.Build
                }
                : null;
            int[] gains =
            {
                totalGains.Hp,
                totalGains.Patk,
                totalGains.Matk,
                totalGains.Pdef,
                totalGains.Mdef,
                totalGains.Spd,
                totalGains.Dex,
                totalGains.Lck,
                totalGains.Build
            };

            int sumGains = 0;
            for (int i = 0; i < 9; i++)
            {
                int g = gains[i];
                sumGains += g;
                StatCellUi cell = modalStatCells[i];
                if (cell == null) continue;

                bool isUp = g > 0;
                cell.Bg.color = isUp ? GainGreenBg : NormalCellBg;
                cell.Border.effectColor = isUp ? GainGreenBorder : NormalCellBorder;
                cell.Value.text = values != null ? values[i].ToString() : (isUp ? $"+{g}" : "-");
                cell.Value.color = isUp ? Color.white : new Color(0.80f, 0.84f, 0.88f, 1f);
                cell.Delta.text = isUp ? $"▲+{g}" : "—";
                cell.Delta.color = isUp ? TextEmerald : TextMutedSlate;
                cell.Group.alpha = 0f;
            }

            bool showZeroNote = sumGains == 0;
            if (modalZeroNoteRoot != null)
            {
                modalZeroNoteRoot.SetActive(showZeroNote);
            }

            if (modalMasteryBannerRoot != null)
            {
                modalMasteryBannerRoot.SetActive(evt.NewlyMasteredClass);
                if (evt.NewlyMasteredClass && modalMasteryBannerText != null)
                {
                    string skillName = Config.IsLoaded && Config.Passive.TryGet(evt.UnlockedMasteryPassiveId, out PassiveConfig p)
                        ? p.Name
                        : "精通特技";
                    string clsDisplay = string.IsNullOrEmpty(className) ? "当前职业" : className;
                    modalMasteryBannerText.text = $"★ {clsDisplay}精通达成（{evt.NewMasteryExp}/{evt.RequiredMasteryExp}） · 解锁可继承特技《{skillName}》";
                }
            }

            if (modalFooterExpText != null)
            {
                modalFooterExpText.text = $"溢出经验已计入：<color=#49C5E8><b>{evt.NewExp}/100</b></color>   ·   EXP +{evt.ExpGained}";
            }

            if (modalCardRect != null)
            {
                float h = 392f;
                if (evt.NewlyMasteredClass) h += 46f;
                if (showZeroNote) h += 40f;
                modalCardRect.sizeDelta = new Vector2(720f, h);
            }

            modalElapsed = 0f;
            viewState = ViewState.ShowingLevelUpModal;
            inputRouter?.Events?.CaptureNavigation();
            if (modalOverlayRoot != null)
            {
                modalOverlayRoot.SetActive(true);
            }
        }

        private void ConfirmCurrentModal()
        {
            if (viewState != ViewState.ShowingLevelUpModal || modalElapsed < ModalConfirmGuardDuration)
            {
                return;
            }

            if (modalOverlayRoot != null)
            {
                modalOverlayRoot.SetActive(false);
            }

            modalClosedFrame = Time.frameCount;
            onLevelUpConfirmedCallback?.Invoke();
            StartNextEventOrFinish();
        }

        private void OnStripClicked()
        {
            if (currentEvent == null)
            {
                return;
            }

            if (viewState == ViewState.EnteringStrip ||
                viewState == ViewState.RollingExp ||
                viewState == ViewState.HoldingSimpleStrip)
            {
                if (currentEvent.HasLevelUp)
                {
                    OpenLevelUpModal(currentEvent);
                }
                else
                {
                    StartNextEventOrFinish();
                }
            }
        }

        private void Update()
        {
            if (viewState == ViewState.Idle || currentEvent == null)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            stateTimer += dt;
            UpdateStarPopAnimation(dt);

            switch (viewState)
            {
                case ViewState.EnteringStrip:
                {
                    float enterDur = Mathf.Max(0.05f, BattlePresentationSettings.ScaleDuration(EnterDuration));
                    float t = Mathf.Clamp01(stateTimer / enterDur);
                    float eased = 1f - Mathf.Pow(1f - t, 3f);
                    if (stripCanvasGroup != null)
                    {
                        stripCanvasGroup.alpha = eased;
                    }
                    if (stripRect != null)
                    {
                        stripRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(stripTargetY - 18f, stripTargetY, eased));
                    }
                    if (t >= 1f)
                    {
                        stateTimer = 0f;
                        viewState = ViewState.RollingExp;
                    }
                    break;
                }

                case ViewState.RollingExp:
                {
                    float rollDur = Mathf.Max(0.08f, BattlePresentationSettings.ScaleDuration(RollDuration));
                    float t = Mathf.Clamp01(stateTimer / rollDur);
                    float eased = 1f - Mathf.Pow(1f - t, 3f);

                    float expVal = Mathf.Lerp(rollStartExp, rollTargetExp, eased);
                    float expRatio = Mathf.Clamp01(expVal / 100f);
                    if (stripExpFill != null)
                    {
                        stripExpFill.fillAmount = expRatio;
                        stripExpFill.color = Color.Lerp(ExpCyanColor, ExpGoldColor, expRatio * 0.72f);
                    }
                    int roundedExp = Mathf.RoundToInt(expVal);
                    if (stripExpNumText != null && displayedExp != roundedExp)
                    {
                        displayedExp = roundedExp;
                        stripExpNumText.SetText("<b>{0}</b><color=#94A3B8>/100</color>", displayedExp);
                    }

                    if (!wasAlreadyMastered && requiredMastery > 0)
                    {
                        float mVal = Mathf.Lerp(rollStartMastery, rollTargetMastery, eased);
                        float mRatio = Mathf.Clamp01(mVal / requiredMastery);
                        if (stripMasteryFill != null)
                        {
                            stripMasteryFill.fillAmount = mRatio;
                        }
                        int roundedMastery = Mathf.RoundToInt(mVal);
                        if (stripMasteryNumText != null && displayedMastery != roundedMastery)
                        {
                            displayedMastery = roundedMastery;
                            stripMasteryNumText.SetText("{0}/{1}", displayedMastery, requiredMastery);
                        }
                    }

                    if (t >= 1f)
                    {
                        if (currentEvent.NewlyMasteredClass)
                        {
                            StartStarPopAnimation(currentEvent);
                        }

                        if (currentEvent.HasLevelUp)
                        {
                            if (stripLvText != null) stripLvText.text = $"LV.{currentEvent.NewLevel}";
                            if (stripLevelUpPillRoot != null) stripLevelUpPillRoot.SetActive(true);
                        }

                        stateTimer = 0f;
                        viewState = currentEvent.HasLevelUp
                            ? ViewState.FlashingOverflow
                            : ViewState.HoldingSimpleStrip;
                    }
                    break;
                }

                case ViewState.HoldingSimpleStrip:
                {
                    float baseHold = currentEvent.NewlyMasteredClass ? MasteryHoldDuration : SimpleHoldDuration;
                    float holdDur = Mathf.Max(0.20f, BattlePresentationSettings.ScaleDuration(baseHold));
                    if (stateTimer >= holdDur)
                    {
                        stateTimer = 0f;
                        viewState = ViewState.ExitingStrip;
                    }
                    break;
                }

                case ViewState.FlashingOverflow:
                {
                    float pulse = Mathf.PingPong(stateTimer * 6f, 1f);
                    if (stripExpFill != null)
                    {
                        stripExpFill.fillAmount = 1f;
                        stripExpFill.color = Color.Lerp(ExpGoldColor, Color.white, pulse * 0.75f);
                    }
                    SetBordersColor(stripBorderLines, Color.Lerp(PrepUiTheme.GoldBright, Color.white, pulse * 0.65f));

                    float baseDur = currentEvent.NewlyMasteredClass ? OverflowFlashWithMasteryDuration : OverflowFlashDuration;
                    float dur = Mathf.Max(0.15f, BattlePresentationSettings.ScaleDuration(baseDur));
                    if (stateTimer >= dur)
                    {
                        OpenLevelUpModal(currentEvent);
                    }
                    break;
                }

                case ViewState.ExitingStrip:
                {
                    float exitDur = Mathf.Max(0.05f, BattlePresentationSettings.ScaleDuration(ExitDuration));
                    float t = Mathf.Clamp01(stateTimer / exitDur);
                    if (stripCanvasGroup != null)
                    {
                        stripCanvasGroup.alpha = 1f - t;
                    }
                    if (stripRect != null)
                    {
                        stripRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(stripTargetY, stripTargetY - 14f, t));
                    }
                    if (t >= 1f)
                    {
                        StartNextEventOrFinish();
                    }
                    break;
                }

                case ViewState.ShowingLevelUpModal:
                {
                    modalElapsed += dt;

                    for (int i = 0; i < 9; i++)
                    {
                        StatCellUi cell = modalStatCells[i];
                        if (cell == null || cell.Group == null) continue;
                        float cellT = Mathf.Clamp01((modalElapsed - i * StatStaggerInterval) / 0.12f);
                        cell.Group.alpha = cellT;
                    }

                    if (modalFooterPromptText != null)
                    {
                        float a = 0.62f + 0.38f * (0.5f + 0.5f * Mathf.Sin(modalElapsed * 4.2f));
                        Color c = PrepUiTheme.GoldBright;
                        c.a = a;
                        modalFooterPromptText.color = c;
                    }

                    if (modalElapsed >= ModalConfirmGuardDuration &&
                        (Input.GetKeyDown(KeyCode.Space) ||
                         Input.GetKeyDown(KeyCode.Return) ||
                         Input.GetKeyDown(KeyCode.KeypadEnter) ||
                         Input.GetKeyDown(KeyCode.JoystickButton0) ||
                         Input.GetKeyDown(KeyCode.JoystickButton1) ||
                         Input.GetKeyDown(KeyCode.Escape)))
                    {
                        ConfirmCurrentModal();
                    }
                    break;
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
            toastCanvas = PrepUiTheme.CreateOverlayCanvas("BattleLevelUpToastCanvas", sortingOrder: 120);
            toastCanvas.transform.SetParent(transform, false);
            RectTransform root = toastCanvas.transform as RectTransform;

            BuildExpStrip(root);
            BuildLevelUpModal(root);
        }

        private void BuildExpStrip(RectTransform root)
        {
            stripBg = PrepUiTheme.CreateHairlinePanel("CombatExpStrip", root, StripBgColor, PrepUiTheme.GoldBorder, 1.5f, out stripBorderLines);
            stripRoot = stripBg.gameObject;
            stripRect = stripBg.rectTransform;
            stripCanvasGroup = stripRoot.AddComponent<CanvasGroup>();

            stripRect.anchorMin = new Vector2(0.5f, 0f);
            stripRect.anchorMax = new Vector2(0.5f, 0f);
            stripRect.pivot = new Vector2(0.5f, 0f);
            stripRect.anchoredPosition = new Vector2(0f, StripIdleMapY);
            stripRect.sizeDelta = new Vector2(540f, StripNormalHeight);

            Button skipBtn = stripRoot.AddComponent<Button>();
            skipBtn.targetGraphic = stripBg;
            skipBtn.transition = Selectable.Transition.None;
            skipBtn.onClick.AddListener(OnStripClicked);

            // Portrait medallion left
            RectTransform portRect = PrepUiTheme.CreateRect("Portrait", stripRect);
            portRect.anchorMin = new Vector2(0f, 0.5f);
            portRect.anchorMax = new Vector2(0f, 0.5f);
            portRect.pivot = new Vector2(0f, 0.5f);
            portRect.anchoredPosition = new Vector2(14f, 0f);
            portRect.sizeDelta = new Vector2(52f, 52f);
            Image portImg = portRect.gameObject.AddComponent<Image>();
            portImg.sprite = BattleHudIconCatalog.GetPortraitFrameSprite();
            portImg.color = new Color(0.28f, 0.72f, 0.96f, 0.95f);
            portImg.preserveAspect = true;
            portImg.raycastTarget = false;
            stripPortraitGlyph = PrepUiTheme.CreateText("Glyph", portRect, "?", 24f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(stripPortraitGlyph.rectTransform, 0f, 2f, 0f, 0f);

            // Top row: Name + LV | EXP +XX | XX/100
            stripNameText = PrepUiTheme.CreateText("UnitName", stripRect, "", 17f, PrepUiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            stripNameText.rectTransform.anchorMin = new Vector2(0f, 1f);
            stripNameText.rectTransform.anchorMax = new Vector2(0f, 1f);
            stripNameText.rectTransform.pivot = new Vector2(0f, 1f);
            stripNameText.rectTransform.anchoredPosition = new Vector2(78f, -10f);
            stripNameText.rectTransform.sizeDelta = new Vector2(180f, 24f);

            stripLvText = PrepUiTheme.CreateText("Lv", stripRect, "LV.1", 13.5f, PrepUiTheme.GoldBright, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            stripLvText.rectTransform.anchorMin = new Vector2(0f, 1f);
            stripLvText.rectTransform.anchorMax = new Vector2(0f, 1f);
            stripLvText.rectTransform.pivot = new Vector2(0f, 1f);
            stripLvText.rectTransform.anchoredPosition = new Vector2(214f, -11f);
            stripLvText.rectTransform.sizeDelta = new Vector2(64f, 22f);

            Image lvPill = PrepUiTheme.CreatePanel("LevelUpPill", stripRect, new Color(1f, 0.878f, 0.490f, 1f), new Color(1f, 0.96f, 0.81f, 1f));
            stripLevelUpPillRoot = lvPill.gameObject;
            lvPill.raycastTarget = false;
            lvPill.rectTransform.anchorMin = new Vector2(0f, 1f);
            lvPill.rectTransform.anchorMax = new Vector2(0f, 1f);
            lvPill.rectTransform.pivot = new Vector2(0f, 1f);
            lvPill.rectTransform.anchoredPosition = new Vector2(278f, -11f);
            lvPill.rectTransform.sizeDelta = new Vector2(86f, 20f);
            TMP_Text lvPillTxt = PrepUiTheme.CreateText("Label", lvPill.transform, "LEVEL UP!", 10.5f, new Color(0.086f, 0.063f, 0.016f, 1f), TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(lvPillTxt.rectTransform);
            stripLevelUpPillRoot.SetActive(false);

            stripExpDeltaText = PrepUiTheme.CreateText("ExpDelta", stripRect, "", 13f, TextEmerald, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            stripExpDeltaText.rectTransform.anchorMin = new Vector2(1f, 1f);
            stripExpDeltaText.rectTransform.anchorMax = new Vector2(1f, 1f);
            stripExpDeltaText.rectTransform.pivot = new Vector2(1f, 1f);
            stripExpDeltaText.rectTransform.anchoredPosition = new Vector2(-106f, -11f);
            stripExpDeltaText.rectTransform.sizeDelta = new Vector2(96f, 22f);

            stripExpNumText = PrepUiTheme.CreateText("ExpNum", stripRect, "", 15f, Color.white, TextAlignmentOptions.MidlineRight, FontStyles.Bold | FontStyles.Italic);
            stripExpNumText.richText = true;
            stripExpNumText.rectTransform.anchorMin = new Vector2(1f, 1f);
            stripExpNumText.rectTransform.anchorMax = new Vector2(1f, 1f);
            stripExpNumText.rectTransform.pivot = new Vector2(1f, 1f);
            stripExpNumText.rectTransform.anchoredPosition = new Vector2(-16f, -10f);
            stripExpNumText.rectTransform.sizeDelta = new Vector2(86f, 24f);

            // Big EXP gauge (10-segment ticks)
            Image track = PrepUiTheme.CreateHairlinePanel("ExpTrack", stripRect, new Color(0.025f, 0.045f, 0.08f, 0.95f), new Color(0.83f, 0.69f, 0.22f, 0.50f), 1f);
            track.rectTransform.anchorMin = new Vector2(0f, 1f);
            track.rectTransform.anchorMax = new Vector2(1f, 1f);
            track.rectTransform.pivot = new Vector2(0.5f, 1f);
            track.rectTransform.offsetMin = new Vector2(78f, -52f);
            track.rectTransform.offsetMax = new Vector2(-16f, -38f);

            RectTransform fillRect = PrepUiTheme.CreateRect("Fill", track.transform);
            PrepUiTheme.Stretch(fillRect, 1.5f, 1.5f, 1.5f, 1.5f);
            stripExpFill = fillRect.gameObject.AddComponent<Image>();
            stripExpFill.sprite = BattleHudIconCatalog.GetSolidWhiteSprite();
            stripExpFill.type = Image.Type.Filled;
            stripExpFill.fillMethod = Image.FillMethod.Horizontal;
            stripExpFill.color = ExpCyanColor;
            stripExpFill.fillAmount = 0f;
            stripExpFill.raycastTarget = false;
            BuildBarTicks(track.transform, 9);

            // Compact Class Mastery mini-bar row directly underneath the big EXP gauge
            RectTransform mRowRect = PrepUiTheme.CreateRect("MasteryMiniRow", stripRect);
            stripMasteryRowRoot = mRowRect.gameObject;
            mRowRect.anchorMin = new Vector2(0f, 1f);
            mRowRect.anchorMax = new Vector2(1f, 1f);
            mRowRect.pivot = new Vector2(0.5f, 1f);
            mRowRect.offsetMin = new Vector2(78f, -86f);
            mRowRect.offsetMax = new Vector2(-16f, -62f);

            stripMasteryClassText = PrepUiTheme.CreateText("ClassName", mRowRect, "职业精通", 12.5f, PrepUiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft);
            stripMasteryClassText.rectTransform.anchorMin = new Vector2(0f, 0f);
            stripMasteryClassText.rectTransform.anchorMax = new Vector2(0f, 1f);
            stripMasteryClassText.rectTransform.pivot = new Vector2(0f, 0.5f);
            stripMasteryClassText.rectTransform.anchoredPosition = Vector2.zero;
            stripMasteryClassText.rectTransform.sizeDelta = new Vector2(88f, 0f);

            Image mTrack = PrepUiTheme.CreateHairlinePanel("MasteryTrack", mRowRect, new Color(0.025f, 0.045f, 0.08f, 0.95f), MasteryTrackBorder, 1f, out stripMasteryTrackBorders);
            mTrack.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            mTrack.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            mTrack.rectTransform.offsetMin = new Vector2(92f, -4f);
            mTrack.rectTransform.offsetMax = new Vector2(-84f, 4f);

            RectTransform mFillRect = PrepUiTheme.CreateRect("MasteryFill", mTrack.transform);
            PrepUiTheme.Stretch(mFillRect, 1f, 1f, 1f, 1f);
            stripMasteryFill = mFillRect.gameObject.AddComponent<Image>();
            stripMasteryFill.sprite = BattleHudIconCatalog.GetSolidWhiteSprite();
            stripMasteryFill.type = Image.Type.Filled;
            stripMasteryFill.fillMethod = Image.FillMethod.Horizontal;
            stripMasteryFill.color = MasteryEmeraldColor;
            stripMasteryFill.fillAmount = 0f;
            stripMasteryFill.raycastTarget = false;

            stripMasteryNumText = PrepUiTheme.CreateText("MasteryNum", mRowRect, "0/60", 12.5f, MasteryEmeraldColor, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            stripMasteryNumText.rectTransform.anchorMin = new Vector2(1f, 0f);
            stripMasteryNumText.rectTransform.anchorMax = new Vector2(1f, 1f);
            stripMasteryNumText.rectTransform.pivot = new Vector2(1f, 0.5f);
            stripMasteryNumText.rectTransform.anchoredPosition = new Vector2(-26f, 0f);
            stripMasteryNumText.rectTransform.sizeDelta = new Vector2(56f, 0f);

            // Dedicated Star slot right of mastery counter
            RectTransform starSlot = PrepUiTheme.CreateRect("StarSlot", mRowRect);
            starSlot.anchorMin = new Vector2(1f, 0.5f);
            starSlot.anchorMax = new Vector2(1f, 0.5f);
            starSlot.pivot = new Vector2(0.5f, 0.5f);
            starSlot.anchoredPosition = new Vector2(-11f, 0f);
            starSlot.sizeDelta = new Vector2(24f, 24f);

            RectTransform ringRect = PrepUiTheme.CreateRect("StarRing", starSlot);
            ringRect.anchorMin = new Vector2(0.5f, 0.5f);
            ringRect.anchorMax = new Vector2(0.5f, 0.5f);
            ringRect.pivot = new Vector2(0.5f, 0.5f);
            ringRect.sizeDelta = new Vector2(22f, 22f);
            stripStarRingImage = ringRect.gameObject.AddComponent<Image>();
            stripStarRingImage.sprite = BattleHudIconCatalog.GetStarRingSprite();
            stripStarRingImage.color = ExpGoldColor;
            stripStarRingImage.raycastTarget = false;
            stripStarRingImage.gameObject.SetActive(false);

            stripStarText = PrepUiTheme.CreateText("StarGlyph", starSlot, "★", 18f, StarUnmasteredColor, TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(stripStarText.rectTransform);

            // Inline unlock hint (expands strip height to 120px when newly mastered)
            stripUnlockHintText = PrepUiTheme.CreateText("UnlockHint", stripRect, "", 12.5f, ExpGoldColor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            stripUnlockHintText.rectTransform.anchorMin = new Vector2(0f, 1f);
            stripUnlockHintText.rectTransform.anchorMax = new Vector2(1f, 1f);
            stripUnlockHintText.rectTransform.pivot = new Vector2(0.5f, 1f);
            stripUnlockHintText.rectTransform.offsetMin = new Vector2(78f, -110f);
            stripUnlockHintText.rectTransform.offsetMax = new Vector2(-16f, -90f);
            stripUnlockHintText.gameObject.SetActive(false);

            stripRoot.SetActive(false);
        }

        private void BuildLevelUpModal(RectTransform root)
        {
            RectTransform overlayRect = PrepUiTheme.CreateRect("LevelUpOverlay", root);
            PrepUiTheme.Stretch(overlayRect);
            modalOverlayRoot = overlayRect.gameObject;

            Image dim = overlayRect.gameObject.AddComponent<Image>();
            dim.color = new Color(0.02f, 0.04f, 0.07f, 0.58f);
            dim.raycastTarget = true;

            Button confirmBtn = modalOverlayRoot.AddComponent<Button>();
            confirmBtn.targetGraphic = dim;
            confirmBtn.transition = Selectable.Transition.None;
            confirmBtn.onClick.AddListener(ConfirmCurrentModal);

            Image card = PrepUiTheme.CreatePanel("LevelUpCard", overlayRect, ModalBgColor, PrepUiTheme.GoldBright);
            modalCardRect = card.rectTransform;
            modalCardRect.anchorMin = new Vector2(0.5f, 0.54f);
            modalCardRect.anchorMax = new Vector2(0.5f, 0.54f);
            modalCardRect.pivot = new Vector2(0.5f, 0.5f);
            modalCardRect.sizeDelta = new Vector2(720f, 410f);

            RectTransform portRect = PrepUiTheme.CreateRect("Portrait", card.transform);
            portRect.anchorMin = new Vector2(0f, 1f);
            portRect.anchorMax = new Vector2(0f, 1f);
            portRect.pivot = new Vector2(0f, 1f);
            portRect.anchoredPosition = new Vector2(26f, -20f);
            portRect.sizeDelta = new Vector2(58f, 58f);
            Image portImg = portRect.gameObject.AddComponent<Image>();
            portImg.sprite = BattleHudIconCatalog.GetPortraitFrameSprite();
            portImg.color = new Color(0.28f, 0.72f, 0.96f, 0.95f);
            portImg.preserveAspect = true;
            portImg.raycastTarget = false;
            modalPortraitGlyph = PrepUiTheme.CreateText("Glyph", portRect, "?", 28f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(modalPortraitGlyph.rectTransform, 0f, 2f, 0f, 0f);

            modalKickerText = PrepUiTheme.CreateText("Kicker", card.transform, "★ LEVEL UP!", 13f, PrepUiTheme.GoldBright, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            modalKickerText.rectTransform.anchorMin = new Vector2(0f, 1f);
            modalKickerText.rectTransform.anchorMax = new Vector2(0.7f, 1f);
            modalKickerText.rectTransform.pivot = new Vector2(0f, 1f);
            modalKickerText.rectTransform.anchoredPosition = new Vector2(98f, -18f);
            modalKickerText.rectTransform.sizeDelta = new Vector2(0f, 22f);

            modalNameText = PrepUiTheme.CreateText("UnitName", card.transform, "", 22f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            modalNameText.rectTransform.anchorMin = new Vector2(0f, 1f);
            modalNameText.rectTransform.anchorMax = new Vector2(0f, 1f);
            modalNameText.rectTransform.pivot = new Vector2(0f, 1f);
            modalNameText.rectTransform.anchoredPosition = new Vector2(98f, -44f);
            modalNameText.rectTransform.sizeDelta = new Vector2(220f, 32f);

            modalClassText = PrepUiTheme.CreateText("ClassName", card.transform, "", 15f, PrepUiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft);
            modalClassText.rectTransform.anchorMin = new Vector2(0f, 1f);
            modalClassText.rectTransform.anchorMax = new Vector2(0f, 1f);
            modalClassText.rectTransform.pivot = new Vector2(0f, 1f);
            modalClassText.rectTransform.anchoredPosition = new Vector2(276f, -48f);
            modalClassText.rectTransform.sizeDelta = new Vector2(180f, 26f);

            TMP_Text lvCap = PrepUiTheme.CreateText("LvCap", card.transform, "等级变化", 12.5f, PrepUiTheme.TextSecondary, TextAlignmentOptions.MidlineRight);
            lvCap.rectTransform.anchorMin = new Vector2(1f, 1f);
            lvCap.rectTransform.anchorMax = new Vector2(1f, 1f);
            lvCap.rectTransform.pivot = new Vector2(1f, 1f);
            lvCap.rectTransform.anchoredPosition = new Vector2(-26f, -18f);
            lvCap.rectTransform.sizeDelta = new Vector2(180f, 20f);

            modalLvChangeText = PrepUiTheme.CreateText("LvChange", card.transform, "", 24f, PrepUiTheme.GoldBright, TextAlignmentOptions.MidlineRight, FontStyles.Bold | FontStyles.Italic);
            modalLvChangeText.richText = true;
            modalLvChangeText.rectTransform.anchorMin = new Vector2(1f, 1f);
            modalLvChangeText.rectTransform.anchorMax = new Vector2(1f, 1f);
            modalLvChangeText.rectTransform.pivot = new Vector2(1f, 1f);
            modalLvChangeText.rectTransform.anchoredPosition = new Vector2(-26f, -42f);
            modalLvChangeText.rectTransform.sizeDelta = new Vector2(220f, 34f);

            Image divTop = PrepUiTheme.CreateDivider("HeaderDivider", card.transform, PrepUiTheme.GoldDim, 1.5f);
            divTop.rectTransform.anchorMin = new Vector2(0f, 1f);
            divTop.rectTransform.anchorMax = new Vector2(1f, 1f);
            divTop.rectTransform.pivot = new Vector2(0.5f, 1f);
            divTop.rectTransform.anchoredPosition = new Vector2(0f, -92f);
            divTop.rectTransform.sizeDelta = new Vector2(-52f, 1.5f);

            RectTransform gridRoot = PrepUiTheme.CreateRect("StatsGrid", card.transform);
            gridRoot.anchorMin = new Vector2(0f, 1f);
            gridRoot.anchorMax = new Vector2(1f, 1f);
            gridRoot.pivot = new Vector2(0.5f, 1f);
            gridRoot.anchoredPosition = new Vector2(0f, -108f);
            gridRoot.sizeDelta = new Vector2(-52f, 174f);

            GridLayoutGroup glg = gridRoot.gameObject.AddComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(214f, 48f);
            glg.spacing = new Vector2(12f, 12f);
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 3;

            string[] labels = { "HP", "力量", "魔力", "物防", "魔防", "速度", "技巧", "幸运", "体格" };
            for (int i = 0; i < 9; i++)
            {
                Image cellBg = PrepUiTheme.CreatePanel($"StatCell_{i}", gridRoot, NormalCellBg, NormalCellBorder);
                CanvasGroup cg = cellBg.gameObject.AddComponent<CanvasGroup>();

                TMP_Text lbl = PrepUiTheme.CreateText("Label", cellBg.transform, labels[i], 14f, PrepUiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                lbl.rectTransform.anchorMin = new Vector2(0f, 0f);
                lbl.rectTransform.anchorMax = new Vector2(0.45f, 1f);
                lbl.rectTransform.offsetMin = new Vector2(14f, 0f);
                lbl.rectTransform.offsetMax = Vector2.zero;

                TMP_Text val = PrepUiTheme.CreateText("Value", cellBg.transform, "0", 19f, Color.white, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
                val.rectTransform.anchorMin = new Vector2(0.4f, 0f);
                val.rectTransform.anchorMax = new Vector2(0.74f, 1f);
                val.rectTransform.offsetMin = Vector2.zero;
                val.rectTransform.offsetMax = Vector2.zero;

                TMP_Text delta = PrepUiTheme.CreateText("Delta", cellBg.transform, "—", 13.5f, TextEmerald, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
                delta.rectTransform.anchorMin = new Vector2(0.72f, 0f);
                delta.rectTransform.anchorMax = new Vector2(1f, 1f);
                delta.rectTransform.offsetMin = Vector2.zero;
                delta.rectTransform.offsetMax = new Vector2(-12f, 0f);

                modalStatCells[i] = new StatCellUi
                {
                    Bg = cellBg,
                    Border = cellBg.GetComponent<Outline>(),
                    Label = lbl,
                    Value = val,
                    Delta = delta,
                    Group = cg
                };
            }

            RectTransform bannersRoot = PrepUiTheme.CreateRect("Banners", card.transform);
            bannersRoot.anchorMin = new Vector2(0f, 0f);
            bannersRoot.anchorMax = new Vector2(1f, 0f);
            bannersRoot.pivot = new Vector2(0.5f, 0f);
            bannersRoot.anchoredPosition = new Vector2(0f, 54f);
            bannersRoot.sizeDelta = new Vector2(-52f, 88f);
            VerticalLayoutGroup bannersVlg = bannersRoot.gameObject.AddComponent<VerticalLayoutGroup>();
            bannersVlg.spacing = 6f;
            bannersVlg.childAlignment = TextAnchor.LowerCenter;
            bannersVlg.childControlWidth = true;
            bannersVlg.childControlHeight = true;
            bannersVlg.childForceExpandWidth = true;
            bannersVlg.childForceExpandHeight = false;

            Image zeroBg = PrepUiTheme.CreatePanel("ZeroNote", bannersRoot, new Color(0.08f, 0.22f, 0.30f, 0.72f), new Color(0.29f, 0.77f, 0.91f, 0.55f));
            zeroBg.gameObject.AddComponent<LayoutElement>().preferredHeight = 32f;
            TMP_Text zeroTxt = PrepUiTheme.CreateText("Txt", zeroBg.transform, "本级无属性跳点（Engage 固定成长无保底，九维余数已继续累加至下一级）。", 12.5f, new Color(0.74f, 0.93f, 0.98f, 1f), TextAlignmentOptions.Center);
            PrepUiTheme.Stretch(zeroTxt.rectTransform, 10f, 2f, 10f, 2f);
            modalZeroNoteRoot = zeroBg.gameObject;
            modalZeroNoteRoot.SetActive(false);

            Image masteryBg = PrepUiTheme.CreatePanel("MasteryBanner", bannersRoot, new Color(0.09f, 0.26f, 0.18f, 0.86f), GainGreenBorder);
            masteryBg.gameObject.AddComponent<LayoutElement>().preferredHeight = 38f;
            modalMasteryBannerText = PrepUiTheme.CreateText("Txt", masteryBg.transform, "", 13.5f, new Color(0.90f, 0.98f, 0.93f, 1f), TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(modalMasteryBannerText.rectTransform, 12f, 2f, 12f, 2f);
            modalMasteryBannerRoot = masteryBg.gameObject;
            modalMasteryBannerRoot.SetActive(false);

            Image divBot = PrepUiTheme.CreateDivider("FooterDivider", card.transform, PrepUiTheme.GoldDim, 1.5f);
            divBot.rectTransform.anchorMin = new Vector2(0f, 0f);
            divBot.rectTransform.anchorMax = new Vector2(1f, 0f);
            divBot.rectTransform.pivot = new Vector2(0.5f, 0f);
            divBot.rectTransform.anchoredPosition = new Vector2(0f, 44f);
            divBot.rectTransform.sizeDelta = new Vector2(-52f, 1.5f);

            modalFooterExpText = PrepUiTheme.CreateText("FooterExp", card.transform, "", 13f, PrepUiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft);
            modalFooterExpText.richText = true;
            modalFooterExpText.rectTransform.anchorMin = new Vector2(0f, 0f);
            modalFooterExpText.rectTransform.anchorMax = new Vector2(0.52f, 0f);
            modalFooterExpText.rectTransform.pivot = new Vector2(0f, 0f);
            modalFooterExpText.rectTransform.anchoredPosition = new Vector2(26f, 10f);
            modalFooterExpText.rectTransform.sizeDelta = new Vector2(0f, 26f);

            modalFooterPromptText = PrepUiTheme.CreateText("FooterPrompt", card.transform, "点击任意处 / 按 [空格] 或 [回车] 继续 ▶", 13.5f, PrepUiTheme.GoldBright, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            modalFooterPromptText.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            modalFooterPromptText.rectTransform.anchorMax = new Vector2(1f, 0f);
            modalFooterPromptText.rectTransform.pivot = new Vector2(1f, 0f);
            modalFooterPromptText.rectTransform.anchoredPosition = new Vector2(-26f, 10f);
            modalFooterPromptText.rectTransform.sizeDelta = new Vector2(0f, 26f);

            modalOverlayRoot.SetActive(false);
        }

        private static void BuildBarTicks(Transform parent, int tickCount)
        {
            for (int i = 1; i <= tickCount; i++)
            {
                float x = i / (float)(tickCount + 1);
                RectTransform tick = PrepUiTheme.CreateRect($"Tick_{i}", parent);
                tick.anchorMin = new Vector2(x, 0f);
                tick.anchorMax = new Vector2(x, 1f);
                tick.offsetMin = new Vector2(-0.5f, 0f);
                tick.offsetMax = new Vector2(0.5f, 0f);
                Image img = tick.gameObject.AddComponent<Image>();
                img.color = new Color(0.03f, 0.05f, 0.08f, 0.72f);
                img.raycastTarget = false;
            }
        }

        private string ResolveClassName(UnitId unitId)
        {
            BattleUnit unit = battleContext?.Units?.GetUnitById(unitId);
            if (unit != null && unit.ClassConfigId > 0 && Config.IsLoaded && Config.Class.TryGet(unit.ClassConfigId, out ClassConfig cls))
            {
                return cls.Name;
            }

            return unit?.UnitClass != null ? unit.UnitClass.DisplayName : string.Empty;
        }

        private static void SetBordersColor(Image[] borders, Color color)
        {
            if (borders == null) return;
            for (int i = 0; i < borders.Length; i++)
            {
                if (borders[i] != null) borders[i].color = color;
            }
        }

        private static string GetMonogram(string displayName)
        {
            return string.IsNullOrEmpty(displayName) ? "?" : displayName.Substring(0, 1);
        }

        private void SuspendWorldInput()
        {
            if (suspendedWorldInput || inputRouter == null || !inputRouter.WorldInputEnabled)
            {
                return;
            }

            prevWorldInputEnabled = true;
            inputRouter.SetWorldInputEnabled(false);
            suspendedWorldInput = true;
        }

        private void RestoreWorldInputIfSuspended()
        {
            if (!suspendedWorldInput)
            {
                return;
            }

            suspendedWorldInput = false;
            if (inputRouter != null)
            {
                inputRouter.SetWorldInputEnabled(prevWorldInputEnabled);
            }
        }

        private static StatBlock9Runtime SumLevelUpGains(IReadOnlyList<LevelUpResult> levelUps)
        {
            StatBlock9Runtime sum = default;
            if (levelUps == null) return sum;
            for (int i = 0; i < levelUps.Count; i++)
            {
                StatBlock9Runtime g = levelUps[i].Gains;
                sum.Hp += g.Hp;
                sum.Patk += g.Patk;
                sum.Matk += g.Matk;
                sum.Pdef += g.Pdef;
                sum.Mdef += g.Mdef;
                sum.Spd += g.Spd;
                sum.Dex += g.Dex;
                sum.Lck += g.Lck;
                sum.Build += g.Build;
            }

            return sum;
        }

        private void Unbind()
        {
            RestoreWorldInputIfSuspended();
            if (commandProcessor != null)
            {
                commandProcessor.ProgressionGained -= OnProgressionGained;
                commandProcessor.StateChanged -= OnProcessorStateChanged;
                commandProcessor = null;
            }

            battleContext = null;
            inputRouter = null;
            onLevelUpConfirmedCallback = null;
        }

        private void OnDestroy()
        {
            Unbind();
        }
    }
}
