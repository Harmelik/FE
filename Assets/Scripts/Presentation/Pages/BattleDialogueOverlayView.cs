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
        private int cursor, page, openedFrame, lastAdvance = -1;
        private bool showing, announcing;
        private Action cancel, afterDialogue;
        private bool savedNavigation;
        private EventSystem events;
        public bool Pending => cursor < context.MapEvents.DialogueLog.Count;
        public bool BlocksInput => Pending || cancel != null || lastAdvance == Time.frameCount;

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
            skip.onClick.AddListener(() => Advance(true));
            blocker.gameObject.SetActive(false);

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
            if (string.IsNullOrWhiteSpace(message)) return;
            messages.Enqueue(message);
            if (!announcing) StartCoroutine(ShowReports());
        }

        private IEnumerator ShowReports()
        {
            announcing = true;
            while (messages.Count > 0)
            {
                notice.text = messages.Dequeue();
                for (float t = 0; t < 3.1f; t += Time.unscaledDeltaTime)
                {
                    toast.alpha = Mathf.Clamp01(Mathf.Min(t, 3.1f - t) / .15f);
                    yield return null;
                }
                toast.alpha = 0;
            }
            announcing = false;
        }

        public void Sync(BattleContext battle)
        {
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

        private readonly HashSet<int> announcedWaves = new();

        public void ResetAfterRewind()
        {
            StopAllCoroutines();
            messages.Clear();
            announcing = showing = false;
            toast.alpha = 0;
            blocker.gameObject.SetActive(false);
            RestoreNavigation();
            afterDialogue = null;
            page = 0;
            cursor = context.MapEvents.DialogueLog.Count;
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
                RestoreNavigation();
                var callback = afterDialogue;
                afterDialogue = null;
                callback?.Invoke();
                return;
            }
            var lines = log[cursor].Lines;
            var line = lines[page];
            var speakerName = string.IsNullOrWhiteSpace(line.SpeakerName) ? "战场" : line.SpeakerName;
            bool hostile = speakerName.Contains("敌") || (line.PortraitKey?.Contains("enemy") ?? false);
            foreach (var unit in context.Units.AllUnits)
                if (unit.DisplayName == speakerName) hostile = unit.Fac == Faction.Enemy;
            portrait.color = hostile ? InkBgRowInvalid : InkBgRowSelected;
            badge.color = hostile ? ErrorRed : CyanGlow;
            badge.text = "◆\n" + speakerName.Substring(0, 1);
            speaker.text = speakerName;
            body.text = line.Text;
            counter.text = $"{page + 1} / {lines.Count}         ▼ 点击 / 空格 继续";
            openedFrame = Time.frameCount;
            blocker.gameObject.SetActive(true);
        }

        private void Advance(bool skip)
        {
            if (!dialogueBar.activeInHierarchy || Time.frameCount <= openedFrame) return;
            lastAdvance = Time.frameCount;
            if (skip) { cursor++; page = 0; }
            else page++;
            DisplayPage();
        }

        private void Update()
        {
            if (cancel != null)
            {
                if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1)) cancel();
                return;
            }
            if (!dialogueBar.activeInHierarchy) return;
            if (Input.GetKeyDown(KeyCode.Escape)) Advance(true);
            else if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) ||
                     Input.GetKeyDown(KeyCode.KeypadEnter)) Advance(false);
        }

        private void CaptureNavigation()
        {
            events = EventSystem.current;
            if (events == null) return;
            savedNavigation = events.sendNavigationEvents;
            events.SetSelectedGameObject(null);
            events.sendNavigationEvents = false;
        }

        private void RestoreNavigation()
        {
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
                RestoreNavigation();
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
