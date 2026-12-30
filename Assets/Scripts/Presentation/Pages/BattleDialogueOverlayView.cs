using System;
using System.Collections;
using System.Collections.Generic;
using FE.Core;
using FE.Core.Config;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static FE.Presentation.PrepUiTheme;

namespace FE.Presentation
{
    public sealed class BattleDialogueOverlayView : MonoBehaviour
    {
        private BattleSelectionController selection;
        private BattleCombatPresentationController combat;
        private BattleLevelUpToastView progression;
        private BattleContext context;
        private RectTransform blocker;
        private GameObject dialogueBar;
        private TMP_Text speaker, body, badge, counter, notice;
        private Image portrait;
        private CanvasGroup toast;
        private readonly Queue<string> messages = new();
        private readonly HashSet<UnitId> spawned = new();
        internal Action HandRewardRecovered { get; set; }
        private int enemyCursor;
        private int cursor, page, openedFrame, lastAdvance = -1;
        private bool showing, previewing;
        private float reportElapsed;
        private Action cancel, afterDialogue;
        private bool savedNavigation;
        private EventSystem events;
        private readonly List<Button> choices = new();
        private Button continueButton, skipButton;
        private TMP_Text focusMarker;
        private int focusIndex;
        private bool LevelUpBlocks => progression != null && progression.BlocksBattleInput;
        internal bool AcceptsNavigation => !LevelUpBlocks && Time.frameCount > openedFrame &&
            lastAdvance != Time.frameCount && choices.Count > 0;
        public bool Pending => cursor < context.MapEvents.DialogueLog.Count;
        public bool BlocksInput => LevelUpBlocks || Pending || cancel != null || lastAdvance == Time.frameCount;

        public static BattleDialogueOverlayView Create(BattleContext battle, BattleSelectionController selection,
            BattleCombatPresentationController combat, BattleLevelUpToastView progression)
        {
            var canvas = CreateOverlayCanvas("BattleEvents", 110);
            var view = canvas.gameObject.AddComponent<BattleDialogueOverlayView>();
            view.context = battle;
            view.selection = selection;
            view.combat = combat;
            view.progression = progression;
            view.Build();
            return view;
        }

        internal static void Place(Transform target, float x, float y, float width, float height,
            float anchorX = .5f, float anchorY = .5f)
        {
            var rect = (RectTransform)target;
            rect.anchorMin = rect.anchorMax = new Vector2(anchorX, anchorY);
            rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y);
        }

        internal static TMP_Text Label(Transform parent, string value, int size, Color color,
            float x, float y, float width, float height, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var text = CreateText("Label", parent, value, size, color, align, FontStyles.Normal, true);
            Place(text.transform, x, y, width, height);
            text.enableAutoSizing = true;
            text.fontSizeMin = size * .72f;
            text.fontSizeMax = size;
            return text;
        }

        private void Build()
        {
            blocker = CreatePanel("Dialogue", transform, new Color(0, 0, 0, .12f)).rectTransform;
            Stretch(blocker);
            var bar = CreateButton("Continue", blocker, null, 20, InkBgDark, GoldBright, GoldBorder);
            continueButton = bar;
            dialogueBar = bar.gameObject;
            Place(bar.transform, 0, 161, 1260, 252, .5f, 0);
            bar.onClick.AddListener(() => Advance(false));
            var root = bar.transform;
            portrait = CreatePanel("Portrait", root, InkBgRow, GoldDim);
            Place(portrait.transform, -504, 0, 184, 194);
            badge = Label(portrait.transform, "", 42, GoldBright, 0, 0, 166, 166);
            speaker = Label(root, "", 29, GoldBright, -74, 83, 604, 46, TextAlignmentOptions.Left);
            speaker.fontStyle = FontStyles.Bold;
            body = Label(root, "", 26, TextPrimary, 108, -2, 968, 114, TextAlignmentOptions.Left);
            counter = Label(root, "", 19, TextSecondary, 108, -88, 968, 34, TextAlignmentOptions.Right);
            var skip = CreateButton("Skip", root, "跳过  Esc", 19, InkBgRow, GoldBright, GoldDim);
            Place(skip.transform, 518, 83, 150, 40);
            skipButton = skip;
            skip.onClick.AddListener(() => Advance(true));
            blocker.gameObject.SetActive(false);
            focusMarker = Label(transform, "▶", 24, GoldBright, 0, 0, 32, 36);
            focusMarker.raycastTarget = false;
            focusMarker.gameObject.SetActive(false);

            var panel = CreatePanel("Report", transform, InkBgDark, GoldBorder);
            panel.raycastTarget = false;
            Place(panel.transform, 0, -64, 740, 64, .5f, 1);
            toast = panel.gameObject.AddComponent<CanvasGroup>();
            toast.blocksRaycasts = false;
            toast.interactable = false;
            notice = Label(panel.transform, "", 22, GoldBright, 0, 0, 708, 58);
            toast.alpha = 0;
        }

        public void Report(string message)
        {
            if (previewing || string.IsNullOrWhiteSpace(message)) return;
            messages.Enqueue(message);
        }

        internal void SetPreviewing(bool active)
        {
            previewing = active;
            if (active) toast.alpha = 0;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private float debugRemaining;

        internal void ReportDebugImmediate(string message)
        {
            if (previewing || string.IsNullOrWhiteSpace(message) || notice == null || toast == null) return;
            debugRemaining = 3.1f;
            notice.text = message;
            toast.alpha = 1f;
        }
#endif

        private void StopReports()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            debugRemaining = 0;
#endif
            messages.Clear();
            reportElapsed = 0;
            toast.alpha = 0;
            notice.text = string.Empty;
        }

        private void UpdateReports()
        {
            if (previewing) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (debugRemaining > 0)
            {
                debugRemaining -= Time.unscaledDeltaTime;
                toast.alpha = debugRemaining > 0 ? 1f : 0f;
                return;
            }
#endif
            // Keep the current report in the queue until its visible time is exhausted.
            if (messages.Count == 0) return;
            notice.text = messages.Peek();
            reportElapsed += Time.unscaledDeltaTime;
            toast.alpha = Mathf.Clamp01(Mathf.Min(reportElapsed, 3.1f - reportElapsed) / .15f);
            if (reportElapsed < 3.1f) return;
            messages.Dequeue();
            reportElapsed = 0;
        }

        public void Sync(BattleContext battle)
        {
            if (previewing) return;
            var actions = battle.MapEvents.EnemyActionLog;
            if (enemyCursor > actions.Count)
            {
                StopReports();
                enemyCursor = actions.Count;
            }
            bool refreshHand = false;
            while (enemyCursor < actions.Count)
            {
                var action = actions[enemyCursor++];
                var point = action.InteractableId is int id ? battle.MapEvents.GetInteractable(id)?.Config : null;
                var name = battle.Units.GetUnitById(action.EnemyUnitId)?.DisplayName ?? "敌军";
                string reward = point == null || action.Kind == EnemyMapEventKind.VillageDestroyed
                    ? null : BattleInventoryOverflowModalView.RewardSummary(point, compact: true);
                switch (action.Kind)
                {
                    case EnemyMapEventKind.ChestStolen:
                        Report($"⚠ {name}盗走了宝箱《{reward}》，正逃往敌方逃跑点！");
                        break;
                    case EnemyMapEventKind.ChestRecovered:
                        bool hand = HasReward(point, StageRewardKindCfg.CardToHand);
                        refreshHand |= hand;
                        string destination = hand ? "卡牌已入手牌" : "";
                        destination += BattleInventoryOverflowModalView.UnlockNotice(point);
                        if (HasReward(point, StageRewardKindCfg.Weapon) || HasReward(point, StageRewardKindCfg.Item))
                        {
                            destination += action.ConvoyItemCount == 0
                                ? "  物品已入背包"
                                : $"  {action.ConvoyItemCount} 件送入运输队";
                        }
                        Report($"★ 击破{name}，夺回《{reward}》！{destination}");
                        break;
                    case EnemyMapEventKind.Escaped:
                        Report(point == null ? $"• {name}已从敌方逃跑点撤离战场。"
                            : $"× {name}携《{reward}》逃离战场，战利品已永久丢失！");
                        break;
                    case EnemyMapEventKind.VillageDestroyed:
                        var title = string.IsNullOrWhiteSpace(point?.Title) ? "村庄" : point.Title;
                        Report($"× {name}摧毁了{title}，村庄奖励已永久作废！");
                        break;
                }
            }
            if (refreshHand) HandRewardRecovered?.Invoke();

            var log = battle.MapEvents.DialogueLog;
            if (cursor > log.Count) cursor = log.Count;
            foreach (var wave in battle.MapEvents.Reinforcements)
            {
                if (!wave.SpawnedUnitId.HasValue || !spawned.Add(wave.SpawnedUnitId.Value)) continue;
                if (announcedWaves.Add(wave.WaveId))
                    Report(string.IsNullOrWhiteSpace(wave.Config.AnnounceText)
                        ? "敌军援兵已抵达（本回合不会行动）" : wave.Config.AnnounceText);
            }
            announcedWaves.Clear();
            if (Pending && !showing)
            {
                showing = true;
                StartCoroutine(Present());
            }
        }

        private static bool HasReward(StageInteractableConfig point, StageRewardKindCfg kind) =>
            point?.RewardKind == kind || point?.SecondaryRewardKind == kind;

        private readonly HashSet<int> announcedWaves = new();

        public void ResetAfterRewind()
        {
            StopReports();
            StopAllCoroutines();
            showing = false;
            blocker.gameObject.SetActive(false);
            RestoreNavigation();
            afterDialogue = null;
            page = 0;
            cursor = context.MapEvents.DialogueLog.Count;
            enemyCursor = context.MapEvents.EnemyActionLog.Count;
            spawned.Clear();
            foreach (var wave in context.MapEvents.Reinforcements)
                if (wave.SpawnedUnitId.HasValue) spawned.Add(wave.SpawnedUnitId.Value);
        }

        public void WhenFinished(Action next)
        {
            if (Pending) afterDialogue += next;
            else next();
        }

        private IEnumerator Present()
        {
            // Intercept the next input immediately, even while the combat animation finishes.
            CaptureNavigation();
            dialogueBar.SetActive(false);
            blocker.gameObject.SetActive(true);
            // StateChanged fires inside Execute, before combat presentation starts.
            yield return null;
            while (selection.IsResolvingCombat || (combat != null && combat.IsPresentingCombat) ||
                   (progression != null && progression.IsBusyOrPending)) yield return null;
            dialogueBar.SetActive(true);
            DisplayPage();
        }

        private void DisplayPage()
        {
            var log = context.MapEvents.DialogueLog;
            while (cursor < log.Count && page >= log[cursor].Lines.Count)
            {
                cursor++;
                page = 0;
            }
            if (!Pending)
            {
                blocker.gameObject.SetActive(false);
                showing = false;
                ClearChoices();
                var callback = afterDialogue;
                afterDialogue = null;
                callback?.Invoke();
                return;
            }
            var lines = log[cursor].Lines;
            var line = lines[page];
            var speakerName = string.IsNullOrWhiteSpace(line.SpeakerName) ? "战场" : line.SpeakerName;
            string key = line.PortraitKey ?? string.Empty;
            bool hostile = key.StartsWith("empire_", StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith("enemy", StringComparison.OrdinalIgnoreCase) || speakerName.Contains("敌");
            foreach (var unit in context.Units.AllUnits)
            {
                if (unit.DisplayName != speakerName) continue;
                hostile = unit.Fac == Faction.Enemy;
                break;
            }
            speaker.color = hostile ? ErrorRed : CyanGlow;
            portrait.color = hostile ? InkBgRowInvalid : InkBgRowSelected;
            badge.color = hostile ? ErrorRed : CyanGlow;
            badge.text = "◆\n" + speakerName.Substring(0, 1);
            speaker.text = speakerName;
            body.text = line.Text;
            counter.text = $"{page + 1} / {lines.Count}         ▼ 点击 / 空格 继续";
            blocker.gameObject.SetActive(true);
            SetChoices(continueButton, skipButton);
        }

        private void Advance(bool skip)
        {
            if (!dialogueBar.activeInHierarchy || Time.frameCount <= openedFrame) return;
            lastAdvance = Time.frameCount;
            if (skip) { cursor++; page = 0; }
            else page++;
            DisplayPage();
        }

        internal void SetChoices(params Button[] buttons)
        {
            openedFrame = Time.frameCount;
            choices.Clear();
            choices.AddRange(buttons);
            focusIndex = -1;
            MoveFocus(1);
        }

        internal void MoveFocus(int direction)
        {
            for (int n = 0; n < choices.Count; n++)
            {
                focusIndex = (focusIndex + direction + choices.Count) % choices.Count;
                Button choice = choices[focusIndex];
                if (!choice.isActiveAndEnabled || !choice.IsInteractable()) continue;
                Focus(choice);
                return;
            }
        }

        private void Focus(Button choice)
        {
            if (events != null && !events.alreadySelecting) events.SetSelectedGameObject(choice.gameObject);
            var marker = focusMarker.rectTransform;
            marker.SetParent(choice.transform, false);
            Place(marker, -19, 0, 32, 36, 0, .5f);
            marker.gameObject.SetActive(true);
        }

        internal void SubmitFocused()
        {
            var button = choices[focusIndex];
            if (button.isActiveAndEnabled && button.IsInteractable()) button.onClick.Invoke();
        }

        internal void CancelFocused()
        {
            if (cancel != null) CancelModal();
            else Advance(true);
        }

        private void ClearChoices()
        {
            choices.Clear();
            if (focusMarker == null) return;
            focusMarker.gameObject.SetActive(false);
            focusMarker.rectTransform.SetParent(transform, false);
        }

        private void LateUpdate()
        {
            UpdateReports();
            if (previewing) return;
            // Keep Unity's automatic Submit disabled until every Update has consumed the closing press.
            if (!Pending && cancel == null && !LevelUpBlocks)
            {
                RestoreNavigation();
                return;
            }
            if (choices.Count == 0 || events == null || LevelUpBlocks) return;
            var selected = events.currentSelectedGameObject;
            if (selected == choices[focusIndex].gameObject) return;
            for (int i = 0; i < choices.Count; i++)
            {
                if (choices[i].gameObject != selected) continue;
                if (choices[i].IsInteractable()) focusIndex = i;
                break;
            }
            Focus(choices[focusIndex]);
        }

        internal void CaptureNavigation()
        {
            if (events != null) return;
            events = EventSystem.current;
            if (events == null) return;
            savedNavigation = events.sendNavigationEvents;
            events.SetSelectedGameObject(null);
            events.sendNavigationEvents = false;
        }

        private void RestoreNavigation()
        {
            if (choices.Count != 0) ClearChoices();
            if (events != null) events.sendNavigationEvents = savedNavigation;
            events = null;
        }

        private void OnDisable() => RestoreNavigation();

        internal RectTransform OpenModal(string title, float height, Action back, out Action close)
        {
            CaptureNavigation();
            var shade = CreatePanel("ModalBackdrop", transform, InkBackdrop);
            Stretch(shade.rectTransform);
            var panel = CreatePanel("Modal", shade.transform, InkBgDark, GoldBorder);
            Place(panel.transform, 0, 0, 900, height);
            Label(panel.transform, title, 27, GoldBright, 0, height / 2 - 49, 840, 58);
            void Close()
            {
                cancel = null;
                lastAdvance = Time.frameCount;
                ClearChoices();
                shade.gameObject.SetActive(false);
                Destroy(shade.gameObject);
            }
            close = Close;
            cancel = () => { Close(); back(); };
            return panel.rectTransform;
        }

        internal void CancelModal() => cancel?.Invoke();
    }
}
