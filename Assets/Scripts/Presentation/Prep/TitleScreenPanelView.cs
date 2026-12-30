using System;
using System.Collections.Generic;
using FE.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static FE.Presentation.PrepUiTheme;
using static FE.Presentation.CampaignUi;

namespace FE.Presentation
{
    internal static class CampaignUi
    {
        internal static void LinkButtons(IList<Button> buttons)
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                var previous = buttons[(i + buttons.Count - 1) % buttons.Count];
                var next = buttons[(i + 1) % buttons.Count];
                buttons[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = previous, selectOnLeft = previous,
                    selectOnDown = next, selectOnRight = next
                };
            }
        }

        internal static void Place(RectTransform rect, float ax, float ay, float x, float y, float w, float h)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(ax, ay);
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(w, h);
        }

        internal static TMP_Text Caption(Transform parent, string text, float size, Color color,
            float x, float y, float width, float height, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var label = CreateText("Caption", parent, text, size, color, align, enableWordWrap: true);
            Place(label.rectTransform, .5f, .5f, x, y, width, height);
            label.enableAutoSizing = true;
            label.fontSizeMax = size;
            label.fontSizeMin = 14;
            return label;
        }

        internal static Button Choice(Transform parent, string text, float x, float y, float w, float h, Action action)
        {
            var button = CreateButton("Choice", parent, text, 24, InkBgDark, GoldBright, GoldBorder);
            Place((RectTransform)button.transform, .5f, .5f, x, y, w, h);
            button.onClick.AddListener(() => action());
            return button;
        }
    }

    // Own navigation while the overlay is visible. The EventSystem still handles pointer clicks.
    public abstract class CampaignOverlay : MonoBehaviour
    {
        protected PrepSaveLoadModalView modal;
        private EventSystem events;
        private bool previousNavigation;
        private IList<Button> choices;
        private int index, blockedFrame;
        private readonly GridNavigationRepeater repeat = new GridNavigationRepeater(.38f, .15f);
        private Vector3 mouse;
        private Color original;
        private Func<object> currentPad;
        private object pad;
        private Func<Vector2> readDpad;

        protected int Selected => index;
        protected virtual bool HoverSelects => true;
        protected virtual Vector2 NavigationDirection(Vector2 direction) => direction;

        protected void OnEnable()
        {
            events = EventSystem.current;
            if (events == null)
                events = new GameObject("CampaignEventSystem", typeof(EventSystem), typeof(StandaloneInputModule)).GetComponent<EventSystem>();
            previousNavigation = events.sendNavigationEvents;
            events.sendNavigationEvents = false;
            events.SetSelectedGameObject(null);
            mouse = Input.mousePosition;
            // FE.Presentation has no hard dependency on the Input System assembly.
            // Bind typed readers once, since legacy axes only expose the stick.
            var getter = Type.GetType("UnityEngine.InputSystem.Gamepad, Unity.InputSystem")?
                .GetProperty("current")?.GetGetMethod();
            if (getter != null) currentPad = (Func<object>)getter.CreateDelegate(typeof(Func<object>));
        }

        protected void OnDisable()
        {
            if (events != null)
            {
                events.SetSelectedGameObject(null);
                events.sendNavigationEvents = previousNavigation;
            }
        }

        private Vector2 ReadDirection()
        {
            var device = currentPad?.Invoke();
            if (device != pad)
            {
                pad = device;
                var control = pad?.GetType().GetProperty("dpad")?.GetValue(pad);
                var read = control?.GetType().GetMethod("ReadValue", Type.EmptyTypes);
                readDpad = read == null ? null : (Func<Vector2>)read.CreateDelegate(typeof(Func<Vector2>), control);
            }
            Vector2 dir = readDpad?.Invoke() ?? Vector2.zero;
            return dir == Vector2.zero ? new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")) : dir;
        }

        protected void BuildModal()
        {
            modal = CreateRect("Archive", transform).gameObject.AddComponent<PrepSaveLoadModalView>();
            modal.gameObject.SetActive(false);
            modal.ChoicesChanged = () => Navigate(modal.Choices.ToArray(), modal.DefaultChoice);
        }

        protected void Navigate(IList<Button> buttons, int start)
        {
            Restore();
            choices = buttons;
            blockedFrame = Time.frameCount;
            repeat.Reset();
            Focus(start);
            mouse = Input.mousePosition;
        }

        private void Restore()
        {
            if (choices != null && index < choices.Count && choices[index] != null)
                choices[index].image.color = original;
        }

        private void Focus(int next)
        {
            index = next;
            var button = choices[next];
            original = button.image.color;
            button.image.color = new Color(.26f, .39f, .44f, 1f);
            button.Select();
        }

        protected abstract void Cancel();
        protected virtual void Submit() => choices[index].onClick.Invoke();

        protected void LateUpdate()
        {
            if (blockedFrame == Time.frameCount || choices == null) return;
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.JoystickButton1) || Input.GetMouseButtonDown(1))
            {
                if (modal.IsOpen) modal.Close();
                else Cancel();
                return;
            }

            int next = index;
            Vector3 point = Input.mousePosition;
            if (HoverSelects && point != mouse)
            {
                mouse = point;
                for (int i = 0; i < choices.Count; i++)
                    if (choices[i].interactable && RectTransformUtility.RectangleContainsScreenPoint(
                            (RectTransform)choices[i].transform, point)) next = i;
            }

            Vector2 dir = modal.IsOpen ? ReadDirection() : NavigationDirection(ReadDirection());
            float axis = Mathf.Abs(dir.x) > Mathf.Abs(dir.y) ? dir.x : -dir.y;
            GridDirection? direction = axis > .55f ? GridDirection.Down : axis < -.55f ? GridDirection.Up : null;
            if (repeat.TryUpdate(direction, Time.unscaledTime, out var movement))
            {
                int step = movement == GridDirection.Down ? 1 : -1;
                do next = (next + step + choices.Count) % choices.Count;
                while (!choices[next].interactable);
            }
            if (next != index)
            {
                Restore();
                Focus(next);
            }
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) ||
                Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.JoystickButton0))
            {
                if (modal.IsOpen) choices[index].onClick.Invoke();
                else Submit();
            }
        }
    }

    public sealed class TitleScreenPanelView : CampaignOverlay
    {
        private Button[] menu, cards;
        private RectTransform main, difficulty;
        private Action<int> start;
        private Action<CampaignProgressState, string> load;
        private IReadOnlyList<CampaignDifficultyOption> options;
        private TMP_Text detail, continueLabel, error;
        private int latest;
        private Texture2D vignette;

        public void Show(Action<int> onStart, Action<CampaignProgressState, string> onLoad)
        {
            start = onStart;
            load = onLoad;
            gameObject.SetActive(true);
            if (main == null) Build();
            modal.Close();
            error.text = string.Empty;
            bool found = CampaignSaveStore.TryFindLatestSlot(out latest, out var save);
            menu[0].interactable = found;
            continueLabel.color = found ? TextPrimary : TextMuted;
            detail.text = found ? $"第{save.StageId}章  ·  {save.DifficultyName}  ·  {save.Gold} G" +
                (save.IsCampaignCleared ? "  ·  ★已通关" : "") : "暂无存档";
            detail.color = found ? GoldBright : TextMuted;
            MainMenu(found ? 0 : 1);
        }

        private void Build()
        {
            var wash = CreateRect("Ink", transform).gameObject.AddComponent<RawImage>();
            Stretch(wash.rectTransform);
            vignette = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float radius = new Vector2(x - 31.5f, y - 31.5f).magnitude / 39;
                    vignette.SetPixel(x, y, Color.Lerp(new Color(.04f,.17f,.20f,.49f),
                        new Color(.015f,.035f,.068f,.97f), Mathf.SmoothStep(0, 1, radius)));
                }
            vignette.Apply(false, true);
            wash.texture = vignette;
            var frame = CreateHairlinePanel("Frame", transform, Color.clear, GoldDim);
            Stretch(frame.rectTransform, 30, 26, 30, 26);
            main = CreateRect("Main", transform);
            Stretch(main);
            Caption(main, "烬火纹章 · 边境战役", 78, GoldBright, 0, 315, 1260, 120);
            foreach (int side in new[] { -1, 1 })
            {
                Place(CreateDivider("Rule", main, GoldBorder).rectTransform, .5f, .5f, side * 234, 246, 410, 2);
                var jewel = CreatePanel("Jewel", main, GoldBorder);
                jewel.sprite = GetDiamondSprite();
                Place(jewel.rectTransform, .5f, .5f, side * 442, 246, 13, 13);
            }
            Caption(main, "◆", 24, GoldBright, 0, 246, 48, 40);
            Caption(main, "FIRE EMBLEM · HD-2D TACTICAL RPG", 23, TextPrimary, 0, 207, 860, 48);
            menu = new Button[4];
            menu[0] = Choice(main, null, 0, 64, 530, 100, Continue);
            continueLabel = Caption(menu[0].transform, "继续游戏", 26, TextPrimary, 0, 16, 480, 42);
            detail = Caption(menu[0].transform, "", 17, GoldBright, 0, -22, 490, 32);
            menu[1] = Choice(main, "开始新战役", 0, -49, 530, 76, OpenDifficulty);
            menu[2] = Choice(main, "读取存档", 0, -149, 530, 76, OpenLoad);
            menu[3] = Choice(main, "退出游戏", 0, -249, 530, 76, Quit);
            var footer = CreatePanel("Footer", transform, InkBgDark);
            Place(footer.rectTransform, .5f, 0, 0, 66, 1250, 48);
            Caption(footer.transform, $"▲ ▼  选择        Enter / Space / A  确认        Esc / B  返回                  VER. {Application.version}",
                17, TextSecondary, 0, 0, 1200, 38);
            difficulty = CreateRect("Difficulty", transform);
            Stretch(difficulty);
            Caption(difficulty, "◆  选择战役难度  ◆", 44, GoldBright, 0, 314, 960, 78);
            options = CampaignEndingService.GetDifficultyOptions();
            cards = new Button[options.Count];
            for (int i = 0; i < cards.Length; i++)
            {
                int slot = i;
                var opt = options[i];
                var card = Choice(difficulty, null, (i - (cards.Length - 1) * .5f) * 450, 32, 416, 380,
                    () => Navigate(cards, slot));
                cards[i] = card;
                Caption(card.transform, opt.Name, 37, GoldBright, 0, 126, 360, 58);
                Place(CreateDivider("Rule", card.transform, GoldBorder).rectTransform,.5f,.5f,0,80,320,1);
                Caption(card.transform, $"每章回溯  {opt.RewindLimit} 次", 24, TextPrimary, 0, 39, 360, 48);
                Caption(card.transform, "敌军战术 · " + opt.AiSummary, 20, TextSecondary, 0, -34, 350, 90);
                Caption(card.transform, opt.TraumaWeaknessEnabled ? "带伤出战会加入创伤弱点牌" : "带伤出战不加入创伤弱点牌",
                    19, GoldBright, 0, -124, 374, 58);
            }
            error = Caption(transform, "", 19, ErrorRed, 0, -345, 1100, 42);
            Choice(difficulty, "← 取消", -164, -255, 286, 70, Cancel);
            Choice(difficulty, "确认出征", 164, -255, 286, 70, Confirm);
            BuildModal();
        }

        private void Continue()
        {
            if (CampaignSaveStore.TryLoadSlot(latest, out var state, out var summary)) Loaded(state, summary);
            else { Show(start, load); ShowError("读取失败，请选择其他存档。"); }
        }

        private void Loaded(CampaignProgressState state, SaveSlotSummary summary) =>
            load(state, $"已读取第{summary.StageId}章 · {summary.DifficultyName}");

        private void OpenLoad()
        {
            modal.OpenLoadOnly(Loaded, () => MainMenu(2));
            main.gameObject.SetActive(false);
        }

        private void MainMenu(int focus)
        {
            difficulty.gameObject.SetActive(false);
            main.gameObject.SetActive(true);
            Navigate(menu, focus);
        }

        private void OpenDifficulty()
        {
            error.text = string.Empty;
            main.gameObject.SetActive(false);
            difficulty.gameObject.SetActive(true);
            Navigate(cards, 0);
        }

        // The Button color transition handles hover without moving the committed selection.
        protected override bool HoverSelects => !difficulty.gameObject.activeSelf;

        internal void ShowError(string message)
        {
            if (modal.IsOpen) { modal.ShowError(message); return; }
            error.text = message;
        }

        private void Confirm() => start(options[Selected].DifficultyId);

        protected override void Submit()
        {
            if (difficulty.gameObject.activeSelf) Confirm();
            else base.Submit();
        }

        protected override void Cancel()
        {
            if (difficulty.gameObject.activeSelf) MainMenu(1);
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void OnDestroy()
        {
            if (vignette != null) Destroy(vignette);
        }
    }
}
