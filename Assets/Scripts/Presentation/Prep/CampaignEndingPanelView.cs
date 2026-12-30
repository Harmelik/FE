using System;
using FE.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static FE.Presentation.PrepUiTheme;
using static FE.Presentation.CampaignUi;

namespace FE.Presentation
{
    public sealed class CampaignEndingPanelView : CampaignOverlay
    {
        private CampaignProgressState campaign;
        private Action returnTitle;
        private TMP_Text status;
        private Button[] actions;
        private ScrollRect chapters, heroes;
        private bool scrollHeroes;

        public void Show(CampaignProgressState state, Action title, Action prep, string notice)
        {
            campaign = state;
            returnTitle = title;
            var summary = CampaignEndingService.BuildEndingSummary(campaign);
            Stretch(CreatePanel("Ink", transform, InkBgDark).rectTransform);
            var page = CreateRect("Chronicle", transform);
            Place(page, .5f, .5f, 0, 0, 1660, 1020);
            Caption(page, "★ 战 役 通 关  ·  第一部 边境战记 完结 ★", 39, GoldBright, 0, 466, 1600, 76);
            var banner = CreateHairlinePanel("Rank", page, InkBgRow, GoldBorder);
            Place(banner.rectTransform, .5f, .5f, 0, 357, 1660, 118);
            Caption(banner.transform, summary.Rank.ToString(), 78, GoldBright, -741, 0, 140, 112);
            Caption(banner.transform, summary.RankTitle, 30, GoldBright, -60, 25, 1190, 48, TextAlignmentOptions.Left);
            Caption(banner.transform, summary.RankSummary, 20, TextPrimary, -60, -24, 1190, 48, TextAlignmentOptions.Left);
            var badge = CreateHairlinePanel("Difficulty", banner.transform, InkBgDark, GoldBorder);
            Place(badge.rectTransform, .5f, .5f, 680, 0, 230, 62);
            Caption(badge.transform, "难度 · " + summary.DifficultyName, 23, GoldBright, 0, 0, 220, 58);

            string[] labels = { "通关章节", "总回合", "总回溯", "总击破", "最终 XP 上限", "剩余军费", "解锁卡牌" };
            string[] values = { $"{summary.ClearedChapterCount}/{summary.TotalChapterCount}",
                summary.TotalTurns.ToString(), summary.TotalRewinds.ToString(), summary.TotalDefeatedEnemies.ToString(),
                summary.FinalXpCap.ToString(), $"{summary.FinalGold} G", summary.UnlockedCardCount.ToString() };
            for (int i = 0; i < labels.Length; i++)
            {
                float x = (i - 3) * 237;
                Caption(page, labels[i], 18, TextSecondary, x, 265, 226, 33);
                Caption(page, values[i], 29, GoldBright, x, 225, 226, 42);
            }

            chapters = Column(page, "◆ 各章战绩简史（Turn Record）", -485, 690, summary.ChapterRecords.Count, 110);
            int row = 0;
            foreach (var c in summary.ChapterRecords)
            {
                var panel = Row(chapters, row++, 110, GoldDim);
                Caption(panel, c.StageName, 23, GoldBright, 0, 21, 604, 42, TextAlignmentOptions.Left);
                string mark = c.BonusObjectiveAchieved ? "✓" : "×";
                Caption(panel, $"回合 {c.Turns}     回溯 {c.Rewinds}     击破 {c.DefeatedEnemies}/{c.TotalEnemies}     次要目标 {mark}",
                    19, TextPrimary, 0, -21, 604, 38, TextAlignmentOptions.Left);
            }

            heroes = Column(page, "◆ 英雄列传与战绩榜（Character Epilogue）", 355, 950, summary.UnitEndings.Count, 180);
            row = 0;
            foreach (var u in summary.UnitEndings)
            {
                var panel = Row(heroes, row++, 180, u.IsMvp ? GoldBright : GoldDim);
                Caption(panel, $"{u.CharacterName}   ·   {u.FinalClassName}   Lv.{u.FinalLevel}", 24,
                    u.IsMvp ? GoldBright : TextPrimary, -90, 55, 680, 42, TextAlignmentOptions.Left);
                if (u.IsMvp)
                {
                    var mvp = CreateHairlinePanel("MVP", panel, GoldBright, GoldBright);
                    Place(mvp.rectTransform,.5f,.5f,362,54,128,36);
                    Caption(mvp.transform, "★ MVP", 21, InkBgDark, 0, 0, 122, 34);
                }
                Caption(panel, u.EpilogueTitle, 20, GoldBright, -240, 15, 380, 36, TextAlignmentOptions.Left);
                Caption(panel, $"出战 {u.BattlesDeployed}     击破 {u.TotalKills}     撤退 {u.TotalRetreats}",
                    18, TextSecondary, 200, 15, 460, 36, TextAlignmentOptions.Right);
                Caption(panel, u.EpilogueText, 19, TextPrimary, 0, -40, 860, 74, TextAlignmentOptions.Left);
            }

            actions = new[]
            {
                Choice(page, "保存通关档案", -470, -452, 402, 68, Save),
                Choice(page, "返回标题画面", 0, -452, 402, 68, title),
                Choice(page, "继续自由整备", 470, -452, 402, 68, prep)
            };
            status = Caption(page, notice, 17, GoldBright, 0, -386, 1550, 36);
            Caption(page, "Q / E 或 LB / RB 切换栏    ·    ▲ ▼ 或右摇杆滚动    ·    ◀ ▶ 选择操作    ·    Esc / B 返回标题",
                15, TextSecondary, 0, -500, 1580, 28);
            BuildModal();
            Navigate(actions, 0);
        }

        private static ScrollRect Column(Transform page, string heading, float x, float width, int count, float stride)
        {
            var frame = CreateHairlinePanel("Column", page, InkBgPanel, GoldBorder);
            Place(frame.rectTransform, .5f, .5f, x, -85, width, 556);
            Caption(frame.transform, heading, 22, GoldBright, 0, 247, width - 38, 52, TextAlignmentOptions.Left);
            var viewport = CreateRect("Viewport", frame.transform);
            Stretch(viewport, 14, 12, 14, 58);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = CreateRect("Rows", viewport);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(.5f, 1);
            content.sizeDelta = new Vector2(0, count * stride);
            var scroll = frame.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 58;
            return scroll;
        }

        private static Transform Row(ScrollRect scroll, int index, float stride, Color edge)
        {
            var row = CreateHairlinePanel("Record", scroll.content, InkBgRow, edge).rectTransform;
            row.anchorMin = new Vector2(0, 1);
            row.anchorMax = Vector2.one;
            row.pivot = new Vector2(.5f, 1);
            row.sizeDelta = new Vector2(-4, stride - 10);
            row.anchoredPosition = new Vector2(0, -index * stride);
            return row;
        }

        internal void ShowError(string message) => status.text = message;

        protected override Vector2 NavigationDirection(Vector2 direction)
        {
            if (Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.JoystickButton4)) scrollHeroes = false;
            if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.JoystickButton5)) scrollHeroes = true;
            chapters.GetComponent<Image>().color = scrollHeroes ? InkBgPanel : InkBgRowSelected;
            heroes.GetComponent<Image>().color = scrollHeroes ? InkBgRowSelected : InkBgPanel;
            var target = scrollHeroes ? heroes : chapters;
            float axis = Input.GetAxisRaw("CameraVertical");
            if (Mathf.Abs(axis) < .2f) axis = direction.y;
            float range = target.content.rect.height - target.viewport.rect.height;
            if (range > 0 && Mathf.Abs(axis) > .2f)
            {
                target.StopMovement();
                target.verticalNormalizedPosition = Mathf.Clamp01(target.verticalNormalizedPosition +
                    axis * 460f * Time.unscaledDeltaTime / range);
            }
            if (Input.GetKeyDown(KeyCode.PageUp)) heroes.verticalNormalizedPosition += .2f;
            if (Input.GetKeyDown(KeyCode.PageDown)) heroes.verticalNormalizedPosition -= .2f;
            return new Vector2(direction.x, 0);
        }

        private void Save()
        {
            modal.OpenSaveOnly(() => campaign, slot => status.text = $"通关档案已保存至手动槽位 {slot}",
                () =>
                {
                    foreach (var action in actions) action.interactable = true;
                    Navigate(actions, 0);
                });
            foreach (var action in actions) action.interactable = false;
        }

        protected override void Cancel() => returnTitle();
    }
}
