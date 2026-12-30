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
    /// Left-docked Fortune's Weave-style roster drawer for toggling deployed units,
    /// switching the active Commander, and reviewing color allowances while the right
    /// side keeps the live HD-2D map open for click-to-swap spawn positioning.
    /// </summary>
    public sealed class PrepRosterPanelView : MonoBehaviour
    {
        private bool isBuilt;
        private PrepSessionState session;
        private Action onRosterChanged;
        private Action onCloseRequested;

        private TMP_Text countHeaderText;
        private Transform listContent;
        private TMP_Text commanderInfoText;
        private TMP_Text feedbackText;
        private readonly List<GameObject> spawnedRows = new List<GameObject>();

        public int RosterRowCount => spawnedRows.Count;
        public string HeaderCountText => countHeaderText != null ? countHeaderText.text : string.Empty;

        public void EnsureBuilt()
        {
            if (isBuilt)
            {
                return;
            }

            isBuilt = true;
            RectTransform root = transform as RectTransform;
            if (root == null)
            {
                return;
            }

            root.anchorMin = new Vector2(0f, 0f);
            root.anchorMax = new Vector2(0f, 1f);
            root.pivot = new Vector2(0f, 0.5f);
            root.offsetMin = new Vector2(18f, 22f);
            root.offsetMax = new Vector2(458f, -82f);

            Image panelBg = gameObject.AddComponent<Image>();
            panelBg.color = PrepUiTheme.InkBgPanel;
            Outline outline = gameObject.AddComponent<Outline>();
            outline.effectColor = PrepUiTheme.GoldBorder;
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            TMP_Text title = PrepUiTheme.CreateText("Title", root, "出战编队 & 换位", 22f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.pivot = new Vector2(0f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(18f, -14f);
            title.rectTransform.sizeDelta = new Vector2(-140f, 30f);

            countHeaderText = PrepUiTheme.CreateText("CountText", root, "已出战 0/4", 15f, PrepUiTheme.TextSecondary, TextAlignmentOptions.Left);
            countHeaderText.rectTransform.anchorMin = new Vector2(0f, 1f);
            countHeaderText.rectTransform.anchorMax = new Vector2(1f, 1f);
            countHeaderText.rectTransform.pivot = new Vector2(0f, 1f);
            countHeaderText.rectTransform.anchoredPosition = new Vector2(18f, -46f);
            countHeaderText.rectTransform.sizeDelta = new Vector2(-140f, 22f);

            Button backBtn = PrepUiTheme.CreateButton("BackBtn", root, "返回", 15f, PrepUiTheme.InkBgRow, PrepUiTheme.GoldBright, PrepUiTheme.GoldBorder);
            var backRect = (RectTransform)backBtn.transform;
            backRect.anchorMin = new Vector2(1f, 1f);
            backRect.anchorMax = new Vector2(1f, 1f);
            backRect.pivot = new Vector2(1f, 1f);
            backRect.anchoredPosition = new Vector2(-16f, -18f);
            backRect.sizeDelta = new Vector2(88f, 38f);
            backBtn.onClick.AddListener(() => onCloseRequested?.Invoke());

            Image divTop = PrepUiTheme.CreateDivider("TopDiv", root, PrepUiTheme.GoldDim, 1.5f);
            divTop.rectTransform.anchorMin = new Vector2(0f, 1f);
            divTop.rectTransform.anchorMax = new Vector2(1f, 1f);
            divTop.rectTransform.pivot = new Vector2(0.5f, 1f);
            divTop.rectTransform.anchoredPosition = new Vector2(0f, -76f);
            divTop.rectTransform.sizeDelta = new Vector2(-28f, 1.5f);

            // Scroll list of roster units
            RectTransform scrollGo = PrepUiTheme.CreateRect("RosterScroll", root);
            scrollGo.anchorMin = new Vector2(0f, 0f);
            scrollGo.anchorMax = new Vector2(1f, 1f);
            scrollGo.offsetMin = new Vector2(12f, 168f);
            scrollGo.offsetMax = new Vector2(-12f, -86f);
            ScrollRect scroll = scrollGo.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.scrollSensitivity = 32f;

            RectTransform vp = PrepUiTheme.CreateRect("Viewport", scrollGo);
            PrepUiTheme.Stretch(vp);
            Image vpImg = vp.gameObject.AddComponent<Image>();
            vpImg.color = new Color(1f, 1f, 1f, 0.01f);
            Mask mask = vp.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;

            RectTransform content = PrepUiTheme.CreateRect("Content", vp);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            VerticalLayoutGroup vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 8f;
            vlg.padding = new RectOffset(2, 2, 4, 6);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter csf = content.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = vp;
            scroll.content = content;
            listContent = content;

            // Bottom commander & tips box
            Image bottomBox = PrepUiTheme.CreatePanel("CommanderInfoBox", root, PrepUiTheme.InkBgDark, PrepUiTheme.GoldDim);
            bottomBox.rectTransform.anchorMin = new Vector2(0f, 0f);
            bottomBox.rectTransform.anchorMax = new Vector2(1f, 0f);
            bottomBox.rectTransform.pivot = new Vector2(0.5f, 0f);
            bottomBox.rectTransform.anchoredPosition = new Vector2(0f, 12f);
            bottomBox.rectTransform.sizeDelta = new Vector2(-24f, 146f);

            commanderInfoText = PrepUiTheme.CreateText("CmdInfo", bottomBox.transform, "", 14f, PrepUiTheme.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Normal, enableWordWrap: true);
            commanderInfoText.rectTransform.anchorMin = new Vector2(0f, 0f);
            commanderInfoText.rectTransform.anchorMax = new Vector2(1f, 1f);
            commanderInfoText.rectTransform.offsetMin = new Vector2(12f, 52f);
            commanderInfoText.rectTransform.offsetMax = new Vector2(-12f, -10f);

            feedbackText = PrepUiTheme.CreateText("Feedback", bottomBox.transform, "", 13f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold, enableWordWrap: true);
            feedbackText.rectTransform.anchorMin = new Vector2(0f, 0f);
            feedbackText.rectTransform.anchorMax = new Vector2(1f, 0f);
            feedbackText.rectTransform.pivot = new Vector2(0.5f, 0f);
            feedbackText.rectTransform.anchoredPosition = new Vector2(0f, 28f);
            feedbackText.rectTransform.sizeDelta = new Vector2(-24f, 24f);

            TMP_Text tips = PrepUiTheme.CreateText("Tips", bottomBox.transform, "点右侧蓝格互换站位 · [X]危险范围 · [I]详情 · [Esc]返回", 12f, PrepUiTheme.TextSecondary, TextAlignmentOptions.Left);
            tips.rectTransform.anchorMin = new Vector2(0f, 0f);
            tips.rectTransform.anchorMax = new Vector2(1f, 0f);
            tips.rectTransform.pivot = new Vector2(0.5f, 0f);
            tips.rectTransform.anchoredPosition = new Vector2(0f, 6f);
            tips.rectTransform.sizeDelta = new Vector2(-24f, 20f);
        }

        public void Open(PrepSessionState prepSession, Action rosterChangedCallback, Action closeCallback)
        {
            EnsureBuilt();
            session = prepSession;
            onRosterChanged = rosterChangedCallback;
            onCloseRequested = closeCallback;
            if (feedbackText != null)
            {
                feedbackText.text = string.Empty;
            }

            gameObject.SetActive(true);
            Refresh();
        }

        public void Close()
        {
            gameObject.SetActive(false);
        }

        public void SetFeedback(string message, bool isError = false)
        {
            if (feedbackText == null)
            {
                return;
            }

            feedbackText.text = message ?? string.Empty;
            feedbackText.color = isError ? PrepUiTheme.ErrorRed : PrepUiTheme.GoldBright;
        }

        public void Refresh()
        {
            if (session == null || !isBuilt)
            {
                return;
            }

            countHeaderText.text = $"已出战 {session.DeployedCount} / {session.MaxDeployLimit}";

            for (int i = 0; i < spawnedRows.Count; i++)
            {
                if (spawnedRows[i] != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(spawnedRows[i]);
                    }
                    else
                    {
                        DestroyImmediate(spawnedRows[i]);
                    }
                }
            }

            spawnedRows.Clear();

            for (int i = 0; i < session.RosterCharacterIds.Count; i++)
            {
                int charId = session.RosterCharacterIds[i];
                AddRosterRow(charId);
            }

            Config.Commander.TryGet(session.CommanderId, out CommanderConfig cmd);
            Config.Character.TryGet(session.CommanderId, out CharacterConfig ch);
            if (cmd != null)
            {
                var allowParts = new List<string>();
                for (int i = 0; i < cmd.Allowances.Count; i++)
                {
                    allowParts.Add($"{PrepUiTheme.GetCardColorShortName(cmd.Allowances[i].Color)}≤{cmd.Allowances[i].MaxXpLevel}");
                }

                commanderInfoText.text =
                    $"<color=#F5D67A>当前主帅：{(ch != null ? ch.Name : cmd.Id.ToString())}</color>\n" +
                    $"构筑权限：{string.Join(" · ", allowParts)}\n" +
                    $"{cmd.TacticStyleDesc}";
            }
            else
            {
                commanderInfoText.text = string.Empty;
            }
        }

        private void AddRosterRow(int charId)
        {
            if (!Config.Character.TryGet(charId, out CharacterConfig ch))
            {
                return;
            }

            CharacterProgressionState st = session.RosterState.GetOrCreateCharacter(charId);
            Config.Class.TryGet(st != null ? st.CurrentClassId : ch.InitClassId, out ClassConfig cls);
            bool isDeployed = session.IsDeployed(charId);
            bool isCommander = session.CommanderId == charId;
            bool isCmdCandidate = session.IsCommanderCandidate(charId);

            Image row = PrepUiTheme.CreatePanel(
                $"Roster_{charId}",
                listContent,
                isCommander ? PrepUiTheme.InkBgRowSelected : (isDeployed ? PrepUiTheme.InkBgRow : new Color(0.07f, 0.10f, 0.14f, 0.78f)),
                isCommander ? PrepUiTheme.GoldBright : (isDeployed ? PrepUiTheme.GoldBorder : PrepUiTheme.GoldDim));
            LayoutElement le = row.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 70f;

            // Deploy toggle button
            Button toggleBtn = PrepUiTheme.CreateButton(
                "ToggleDeploy",
                row.transform,
                isDeployed ? "✓" : "",
                18f,
                isDeployed ? new Color(0.18f, 0.34f, 0.24f, 0.96f) : new Color(0.12f, 0.15f, 0.20f, 0.90f),
                PrepUiTheme.GoldBright,
                isDeployed ? PrepUiTheme.SuccessGreen : PrepUiTheme.GoldDim);
            var tRect = (RectTransform)toggleBtn.transform;
            tRect.anchorMin = new Vector2(0f, 0.5f);
            tRect.anchorMax = new Vector2(0f, 0.5f);
            tRect.pivot = new Vector2(0f, 0.5f);
            tRect.anchoredPosition = new Vector2(10f, 0f);
            tRect.sizeDelta = new Vector2(34f, 34f);
            toggleBtn.onClick.AddListener(() =>
            {
                bool ok = session.TryToggleDeploy(charId, out string msg);
                SetFeedback(msg, !ok);
                Refresh();
                if (ok)
                {
                    onRosterChanged?.Invoke();
                }
            });

            // Weapon triangle diamond icon
            int primary = st?.EquippedWeaponIndex ?? -1;
            string weaponSummary = "<color=#FF6969>无可用主手</color>";
            if (primary >= 0 && Config.Weapon.TryGet(st.WeaponIds[primary], out var wCfg))
            {
                var panel = PrepShopService.ComputeWeaponEquipPreview(st, wCfg);
                weaponSummary = $"{wCfg.Name} · 攻 {panel.Atk.Current} 命 {panel.Hit.Current} 速 {panel.AttackSpeed.Current} 避 {panel.Avoid.Current}";
                WeaponProfile wp = LubanBattleFactory.CreateWeaponProfile(wCfg);
                BattleHudIconCatalog.ResolveWeaponDisplayInfo(wp, out WeaponTriangleColor triColor, out bool isReaver);
                Sprite wIcon = BattleHudIconCatalog.GetWeaponDiamondSprite(wp.Category, triColor, isReaver);
                if (wIcon != null)
                {
                    RectTransform iconRect = PrepUiTheme.CreateRect("WpnIcon", row.transform);
                    iconRect.anchorMin = new Vector2(0f, 0.5f);
                    iconRect.anchorMax = new Vector2(0f, 0.5f);
                    iconRect.pivot = new Vector2(0f, 0.5f);
                    iconRect.anchoredPosition = new Vector2(52f, 0f);
                    iconRect.sizeDelta = new Vector2(34f, 34f);
                    Image img = iconRect.gameObject.AddComponent<Image>();
                    img.sprite = wIcon;
                    img.preserveAspect = true;
                    img.raycastTarget = false;
                }
            }

            string sigText = string.Empty;
            if (ch.SignatureCardIds != null && ch.SignatureCardIds.Count > 0)
            {
                if (Config.Card.TryGet(ch.SignatureCardIds[0], out CardConfig sc))
                {
                    sigText = $" · 专属:{sc.Name}";
                }
            }

            TMP_Text nameTxt = PrepUiTheme.CreateText("Name", row.transform, $"{ch.Name}   <size=78%>{weaponSummary}</size>", 17f, isDeployed ? PrepUiTheme.TextPrimary : PrepUiTheme.TextMuted, TextAlignmentOptions.Left, FontStyles.Bold);
            nameTxt.enableAutoSizing = true;
            nameTxt.fontSizeMin = 11;
            nameTxt.fontSizeMax = 17;
            nameTxt.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            nameTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            nameTxt.rectTransform.offsetMin = new Vector2(96f, 2f);
            nameTxt.rectTransform.offsetMax = new Vector2(isCmdCandidate ? -98f : -12f, 28f);

            int lv = st != null ? st.Level : ch.InitLevel;
            int exp = st != null ? st.CurrentExp : 0;
            TMP_Text subTxt = PrepUiTheme.CreateText("Sub", row.transform, $"Lv.{lv} · <color=#49C5E8>EXP {exp}/100</color> · {(cls != null ? cls.Name : string.Empty)}{sigText}", 12.5f, PrepUiTheme.TextSecondary, TextAlignmentOptions.Left);
            subTxt.richText = true;
            subTxt.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            subTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            subTxt.rectTransform.offsetMin = new Vector2(96f, -24f);
            subTxt.rectTransform.offsetMax = new Vector2(isCmdCandidate ? -98f : -12f, 2f);

            if (isCmdCandidate)
            {
                Button cmdBtn = PrepUiTheme.CreateButton(
                    "SetCommander",
                    row.transform,
                    isCommander ? "★ 主帅" : "设主帅",
                    13f,
                    isCommander ? new Color(0.46f, 0.36f, 0.12f, 0.98f) : PrepUiTheme.InkBgDark,
                    isCommander ? PrepUiTheme.GoldBright : PrepUiTheme.TextSecondary,
                    isCommander ? PrepUiTheme.GoldBright : PrepUiTheme.GoldDim);
                var cRect = (RectTransform)cmdBtn.transform;
                cRect.anchorMin = new Vector2(1f, 0.5f);
                cRect.anchorMax = new Vector2(1f, 0.5f);
                cRect.pivot = new Vector2(1f, 0.5f);
                cRect.anchoredPosition = new Vector2(-10f, 0f);
                cRect.sizeDelta = new Vector2(80f, 34f);
                cmdBtn.onClick.AddListener(() =>
                {
                    bool ok = session.TrySelectCommander(charId, out string msg);
                    SetFeedback(msg, !ok);
                    Refresh();
                    if (ok)
                    {
                        onRosterChanged?.Invoke();
                    }
                });
            }

            spawnedRows.Add(row.gameObject);
        }
    }
}
