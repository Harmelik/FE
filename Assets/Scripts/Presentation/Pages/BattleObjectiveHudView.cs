using System;
using FE.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    public class BattleObjectiveHudView : MonoBehaviour
    {
        [SerializeField] private TMP_Text objectiveText;
        [SerializeField] private Color inProgressColor =
            new Color(0.9f, 0.9f, 0.82f, 1f);
        [SerializeField] private Color completedColor =
            new Color(1f, 0.82f, 0.3f, 1f);

        private BattleContext context;
        private BattleCommandProcessor commandProcessor;
        private Button dangerZoneButton;
        private Image dangerZoneBg;
        private TMP_Text dangerZoneLabel;
        private Image rewindBadgeBg;
        private TMP_Text rewindBadgeLabel;
        private Button speedToggleButton;
        private Image speedToggleBg;
        private TMP_Text speedToggleLabel;
        private Button modeToggleButton;
        private Image modeToggleBg;
        private TMP_Text modeToggleLabel;
        private Action onDangerZoneToggle;

        public Button DangerZoneToggleButton => dangerZoneButton;
        public TMP_Text DangerZoneToggleText => dangerZoneLabel;

        private void Awake()
        {
            objectiveText ??=
                FindText("ObjectiveText");
            EnsurePresentationToggleButtons();
            BattlePresentationSettings.SettingsChanged -= RefreshPresentationToggles;
            BattlePresentationSettings.SettingsChanged += RefreshPresentationToggles;
            RefreshPresentationToggles();
        }

        public void Bind(
            BattleContext battleContext,
            BattleCommandProcessor processor)
        {
            if (battleContext == null || processor == null)
            {
                return;
            }

            Unbind();
            context = battleContext;
            commandProcessor = processor;
            commandProcessor.StateChanged += Refresh;
            Refresh(context);
        }

        public void Refresh(BattleContext battleContext)
        {
            if (objectiveText == null ||
                battleContext == null)
            {
                return;
            }

            BattleObjectiveProgress progress =
                battleContext.Objective.GetProgress(
                    battleContext);

            string objective =
                GetObjectiveLabel(
                    battleContext.Objective.Kind);
            string status = progress.IsSatisfied
                ? "OBJECTIVE COMPLETE"
                : $"Defeated: {progress.Completed} / " +
                  $"{progress.Required}";

            objectiveText.text =
                $"MAIN OBJECTIVE\n{objective}\n{status}";
            objectiveText.color = progress.IsSatisfied
                ? completedColor
                : inProgressColor;

            RefreshRewindBadge();
            EnsurePresentationToggleButtons();
            RefreshPresentationToggles();
        }

        private void RefreshRewindBadge()
        {
            if (commandProcessor == null || commandProcessor.MaxRewinds < 0)
            {
                if (rewindBadgeBg != null) rewindBadgeBg.gameObject.SetActive(false);
                return;
            }

            EnsureRewindBadge();
            rewindBadgeBg.gameObject.SetActive(true);
            int left = commandProcessor.RemainingRewinds;
            int max = commandProcessor.MaxRewinds;
            rewindBadgeLabel.text = $"回溯 [R]：{left} / {max}";
            rewindBadgeBg.color = left > 0
                ? new Color(0.08f, 0.12f, 0.18f, 0.90f)
                : new Color(0.32f, 0.09f, 0.11f, 0.92f);
            rewindBadgeLabel.color = left > 0
                ? new Color(0.95f, 0.84f, 0.48f, 1f)
                : new Color(0.96f, 0.42f, 0.42f, 1f);
        }

        private void EnsureRewindBadge()
        {
            if (rewindBadgeBg != null)
            {
                return;
            }

            var go = new GameObject("RewindCounterBadge", typeof(RectTransform), typeof(Image));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(transform, false);
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-32f, -238f);
            rect.sizeDelta = new Vector2(210f, 34f);

            rewindBadgeBg = go.GetComponent<Image>();
            rewindBadgeBg.raycastTarget = false;

            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            var lRect = lblGo.GetComponent<RectTransform>();
            lRect.SetParent(rect, false);
            lRect.anchorMin = Vector2.zero;
            lRect.anchorMax = Vector2.one;
            lRect.offsetMin = new Vector2(8f, 2f);
            lRect.offsetMax = new Vector2(-8f, -2f);

            rewindBadgeLabel = lblGo.GetComponent<TextMeshProUGUI>();
            TMP_FontAsset sharedFont = objectiveText != null && objectiveText.font != null
                ? objectiveText.font
                : BattleHudIconCatalog.ResolveSafeFont();
            if (sharedFont != null)
            {
                rewindBadgeLabel.font = sharedFont;
            }

            rewindBadgeLabel.fontSize = 16f;
            rewindBadgeLabel.alignment = TextAlignmentOptions.Center;
            rewindBadgeLabel.enableWordWrapping = false;
            rewindBadgeLabel.raycastTarget = false;
        }

        public void BindDangerZoneToggle(
            Action onToggle,
            bool initialActive)
        {
            onDangerZoneToggle = onToggle;
            EnsureDangerZoneToggleButton();
            SetDangerZoneActive(initialActive);
        }

        public void SetDangerZoneActive(bool isActive)
        {
            EnsureDangerZoneToggleButton();
            if (dangerZoneBg != null)
            {
                dangerZoneBg.color = isActive
                    ? new Color(0.61f, 0.13f, 0.53f, 0.94f)
                    : new Color(0.11f, 0.13f, 0.18f, 0.88f);
            }

            if (dangerZoneLabel != null)
            {
                dangerZoneLabel.text = isActive
                    ? "危险范围 [X]：开"
                    : "危险范围 [X]：关";
                dangerZoneLabel.color = isActive
                    ? new Color(1f, 0.88f, 0.98f, 1f)
                    : new Color(0.84f, 0.86f, 0.90f, 1f);
            }
        }

        private void EnsureDangerZoneToggleButton()
        {
            if (dangerZoneButton != null)
            {
                return;
            }

            Transform existing = transform.Find("DangerZoneToggleButton");
            if (existing != null)
            {
                dangerZoneButton = existing.GetComponent<Button>();
                dangerZoneBg = existing.GetComponent<Image>();
                dangerZoneLabel = existing.GetComponentInChildren<TMP_Text>(true);
                if (dangerZoneButton != null)
                {
                    dangerZoneButton.onClick.RemoveListener(HandleDangerZoneToggleClicked);
                    dangerZoneButton.onClick.AddListener(HandleDangerZoneToggleClicked);
                    return;
                }
            }

            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas != null && canvas.GetComponent<GraphicRaycaster>() == null)
            {
                canvas.gameObject.AddComponent<GraphicRaycaster>();
            }

            var btnGo = new GameObject(
                "DangerZoneToggleButton",
                typeof(RectTransform),
                typeof(Image),
                typeof(Button));
            var rect = btnGo.GetComponent<RectTransform>();
            rect.SetParent(transform, false);
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-32f, -192f);
            rect.sizeDelta = new Vector2(210f, 38f);

            dangerZoneBg = btnGo.GetComponent<Image>();
            dangerZoneBg.color = new Color(0.11f, 0.13f, 0.18f, 0.88f);
            dangerZoneBg.raycastTarget = true;

            dangerZoneButton = btnGo.GetComponent<Button>();
            dangerZoneButton.targetGraphic = dangerZoneBg;
            dangerZoneButton.onClick.RemoveListener(HandleDangerZoneToggleClicked);
            dangerZoneButton.onClick.AddListener(HandleDangerZoneToggleClicked);

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            var labelRect = labelGo.GetComponent<RectTransform>();
            labelRect.SetParent(rect, false);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(10f, 2f);
            labelRect.offsetMax = new Vector2(-10f, -2f);

            dangerZoneLabel = labelGo.GetComponent<TextMeshProUGUI>();
            TMP_FontAsset sharedFont = objectiveText != null && objectiveText.font != null
                ? objectiveText.font
                : TMP_Settings.defaultFontAsset;
            if (sharedFont != null)
            {
                dangerZoneLabel.font = sharedFont;
            }

            dangerZoneLabel.fontSize = 18f;
            dangerZoneLabel.alignment = TextAlignmentOptions.Center;
            dangerZoneLabel.enableWordWrapping = false;
            dangerZoneLabel.raycastTarget = false;
        }

        private void HandleDangerZoneToggleClicked()
        {
            onDangerZoneToggle?.Invoke();
        }

        private void EnsurePresentationToggleButtons()
        {
            if (speedToggleButton != null && modeToggleButton != null)
            {
                return;
            }

            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas != null && canvas.GetComponent<GraphicRaycaster>() == null)
            {
                canvas.gameObject.AddComponent<GraphicRaycaster>();
            }

            TMP_FontAsset sharedFont = objectiveText != null && objectiveText.font != null
                ? objectiveText.font
                : BattleHudIconCatalog.ResolveSafeFont();

            if (speedToggleButton == null)
            {
                speedToggleButton = CreateMiniToggleButton(
                    "SpeedToggleButton",
                    new Vector2(-140f, -280f),
                    new Vector2(102f, 32f),
                    sharedFont,
                    out speedToggleBg,
                    out speedToggleLabel);
                speedToggleButton.onClick.AddListener(BattlePresentationSettings.ToggleSpeed);
            }

            if (modeToggleButton == null)
            {
                modeToggleButton = CreateMiniToggleButton(
                    "ModeToggleButton",
                    new Vector2(-32f, -280f),
                    new Vector2(102f, 32f),
                    sharedFont,
                    out modeToggleBg,
                    out modeToggleLabel);
                modeToggleButton.onClick.AddListener(BattlePresentationSettings.ToggleCinemaMode);
            }
        }

        private Button CreateMiniToggleButton(
            string goName,
            Vector2 anchoredPos,
            Vector2 size,
            TMP_FontAsset sharedFont,
            out Image bg,
            out TMP_Text label)
        {
            var go = new GameObject(goName, typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(transform, false);
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;

            bg = go.GetComponent<Image>();
            bg.raycastTarget = true;

            var outline = go.GetComponent<Outline>();
            outline.effectColor = new Color(0.90f, 0.74f, 0.38f, 0.58f);
            outline.effectDistance = new Vector2(1f, -1f);

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bg;

            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            var lRect = lblGo.GetComponent<RectTransform>();
            lRect.SetParent(rect, false);
            lRect.anchorMin = Vector2.zero;
            lRect.anchorMax = Vector2.one;
            lRect.offsetMin = new Vector2(4f, 1f);
            lRect.offsetMax = new Vector2(-4f, -1f);

            label = lblGo.GetComponent<TextMeshProUGUI>();
            if (sharedFont != null)
            {
                label.font = sharedFont;
            }

            label.fontSize = 14.5f;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            label.raycastTarget = false;
            return btn;
        }

        private void RefreshPresentationToggles()
        {
            bool fast = BattlePresentationSettings.IsDoubleSpeed;
            if (speedToggleLabel != null)
            {
                speedToggleLabel.text = fast ? "速度：2×" : "速度：1×";
                speedToggleLabel.color = fast
                    ? new Color(1f, 0.88f, 0.48f, 1f)
                    : new Color(0.92f, 0.94f, 0.97f, 1f);
            }
            if (speedToggleBg != null)
            {
                speedToggleBg.color = fast
                    ? new Color(0.32f, 0.23f, 0.06f, 0.94f)
                    : new Color(0.08f, 0.12f, 0.18f, 0.90f);
            }

            bool cinema = BattlePresentationSettings.IsCinemaMode;
            if (modeToggleLabel != null)
            {
                modeToggleLabel.text = cinema ? "标准推镜" : "极速地图";
                modeToggleLabel.color = cinema
                    ? new Color(1f, 0.88f, 0.48f, 1f)
                    : new Color(0.76f, 0.84f, 0.92f, 1f);
            }
            if (modeToggleBg != null)
            {
                modeToggleBg.color = cinema
                    ? new Color(0.11f, 0.20f, 0.29f, 0.92f)
                    : new Color(0.10f, 0.13f, 0.18f, 0.90f);
            }
        }

        private void OnDestroy()
        {
            BattlePresentationSettings.SettingsChanged -= RefreshPresentationToggles;
            Unbind();
        }

        private void Unbind()
        {
            if (commandProcessor != null)
            {
                commandProcessor.StateChanged -= Refresh;
            }

            commandProcessor = null;
            context = null;
        }

        private TMP_Text FindText(string objectName)
        {
            foreach (TMP_Text text in
                     GetComponentsInChildren<TMP_Text>(true))
            {
                if (text.gameObject.name == objectName)
                {
                    return text;
                }
            }

            return null;
        }

        private static string GetObjectiveLabel(
            BattleObjectiveKind kind)
        {
            return kind switch
            {
                BattleObjectiveKind.Rout =>
                    "Defeat all enemies",
                BattleObjectiveKind.DefeatBoss =>
                    "Defeat the enemy commander",
                _ => string.Empty
            };
        }
    }
}
