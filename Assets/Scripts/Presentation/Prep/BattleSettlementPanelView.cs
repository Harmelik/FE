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
    /// Ink-teal & antique-gold post-battle screen supporting:
    /// 1. Victory Settlement: turn/enemy stats, bonus objective, XP cap growth, unit EXP/level/mastery/trauma summary,
    ///    convoy rewards, bench recovery list, and [自动存档并进入下一章整备].
    /// 2. Defeat 3-Choice Recovery: [① 使用回溯（有剩余次数才显示）] / [② 返回战前整备（弃本场经验物品）] / [③ 直接重战].
    /// </summary>
    public sealed class BattleSettlementPanelView : MonoBehaviour
    {
        private Canvas panelCanvas;
        private GameObject backdropRoot;
        private GameObject victoryRoot;
        private GameObject defeatRoot;

        // Victory refs
        private TMP_Text victoryTitleText;
        private TMP_Text victoryMetaText;
        private Transform victoryUnitsContent;
        private readonly List<GameObject> spawnedUnitRows = new List<GameObject>();
        private TMP_Text victoryRewardsText;
        private ScrollRect rewardsScroll;
        private Button continueBtn;
        private Action onContinueCallback;

        // Defeat refs
        private TMP_Text defeatMetaText;
        private Button defeatRewindBtn;
        private Button defeatReturnPrepBtn;
        private Button defeatRetryBtn;
        private Action onDefeatRewindCb;
        private Action onDefeatReturnPrepCb;
        private Action onDefeatRetryCb;

        private bool isBuilt;
        private Button[] choices;

        public bool IsVisible => backdropRoot != null && backdropRoot.activeSelf;

        private void LateUpdate()
        {
            if (!IsVisible || choices == null) return;
            int index = PanelNavigation.RecoveryIndex(choices);
            if (index >= 0) choices[index].Select();
        }

        public void Hide()
        {
            onContinueCallback = null;
            onDefeatRewindCb = null;
            onDefeatRetryCb = null;
            onDefeatReturnPrepCb = null;
            if (backdropRoot != null)
            {
                backdropRoot.SetActive(false);
            }
        }

        public void ShowVictory(BattleSettlementReport report, Action onContinue)
        {
            if (report == null)
            {
                return;
            }

            EnsureBuilt();
            onContinueCallback = onContinue;

            victoryRoot.SetActive(true);
            defeatRoot.SetActive(false);
            backdropRoot.SetActive(true);

            victoryTitleText.text = $"★  战 斗 胜 利  ·  {report.ClearedStageName}";
            string bonusTag = report.BonusObjectiveAchieved
                ? $"<color=#5CD68A>✓ 已达成（{report.BonusObjectiveDesc}）</color>"
                : $"<color=#B8C4D4>未达成（{report.BonusObjectiveDesc}）</color>";
            string xpDelta = report.NewXpCap > report.OldXpCap
                ? $"<color=#F5D67A>{report.OldXpCap} → {report.NewXpCap} (+{report.NewXpCap - report.OldXpCap})</color>"
                : $"{report.NewXpCap}";

            victoryMetaText.color = PrepUiTheme.TextPrimary;
            victoryMetaText.text =
                $"回合数：{report.TurnCount}     击败敌军：{report.DefeatedEnemies}/{report.TotalEnemies}     使用回溯：{report.RewindCount}\n" +
                $"次要目标：{bonusTag}     战役 XP 上限：{xpDelta}";

            PrepUnitPanelCommon.ClearList(spawnedUnitRows);
            for (int i = 0; i < report.UnitReports.Count; i++)
            {
                BattleSettlementUnitReport u = report.UnitReports[i];
                Image row = PrepUiTheme.CreatePanel(
                    $"U_{u.CharacterId}",
                    victoryUnitsContent,
                    u.WasRetreated ? new Color(0.28f, 0.10f, 0.12f, 0.92f) : PrepUiTheme.InkBgRow,
                    u.WasRetreated ? PrepUiTheme.ErrorRed : (u.LevelsGained > 0 ? PrepUiTheme.GoldBright : PrepUiTheme.GoldDim));
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 46f;

                string lvTag = u.LevelsGained > 0
                    ? $"<color=#F5D67A>Lv.{u.NewLevel} (↑+{u.LevelsGained})</color>"
                    : $"Lv.{u.NewLevel}";
                string mstTag = u.UnlockedMasteryPassiveId > 0 && Config.IsLoaded && Config.Passive.TryGet(u.UnlockedMasteryPassiveId, out PassiveConfig mp)
                    ? $"   <color=#5CD68A>★精通《{mp.Name}》</color>"
                    : string.Empty;
                string trTag = u.WasRetreated
                    ? (u.NewlyTraumatized ? "   <color=#F25C5C>[撤退·新增创伤]</color>" : "   <color=#F25C5C>[撤退·创伤]</color>")
                    : string.Empty;

                TMP_Text t = PrepUiTheme.CreateText(
                    "RowText",
                    row.transform,
                    $"<b>{u.CharacterName}</b>   {lvTag}   EXP +{u.ExpEarned} ({u.NewExp}/100)   击破 {u.Kills}   精通 +{u.MasteryEarned}{mstTag}{trTag}",
                    14f,
                    PrepUiTheme.TextPrimary,
                    TextAlignmentOptions.Left);
                PrepUiTheme.Stretch(t.rectTransform, 14f, 2f, 14f, 2f);
                spawnedUnitRows.Add(row.gameObject);
            }

            var rewardParts = new List<string>();
            for (int i = 0; i < report.RewardWeaponIds.Count; i++)
            {
                if (Config.IsLoaded && Config.Weapon.TryGet(report.RewardWeaponIds[i], out WeaponConfig w))
                {
                    rewardParts.Add($"《{w.Name}》");
                }
            }
            for (int i = 0; i < report.RewardItemIds.Count; i++)
            {
                if (Config.IsLoaded && Config.Item.TryGet(report.RewardItemIds[i], out ItemConfig it))
                {
                    rewardParts.Add($"《{it.Name}》");
                }
            }

            string benchStr = string.Empty;
            if (report.BenchRecoveredCharacterIds.Count > 0)
            {
                var names = new List<string>();
                for (int i = 0; i < report.BenchRecoveredCharacterIds.Count; i++)
                {
                    if (Config.IsLoaded && Config.Character.TryGet(report.BenchRecoveredCharacterIds[i], out CharacterConfig ch))
                    {
                        names.Add(ch.Name);
                    }
                }
                if (names.Count > 0)
                {
                    benchStr = $"\n<color=#5CD68A>轮休痊愈：{string.Join("、", names)} 已解除创伤状态。</color>";
                }
            }

            var lines = new List<string>();
            lines.Add($"<color=#F5D67A>过关军费 +{report.ClearGoldReward} G    宝箱/战利品 +{report.EarnedGold} G    总计 {report.TotalGold} G</color>");
            var cards = new List<string>();
            foreach (int id in report.NewlyUnlockedCardIds)
                if (Config.Card.TryGet(id, out var card)) cards.Add(card.Name);
            if (cards.Count > 0) lines.Add("永久解锁构筑卡牌：" + string.Join("、", cards));
            var convoy = new List<string>();
            foreach (int id in report.ConvoyWeaponIds)
                if (Config.Weapon.TryGet(id, out var weapon)) convoy.Add(weapon.Name);
            foreach (int id in report.ConvoyItemIds)
                if (Config.Item.TryGet(id, out var item)) convoy.Add(item.Name);
            if (convoy.Count > 0) lines.Add("探索战利品 · 运输队：" + string.Join("、", convoy));
            if (rewardParts.Count > 0) lines.Add("通关固定奖励 · 运输队：" + string.Join("、", rewardParts));
            victoryRewardsText.text = string.Join("\n", lines) + benchStr;
            rewardsScroll.StopMovement();
            LayoutRebuilder.ForceRebuildLayoutImmediate(rewardsScroll.content);
            rewardsScroll.verticalNormalizedPosition = 1f;

            string btnLbl = report.IsCampaignCleared ? "查看战役终章战报与结局" : report.NextStageId > 0
                ? "自动存档并进入下一章整备 ▶"
                : "自动存档并返回整备（已完成当前样板章）";
            continueBtn.GetComponentInChildren<TMP_Text>().text = btnLbl;
            choices = new[] { continueBtn };
            continueBtn.Select();
        }

        internal void RequestDefeatRewind()
        {
            if (defeatRewindBtn == null || !defeatRewindBtn.isActiveAndEnabled ||
                !defeatRewindBtn.IsInteractable() || onDefeatRewindCb == null) return;
            Action callback = onDefeatRewindCb;
            onDefeatRewindCb = null;
            Hide();
            callback();
        }

        public void ShowDefeat(
            BattleResultSummary summary,
            bool canRewind,
            int remainingRewinds,
            int maxRewinds,
            Action onUseRewind,
            Action onReturnToPrep,
            Action onRetryBattle)
        {
            EnsureBuilt();
            onDefeatRewindCb = onUseRewind;
            onDefeatReturnPrepCb = onReturnToPrep;
            onDefeatRetryCb = onRetryBattle;

            victoryRoot.SetActive(false);
            defeatRoot.SetActive(true);
            backdropRoot.SetActive(true);

            string reason = BattleOutcomeView.GetReason(summary.Outcome.Reason);
            if (string.IsNullOrEmpty(reason)) reason = "战斗失败";
            string rwInfo = maxRewinds >= 0 ? $"{remainingRewinds} / {maxRewinds}" : "不限";
            defeatMetaText.color = PrepUiTheme.TextPrimary;
            defeatMetaText.text =
                $"败因：{reason}   ·   当前回合：{summary.TurnNumber}\n" +
                $"已击败敌军：{summary.DefeatedEnemies}/{summary.TotalEnemies}   ·   剩余回溯次数：{rwInfo}";

            if (canRewind)
            {
                defeatRewindBtn.gameObject.SetActive(true);
                defeatRewindBtn.GetComponentInChildren<TMP_Text>().text =
                    maxRewinds >= 0 ? $"[R] 使用回溯（剩余 {remainingRewinds} 次）" : "[R] 使用回溯（选择回溯节点）";
            }
            else
            {
                defeatRewindBtn.gameObject.SetActive(false);
            }
            choices = canRewind
                ? new[] { defeatRewindBtn, defeatReturnPrepBtn, defeatRetryBtn }
                : new[] { defeatReturnPrepBtn, defeatRetryBtn };
            CampaignUi.LinkButtons(choices);
            choices[0].Select();
        }

        internal void ShowError(string message)
        {
            var label = victoryRoot.activeSelf ? victoryMetaText : defeatMetaText;
            label.text = message;
            label.color = PrepUiTheme.ErrorRed;
        }

        private void EnsureBuilt()
        {
            if (isBuilt)
            {
                return;
            }

            isBuilt = true;
            panelCanvas = PrepUiTheme.CreateOverlayCanvas("BattleSettlementCanvas", sortingOrder: 60);
            panelCanvas.transform.SetParent(transform, false);
            RectTransform root = panelCanvas.transform as RectTransform;

            Image bg = PrepUiTheme.CreatePanel("Backdrop", root, new Color(0.02f, 0.04f, 0.08f, 0.80f));
            PrepUiTheme.Stretch(bg.rectTransform);
            backdropRoot = bg.gameObject;

            // Victory Card
            Image vCard = PrepUiTheme.CreatePanel("VictoryCard", bg.transform, PrepUiTheme.InkBgPanel, PrepUiTheme.GoldBright);
            victoryRoot = vCard.gameObject;
            vCard.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            vCard.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            vCard.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            vCard.rectTransform.sizeDelta = new Vector2(980f, 680f);

            victoryTitleText = PrepUiTheme.CreateText("VTitle", vCard.transform, string.Empty, 28f, PrepUiTheme.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold);
            victoryTitleText.rectTransform.anchorMin = new Vector2(0f, 1f);
            victoryTitleText.rectTransform.anchorMax = new Vector2(1f, 1f);
            victoryTitleText.rectTransform.pivot = new Vector2(0.5f, 1f);
            victoryTitleText.rectTransform.anchoredPosition = new Vector2(0f, -20f);
            victoryTitleText.rectTransform.sizeDelta = new Vector2(-48f, 40f);

            victoryMetaText = PrepUiTheme.CreateText("VMeta", vCard.transform, string.Empty, 16f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Normal, enableWordWrap: true);
            victoryMetaText.rectTransform.anchorMin = new Vector2(0f, 1f);
            victoryMetaText.rectTransform.anchorMax = new Vector2(1f, 1f);
            victoryMetaText.rectTransform.pivot = new Vector2(0.5f, 1f);
            victoryMetaText.rectTransform.anchoredPosition = new Vector2(0f, -68f);
            victoryMetaText.rectTransform.sizeDelta = new Vector2(-60f, 56f);

            TMP_Text listHdr = PrepUiTheme.CreateText("ListHdr", vCard.transform, "参战队员成长结算", 16f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            listHdr.rectTransform.anchorMin = new Vector2(0f, 1f);
            listHdr.rectTransform.anchorMax = new Vector2(1f, 1f);
            listHdr.rectTransform.pivot = new Vector2(0.5f, 1f);
            listHdr.rectTransform.anchoredPosition = new Vector2(0f, -134f);
            listHdr.rectTransform.sizeDelta = new Vector2(-60f, 24f);

            victoryUnitsContent = PrepUnitPanelCommon.CreateScrollContent(vCard.transform, "UnitScroll", 30f, 30f, 238f, 166f, 8f);

            Image rewBox = PrepUiTheme.CreatePanel("RewardsBox", vCard.transform, PrepUiTheme.InkBgDark, PrepUiTheme.GoldDim);
            rewBox.rectTransform.anchorMin = new Vector2(0f, 0f);
            rewBox.rectTransform.anchorMax = new Vector2(1f, 0f);
            rewBox.rectTransform.pivot = new Vector2(0.5f, 0f);
            rewBox.rectTransform.anchoredPosition = new Vector2(0f, 92f);
            rewBox.rectTransform.sizeDelta = new Vector2(-60f, 132f);

            var rewards = PrepUnitPanelCommon.CreateScrollContent(rewBox.transform, "RewardsScroll", 14f, 14f, 4f, 6f, 0f);
            rewardsScroll = rewards.GetComponentInParent<ScrollRect>(true);
            victoryRewardsText = PrepUiTheme.CreateText("VRewards", rewards, string.Empty, 15f,
                PrepUiTheme.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Normal, enableWordWrap: true);
            victoryRewardsText.overflowMode = TextOverflowModes.Overflow;

            continueBtn = PrepUiTheme.CreateButton("ContinueBtn", vCard.transform, "自动存档并进入下一章整备 ▶", 20f, new Color(0.46f, 0.34f, 0.10f, 0.98f), PrepUiTheme.GoldBright, PrepUiTheme.GoldBright);
            var cbRect = (RectTransform)continueBtn.transform;
            cbRect.anchorMin = new Vector2(0.5f, 0f);
            cbRect.anchorMax = new Vector2(0.5f, 0f);
            cbRect.pivot = new Vector2(0.5f, 0f);
            cbRect.anchoredPosition = new Vector2(0f, 22f);
            cbRect.sizeDelta = new Vector2(460f, 52f);
            continueBtn.onClick.AddListener(() =>
            {
                onContinueCallback?.Invoke();
            });

            // Defeat 3-Choice Card
            Image dCard = PrepUiTheme.CreatePanel("DefeatCard", bg.transform, PrepUiTheme.InkBgPanel, PrepUiTheme.ErrorRed);
            defeatRoot = dCard.gameObject;
            dCard.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            dCard.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            dCard.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            dCard.rectTransform.sizeDelta = new Vector2(640f, 430f);

            TMP_Text dTitle = PrepUiTheme.CreateText("DTitle", dCard.transform, "战 斗 失 败", 32f, PrepUiTheme.ErrorRed, TextAlignmentOptions.Center, FontStyles.Bold);
            dTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            dTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            dTitle.rectTransform.pivot = new Vector2(0.5f, 1f);
            dTitle.rectTransform.anchoredPosition = new Vector2(0f, -26f);
            dTitle.rectTransform.sizeDelta = new Vector2(-40f, 44f);

            defeatMetaText = PrepUiTheme.CreateText("DMeta", dCard.transform, string.Empty, 16f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Normal, enableWordWrap: true);
            defeatMetaText.rectTransform.anchorMin = new Vector2(0f, 1f);
            defeatMetaText.rectTransform.anchorMax = new Vector2(1f, 1f);
            defeatMetaText.rectTransform.pivot = new Vector2(0.5f, 1f);
            defeatMetaText.rectTransform.anchoredPosition = new Vector2(0f, -80f);
            defeatMetaText.rectTransform.sizeDelta = new Vector2(-60f, 60f);

            RectTransform btnStack = PrepUiTheme.CreateRect("DefeatBtns", dCard.transform);
            btnStack.anchorMin = new Vector2(0f, 0f);
            btnStack.anchorMax = new Vector2(1f, 1f);
            btnStack.offsetMin = new Vector2(56f, 34f);
            btnStack.offsetMax = new Vector2(-56f, -160f);

            VerticalLayoutGroup dvlg = btnStack.gameObject.AddComponent<VerticalLayoutGroup>();
            dvlg.spacing = 14f;
            dvlg.childControlWidth = true;
            dvlg.childControlHeight = true;
            dvlg.childForceExpandWidth = true;
            dvlg.childForceExpandHeight = false;

            defeatRewindBtn = PrepUiTheme.CreateButton("DefeatRewind", btnStack, "[R] 使用回溯", 18f, new Color(0.46f, 0.34f, 0.10f, 0.98f), PrepUiTheme.GoldBright, PrepUiTheme.GoldBright);
            defeatRewindBtn.gameObject.AddComponent<LayoutElement>().preferredHeight = 56f;
            defeatRewindBtn.onClick.AddListener(RequestDefeatRewind);

            defeatReturnPrepBtn = PrepUiTheme.CreateButton("DefeatPrep", btnStack, "返回战前整备（放弃本场经验与物品）", 16f, PrepUiTheme.InkBgRow, PrepUiTheme.TextPrimary, PrepUiTheme.GoldDim);
            defeatReturnPrepBtn.gameObject.AddComponent<LayoutElement>().preferredHeight = 56f;
            defeatReturnPrepBtn.onClick.AddListener(() =>
            {
                onDefeatReturnPrepCb?.Invoke();
            });

            defeatRetryBtn = PrepUiTheme.CreateButton("DefeatRetry", btnStack, "直接重战", 18f, PrepUiTheme.InkBgRow, PrepUiTheme.GoldBright, PrepUiTheme.GoldDim);
            defeatRetryBtn.gameObject.AddComponent<LayoutElement>().preferredHeight = 56f;
            defeatRetryBtn.onClick.AddListener(() =>
            {
                Action cb = onDefeatRetryCb;
                Hide();
                cb?.Invoke();
            });

            backdropRoot.SetActive(false);
        }
    }
}
