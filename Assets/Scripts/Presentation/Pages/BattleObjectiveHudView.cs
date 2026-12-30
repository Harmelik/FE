using System;
using FE.Core;
using FE.Core.Config;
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
            lastBonus = null;
            context = battleContext;
            commandProcessor = processor;
            commandProcessor.StateChanged += Refresh;
            Refresh(context);
        }

        public void Refresh(BattleContext battleContext) => Render(battleContext, snapshot: false);

        internal void RefreshSnapshot(BattleContext battleContext) => Render(battleContext, snapshot: true);

        private void Render(BattleContext battleContext, bool snapshot)
        {
            if (objectiveText == null ||
                battleContext == null)
            {
                return;
            }

            BattleObjectiveProgress progress =
                battleContext.Objective.GetProgress(
                    battleContext);

            bool complete = progress.IsSatisfied;
            string ratio = $"{progress.Completed} / {progress.Required}";
            string main;
            switch (battleContext.Objective)
            {
                case DefendBattleObjective defense:
                    bool breached = defense.IsBreached(battleContext);
                    main = $"坚守 {ratio} 回合" + (defense.DefendGrids.Count == 0 ? "" :
                        breached ? "  ·  <color=#FF7474>防线失守</color>" : "  ·  防线稳固");
                    complete &= !breached;
                    break;
                case EscapeBattleObjective escape:
                    int escaped = 0, living = 0;
                    foreach (var ally in battleContext.Units.AllUnits)
                    {
                        if (ally.Fac != Faction.Player || ally.IsDead) continue;
                        living++;
                        if (ally.IsEscaped) escaped++;
                    }
                    main = $"撤离 {escaped} / {living} 人\n" +
                        (escape.Mode == StageEscapeModeCfg.CommanderLastLeaveTrauma
                            ? "模式 B · 指挥官撤离即结束，留守者受创伤" : "模式 A · 全员撤离，顺序不限");
                    break;
                case SeizeBattleObjective _:
                    main = complete ? "压制 · 已占领据点" : "压制 · 指挥官占领据点  0 / 1";
                    break;
                case DefeatBossBattleObjective _:
                    main = $"斩首 · 击破敌军首领  {ratio}";
                    break;
                default:
                    bool waves = BattleReinforcementService.HasPendingWaves(battleContext);
                    complete &= !waves;
                    main = $"全灭敌军  {ratio}" + (waves ? "  ·  尚有援军" : "");
                    break;
            }

            string limit = battleContext.TurnLimit > 0
                ? $"    <color=#FF7575>限时 {battleContext.TurnCount} / {battleContext.TurnLimit} 回合</color>" : "";
            string content = $"<color=#F5D67A><b>◆ 战场目标</b></color>{limit}\n{main}";
            var stage = battleContext.Stage;
            if (stage != null)
            {
                var bonus = BonusObjectiveEvaluator.Evaluate(battleContext, stage, commandProcessor?.RewindCount ?? 0);
                if (!string.IsNullOrEmpty(bonus.Description))
                {
                    bool mapGoal = stage.BonusObjectiveType == StageBonusObjectiveTypeCfg.AllChestsOpened ||
                                   stage.BonusObjectiveType == StageBonusObjectiveTypeCfg.AllVillagesSaved;
                    string progressText = $"{bonus.Completed} / {bonus.Required}";
                    string count = mapGoal ? progressText + "  " : "";
                    string status = bonus.Status switch
                    {
                        BonusObjectiveStatus.Achieved => $"<color=#5CD68A>{count}✓ 达成</color>",
                        BonusObjectiveStatus.Failed => $"<color=#FF7575>{count}× 失败</color>",
                        _ => $"<color=#F5D67A>{progressText}</color>"
                    };
                    content += $"\n<color=#F5D67A>次要目标</color>  {bonus.Description}  {status}" +
                        $"\n<color=#9DD9D1>+{stage.BonusXpCapReward} 战役XP上限</color>";
                    if (!snapshot)
                    {
                        if (lastBonus.HasValue && lastBonus != bonus.Status && Events != null)
                            Events.Report($"次要目标 · {bonus.Description}  {status}");
                        lastBonus = bonus.Status;
                    }
                }
            }
            objectiveText.richText = true;
            objectiveText.enableAutoSizing = false;
            objectiveText.fontSize = 21;
            objectiveText.enableWordWrapping = true;
            objectiveText.alignment = TextAlignmentOptions.Left;
            objectiveText.text = content;
            objectiveText.color = complete ? completedColor : inProgressColor;
            RefreshRewindBadge();
            EnsureDangerZoneToggleButton();
            EnsurePresentationToggleButtons();
            RefreshPresentationToggles();
            LayoutStack();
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

        internal void Unbind()
        {
            Events = null;
            onDangerZoneToggle = null;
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

        internal BattleDialogueOverlayView Events { get; set; }
        private BonusObjectiveStatus? lastBonus;

        private void LayoutStack()
        {
            if (!(objectiveText.transform.parent is RectTransform panel) || panel == transform) return;
            float height = Mathf.Ceil(objectiveText.GetPreferredValues(objectiveText.text, 478, Mathf.Infinity).y) + 36;
            panel.sizeDelta = new Vector2(520, height);
            var bg = panel.GetComponent<Image>();
            if (bg != null) bg.color = PrepUiTheme.InkBgDark;
            float y = panel.anchoredPosition.y - height - 10;
            if (rewindBadgeBg != null && rewindBadgeBg.gameObject.activeSelf)
            {
                rewindBadgeBg.rectTransform.anchoredPosition = new Vector2(-32, y);
                y -= 42;
            }
            dangerZoneBg.rectTransform.anchoredPosition = new Vector2(-32, y);
            speedToggleBg.rectTransform.anchoredPosition = new Vector2(-140, y - 46);
            modeToggleBg.rectTransform.anchoredPosition = new Vector2(-32, y - 46);
        }
    }
}
