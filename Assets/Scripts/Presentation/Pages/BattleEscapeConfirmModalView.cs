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
    internal static class BattleEscapeConfirmModalView
    {
        internal static void Show(BattleDialogueOverlayView overlay, IReadOnlyList<BattleUnit> allies,
            Action confirm, Action back)
        {
            var panel = overlay.OpenModal("指挥官即将撤离 · 确认提前结束战斗？", 590, back, out var close);
            panel.GetComponent<Outline>().effectColor = ErrorRed;
            var frame = CreatePanel("Warning", panel, InkBgPanel, GoldDim);
            Stretch(frame.rectTransform, 32, 112, 32, 94);
            var content = PrepUnitPanelCommon.CreateScrollContent(frame.transform, "Allies", 12, 12, 12, 12, 6);
            foreach (var unit in allies)
            {
                var row = CreatePanel("Ally", content, InkBgRow);
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 54;
                var text = CreateText("Consequence", row.transform,
                    $"{unit.DisplayName}    Lv.{unit.Level}    <color=#FF8680>将留守并承受【创伤】</color>",
                    21, TextPrimary, TextAlignmentOptions.Center);
                Stretch(text.rectTransform);
            }
            var stay = CreateButton("Stay", panel, "返回战场继续掩护", 22, GoldBorder, InkBgDark, GoldBright);
            Place(stay.transform, -211, -237, 396, 60);
            stay.onClick.AddListener(overlay.CancelModal);
            var leave = CreateButton("Escape", panel, "确认指挥官撤离", 22, InkBgRowInvalid, TextPrimary, ErrorRed);
            Place(leave.transform, 211, -237, 396, 60);
            leave.onClick.AddListener(() => { close(); confirm(); });
            overlay.SetChoices(stay, leave);
        }
    }
}
