using System;
using System.Collections.Generic;
using FE.Core;
using FE.Core.Config;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static FE.Presentation.PrepUiTheme;
using static FE.Presentation.BattleDialogueOverlayView;

namespace FE.Presentation
{
    internal static class BattleInventoryOverflowModalView
    {
        internal static string RewardText(StageInteractableConfig point) => "获得  " + RewardSummary(point) + UnlockNotice(point);

        internal static string UnlockNotice(StageInteractableConfig point)
        {
            bool Unlocks(StageRewardKindCfg kind) => kind == StageRewardKindCfg.CardUnlockPool ||
                (kind == StageRewardKindCfg.CardToHand && point.AlsoUnlockCardInCampaign);
            return point != null && (Unlocks(point.RewardKind) || Unlocks(point.SecondaryRewardKind))
                ? "  胜利后永久解锁构筑卡" : string.Empty;
        }

        internal static string RewardSummary(StageInteractableConfig point, bool compact = false)
        {
            var parts = new List<string>();
            Add(point.RewardKind, point.RewardId, point.RewardAmount);
            Add(point.SecondaryRewardKind, point.SecondaryRewardId, point.SecondaryRewardAmount);
            return string.Join(compact ? "、" : "  ·  ", parts);

            void Add(StageRewardKindCfg kind, int id, int count)
            {
                if (kind == StageRewardKindCfg.None) return;
                parts.Add(kind switch
                {
                    StageRewardKindCfg.Gold => $"金币 +{count} G",
                    StageRewardKindCfg.Weapon => $"{Config.Weapon.Get(id).Name} ×{count}",
                    StageRewardKindCfg.Item => $"{Config.Item.Get(id).Name} ×{count}",
                    StageRewardKindCfg.CardToHand when compact => $"{Config.Card.Get(id).Name} ×{count}",
                    StageRewardKindCfg.CardUnlockPool when compact => $"解锁{Config.Card.Get(id).Name}",
                    StageRewardKindCfg.CardToHand => $"救场卡《{Config.Card.Get(id).Name}》×{count}",
                    StageRewardKindCfg.CardUnlockPool => $"构筑卡《{Config.Card.Get(id).Name}》",
                    StageRewardKindCfg.CampaignXpCap => $"战役XP上限 +{count}",
                    _ => $"经验 +{count}"
                });
            }
        }

        internal static void Show(BattleDialogueOverlayView overlay, BattleUnit unit, StageInteractableConfig point,
            IReadOnlyList<bool> sendable, Action<int> confirm, Action back)
        {
            var panel = overlay.OpenModal("★ 随身背包已满 · 选择 1 件送回运输队", 742, back, out var close);
            Label(panel, $"{unit.DisplayName}    随身容量  {unit.Inventory.Count} / {BattleUnit.MaxInventoryCapacity}",
                20, TextSecondary, 0, 266, 800, 38);
            var summary = Label(panel, "请选择要送出的物品", 21, GoldBright, 0, -230, 820, 52);
            var ok = CreateButton("Confirm", panel, "确认送回运输队", 22, GoldBorder, InkBgDark, GoldBright);
            Place(ok.transform, 198, -308, 406, 58);
            ok.interactable = false;
            int chosen = -2;
            ok.onClick.AddListener(() => { close(); confirm(chosen); });
            var cancel = CreateButton("Cancel", panel, "取消", 21, InkBgRow, TextPrimary, GoldDim);
            Place(cancel.transform, -222, -308, 358, 58);
            cancel.onClick.AddListener(overlay.CancelModal);

            var choices = new List<Button>();
            Image selected = null;
            Color previous = default;
            // Core fills free slots in reward order, then sends the remaining copies.
            int free = BattleUnit.MaxInventoryCapacity - unit.Inventory.Count;
            bool primary = (point.RewardKind == StageRewardKindCfg.Weapon || point.RewardKind == StageRewardKindCfg.Item)
                && point.RewardAmount > free;
            int id = primary ? point.RewardId : point.SecondaryRewardId;
            var kind = primary ? point.RewardKind : point.SecondaryRewardKind;
            if (kind == StageRewardKindCfg.Weapon)
            {
                var w = Config.Weapon.Get(id);
                Row(-1, w.Name, $"威力 {w.Might}   命中 {w.Hit}   射程 {w.MinRange}-{w.MaxRange}", true);
            }
            else
            {
                var item = Config.Item.Get(id);
                Row(-1, item.Name, item.Desc, true);
            }
            for (int i = 0; i < unit.Inventory.Count; i++)
            {
                var entry = unit.Inventory[i];
                var w = entry.Weapon;
                if (w != null) Row(i, w.DisplayName, $"威力 {w.Might}   命中 {w.Hit}   射程 {w.MinRange}-{w.MaxRange}", sendable[i]);
                else Row(i, entry.Consumable.DisplayName, $"回复 {entry.Consumable.Power} HP   剩余 {entry.RemainingUses} 次", sendable[i]);
            }

            choices.Add(ok);
            choices.Add(cancel);
            overlay.SetChoices(choices.ToArray());

            void Row(int slot, string name, string detail, bool allowed)
            {
                bool fresh = slot < 0;
                string tag = fresh ? "<color=#F5D67A>NEW</color>   " :
                    unit.EquippedWeaponIndex == slot ? "<color=#64D8EF>[装备中]</color>   " : "";
                string suffix = allowed ? "" : "   [唯一武器·不可送出]";
                var row = CreateButton("Choice", panel, null, 20, fresh ? InkBgRowSelected : InkBgRow,
                    TextPrimary, fresh ? GoldBright : GoldDim);
                Place(row.transform, 0, fresh ? 196 : 100 - slot * 65, 812, fresh ? 76 : 54);
                Label(row.transform, $"{tag}{name}     {detail}{suffix}", 20,
                    allowed ? TextPrimary : TextMuted, 0, 0, 774, fresh ? 68 : 50, TextAlignmentOptions.Left);
                row.interactable = allowed;
                if (allowed) choices.Add(row);
                row.onClick.AddListener(() =>
                {
                    if (selected != null) selected.color = previous;
                    selected = row.image;
                    previous = selected.color;
                    selected.color = new Color(.36f, .29f, .14f);
                    chosen = slot;
                    summary.text = $"送回运输队  ◆  {name}";
                    ok.interactable = true;
                });
            }
        }
    }
}
