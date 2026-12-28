using System;
using System.Collections.Generic;
using FE.Core;
using FE.Core.Config;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    public struct FullScreenHeaderRefs
    {
        public Image Bar;
        public TMP_Text TitleText;
        public Button PrevCharBtn;
        public TMP_Text CharSwitcherLabel;
        public Button NextCharBtn;
        public TMP_Text ToastText;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public Button DebugToggleBtn;
#endif
        public Button BackBtn;
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public struct DebugDrawerRefs
    {
        public GameObject Root;
        public Button LevelUpBtn;
        public Button MasteryBtn;
        public Button TraumaBtn;
    }
#endif

    public struct RosterSidebarRefs
    {
        public Image Panel;
        public Transform Content;
    }

    /// <summary>
    /// Shared layout builders, quick-switch helpers, collapsible debug drawer,
    /// and safe collection utilities for the 3 standalone Engage-style prep screens
    /// (Inventory, Skills, Reclass).
    /// </summary>
    public static class PrepUnitPanelCommon
    {
        public static FullScreenHeaderRefs BuildFullScreenHeader(
            RectTransform root,
            string pageTitle,
            Action onPrevChar,
            Action onNextChar,
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Action onToggleDebug,
#endif
            Action onClose)
        {
            Image header = PrepUiTheme.CreatePanel("HeaderBar", root, PrepUiTheme.InkBgDark, PrepUiTheme.GoldBorder);
            header.rectTransform.anchorMin = new Vector2(0f, 1f);
            header.rectTransform.anchorMax = new Vector2(1f, 1f);
            header.rectTransform.pivot = new Vector2(0.5f, 1f);
            header.rectTransform.anchoredPosition = Vector2.zero;
            header.rectTransform.sizeDelta = new Vector2(0f, 66f);

            TMP_Text title = PrepUiTheme.CreateText(
                "Title",
                header.transform,
                pageTitle,
                22f,
                PrepUiTheme.GoldBright,
                TextAlignmentOptions.Left,
                FontStyles.Bold);
            title.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            title.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            title.rectTransform.pivot = new Vector2(0f, 0.5f);
            title.rectTransform.anchoredPosition = new Vector2(24f, 0f);
            title.rectTransform.sizeDelta = new Vector2(300f, 36f);

            // Character quick-switcher capsule: [◀ Q]  Name · Lv.X Class  [E ▶]
            Image switcher = PrepUiTheme.CreatePanel("CharSwitcher", header.transform, PrepUiTheme.InkBgRow, PrepUiTheme.GoldDim);
            switcher.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            switcher.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            switcher.rectTransform.pivot = new Vector2(0f, 0.5f);
            switcher.rectTransform.anchoredPosition = new Vector2(336f, 0f);
            switcher.rectTransform.sizeDelta = new Vector2(496f, 40f);

            Button prevBtn = PrepUiTheme.CreateButton("PrevChar", switcher.transform, "◀ Q", 13f, PrepUiTheme.InkBgDark, PrepUiTheme.GoldBright, PrepUiTheme.GoldDim);
            var prevRect = (RectTransform)prevBtn.transform;
            prevRect.anchorMin = new Vector2(0f, 0.5f);
            prevRect.anchorMax = new Vector2(0f, 0.5f);
            prevRect.pivot = new Vector2(0f, 0.5f);
            prevRect.anchoredPosition = new Vector2(4f, 0f);
            prevRect.sizeDelta = new Vector2(64f, 32f);
            if (onPrevChar != null)
            {
                prevBtn.onClick.AddListener(() => onPrevChar());
            }

            TMP_Text switcherLabel = PrepUiTheme.CreateText(
                "CurrentCharLabel",
                switcher.transform,
                string.Empty,
                16f,
                PrepUiTheme.TextPrimary,
                TextAlignmentOptions.Center,
                FontStyles.Bold);
            switcherLabel.rectTransform.anchorMin = Vector2.zero;
            switcherLabel.rectTransform.anchorMax = Vector2.one;
            switcherLabel.rectTransform.offsetMin = new Vector2(72f, 2f);
            switcherLabel.rectTransform.offsetMax = new Vector2(-72f, -2f);

            Button nextBtn = PrepUiTheme.CreateButton("NextChar", switcher.transform, "E ▶", 13f, PrepUiTheme.InkBgDark, PrepUiTheme.GoldBright, PrepUiTheme.GoldDim);
            var nextRect = (RectTransform)nextBtn.transform;
            nextRect.anchorMin = new Vector2(1f, 0.5f);
            nextRect.anchorMax = new Vector2(1f, 0.5f);
            nextRect.pivot = new Vector2(1f, 0.5f);
            nextRect.anchoredPosition = new Vector2(-4f, 0f);
            nextRect.sizeDelta = new Vector2(64f, 32f);
            if (onNextChar != null)
            {
                nextBtn.onClick.AddListener(() => onNextChar());
            }

            TMP_Text toast = PrepUiTheme.CreateText(
                "Toast",
                header.transform,
                string.Empty,
                15f,
                PrepUiTheme.GoldBright,
                TextAlignmentOptions.Right,
                FontStyles.Bold);
            toast.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            toast.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            toast.rectTransform.offsetMin = new Vector2(796f, -18f);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            toast.rectTransform.offsetMax = new Vector2(-326f, 18f);

            Button debugBtn = PrepUiTheme.CreateButton("DebugToggleBtn", header.transform, "⚙ 调试", 14f, PrepUiTheme.InkBgRow, PrepUiTheme.TextSecondary, PrepUiTheme.GoldDim);
            var dbgRect = (RectTransform)debugBtn.transform;
            dbgRect.anchorMin = new Vector2(1f, 0.5f);
            dbgRect.anchorMax = new Vector2(1f, 0.5f);
            dbgRect.pivot = new Vector2(1f, 0.5f);
            dbgRect.anchoredPosition = new Vector2(-196f, 0f);
            dbgRect.sizeDelta = new Vector2(110f, 38f);
            if (onToggleDebug != null)
            {
                debugBtn.onClick.AddListener(() => onToggleDebug());
            }
#else
            toast.rectTransform.offsetMax = new Vector2(-196f, 18f);
#endif

            Button backBtn = PrepUiTheme.CreateButton("BackBtn", header.transform, "返回整备 [Esc]", 15f, PrepUiTheme.InkBgRow, PrepUiTheme.GoldBright, PrepUiTheme.GoldBorder);
            var backRect = (RectTransform)backBtn.transform;
            backRect.anchorMin = new Vector2(1f, 0.5f);
            backRect.anchorMax = new Vector2(1f, 0.5f);
            backRect.pivot = new Vector2(1f, 0.5f);
            backRect.anchoredPosition = new Vector2(-20f, 0f);
            backRect.sizeDelta = new Vector2(164f, 40f);
            if (onClose != null)
            {
                backBtn.onClick.AddListener(() => onClose());
            }

            return new FullScreenHeaderRefs
            {
                Bar = header,
                TitleText = title,
                PrevCharBtn = prevBtn,
                CharSwitcherLabel = switcherLabel,
                NextCharBtn = nextBtn,
                ToastText = toast,
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                DebugToggleBtn = debugBtn,
#endif
                BackBtn = backBtn
            };
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public static DebugDrawerRefs BuildCollapsibleDebugDrawer(
            RectTransform root,
            Action onLevelUp,
            Action onMastery,
            Action onToggleTrauma)
        {
            Image drawer = PrepUiTheme.CreatePanel("DebugDrawer", root, new Color(0.05f, 0.08f, 0.13f, 0.98f), PrepUiTheme.GoldBorder);
            drawer.rectTransform.anchorMin = new Vector2(1f, 1f);
            drawer.rectTransform.anchorMax = new Vector2(1f, 1f);
            drawer.rectTransform.pivot = new Vector2(1f, 1f);
            drawer.rectTransform.anchoredPosition = new Vector2(-20f, -72f);
            drawer.rectTransform.sizeDelta = new Vector2(580f, 46f);

            HorizontalLayoutGroup hlg = drawer.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(10, 10, 7, 7);
            hlg.spacing = 10f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            Button lvBtn = PrepUiTheme.CreateButton("DbgLevelUp", drawer.transform, "+1级 (固定成长)", 13f, PrepUiTheme.InkBgRow, PrepUiTheme.GoldBright, PrepUiTheme.GoldDim);
            if (onLevelUp != null) lvBtn.onClick.AddListener(() => onLevelUp());

            Button mstBtn = PrepUiTheme.CreateButton("DbgMastery", drawer.transform, "+50 职业精通", 13f, PrepUiTheme.InkBgRow, PrepUiTheme.GoldBright, PrepUiTheme.GoldDim);
            if (onMastery != null) mstBtn.onClick.AddListener(() => onMastery());

            Button trmBtn = PrepUiTheme.CreateButton("DbgTrauma", drawer.transform, "切换创伤状态", 13f, new Color(0.28f, 0.12f, 0.14f, 0.96f), PrepUiTheme.ErrorRed, PrepUiTheme.ErrorRed);
            if (onToggleTrauma != null) trmBtn.onClick.AddListener(() => onToggleTrauma());

            drawer.gameObject.SetActive(false);
            drawer.gameObject.AddComponent<BattleAiDebugDrawer>();
            return new DebugDrawerRefs
            {
                Root = drawer.gameObject,
                LevelUpBtn = lvBtn,
                MasteryBtn = mstBtn,
                TraumaBtn = trmBtn
            };
        }
#endif

        public static RosterSidebarRefs BuildRosterSidebar(RectTransform root, float width = 250f)
        {
            Image charPanel = PrepUiTheme.CreatePanel("CharListPanel", root, PrepUiTheme.InkBgPanel, PrepUiTheme.GoldBorder);
            charPanel.rectTransform.anchorMin = new Vector2(0f, 0f);
            charPanel.rectTransform.anchorMax = new Vector2(0f, 1f);
            charPanel.rectTransform.offsetMin = new Vector2(18f, 20f);
            charPanel.rectTransform.offsetMax = new Vector2(18f + width, -80f);

            TMP_Text charHdr = PrepUiTheme.CreateText("CharHdr", charPanel.transform, "我方名册", 18f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            charHdr.rectTransform.anchorMin = new Vector2(0f, 1f);
            charHdr.rectTransform.anchorMax = new Vector2(1f, 1f);
            charHdr.rectTransform.pivot = new Vector2(0.5f, 1f);
            charHdr.rectTransform.anchoredPosition = new Vector2(0f, -12f);
            charHdr.rectTransform.sizeDelta = new Vector2(-24f, 26f);

            Image div = PrepUiTheme.CreateDivider("HdrDiv", charPanel.transform, PrepUiTheme.GoldDim, 1f);
            div.rectTransform.anchorMin = new Vector2(0f, 1f);
            div.rectTransform.anchorMax = new Vector2(1f, 1f);
            div.rectTransform.pivot = new Vector2(0.5f, 1f);
            div.rectTransform.anchoredPosition = new Vector2(0f, -44f);
            div.rectTransform.sizeDelta = new Vector2(-24f, 1f);

            Transform content = CreateScrollContent(charPanel.transform, "CharScroll", 10f, 10f, 10f, 54f, 8f);
            return new RosterSidebarRefs
            {
                Panel = charPanel,
                Content = content
            };
        }

        public static void PopulateRosterSidebar(
            Transform content,
            List<GameObject> spawned,
            PrepSessionState session,
            int selectedCharId,
            Action<int> onSelect)
        {
            ClearList(spawned);
            if (session == null || content == null)
            {
                return;
            }

            for (int i = 0; i < session.RosterCharacterIds.Count; i++)
            {
                int charId = session.RosterCharacterIds[i];
                if (!Config.Character.TryGet(charId, out CharacterConfig ch))
                {
                    continue;
                }

                CharacterProgressionState st = session.RosterState.GetOrCreateCharacter(charId);
                Config.Class.TryGet(st.CurrentClassId, out ClassConfig cls);

                bool isSel = charId == selectedCharId;
                bool isDep = session.IsDeployed(charId);

                Image row = PrepUiTheme.CreatePanel(
                    $"Char_{charId}",
                    content,
                    isSel ? PrepUiTheme.InkBgRowSelected : PrepUiTheme.InkBgRow,
                    isSel ? PrepUiTheme.GoldBright : (st.HasTrauma ? PrepUiTheme.ErrorRed : PrepUiTheme.GoldDim));
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 64f;

                Button btn = row.gameObject.AddComponent<Button>();
                btn.targetGraphic = row;
                if (onSelect != null)
                {
                    btn.onClick.AddListener(() => onSelect(charId));
                }

                // First-char emblem badge
                string shortGlyph = !string.IsNullOrEmpty(ch.Name) ? ch.Name.Substring(0, 1) : "?";
                Image emblem = PrepUiTheme.CreatePanel("Emblem", row.transform, PrepUiTheme.InkBgDark, isSel ? PrepUiTheme.GoldBright : PrepUiTheme.GoldDim);
                emblem.rectTransform.anchorMin = new Vector2(0f, 0.5f);
                emblem.rectTransform.anchorMax = new Vector2(0f, 0.5f);
                emblem.rectTransform.pivot = new Vector2(0f, 0.5f);
                emblem.rectTransform.anchoredPosition = new Vector2(10f, 0f);
                emblem.rectTransform.sizeDelta = new Vector2(38f, 38f);
                emblem.raycastTarget = false;

                TMP_Text glyphTxt = PrepUiTheme.CreateText("Glyph", emblem.transform, shortGlyph, 17f, isSel ? PrepUiTheme.GoldBright : PrepUiTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
                PrepUiTheme.Stretch(glyphTxt.rectTransform);

                TMP_Text nameTxt = PrepUiTheme.CreateText("Name", row.transform, ch.Name, 16f, isSel ? PrepUiTheme.GoldBright : PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
                nameTxt.rectTransform.anchorMin = new Vector2(0f, 0.5f);
                nameTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                nameTxt.rectTransform.offsetMin = new Vector2(56f, 2f);
                nameTxt.rectTransform.offsetMax = new Vector2(-54f, 26f);

                string sub = $"Lv.{st.Level} · <color=#49C5E8>EXP {st.CurrentExp}/100</color> · {(cls != null ? cls.Name : string.Empty)}";
                TMP_Text subTxt = PrepUiTheme.CreateText("Sub", row.transform, sub, 12.5f, PrepUiTheme.TextSecondary, TextAlignmentOptions.Left);
                subTxt.richText = true;
                subTxt.rectTransform.anchorMin = new Vector2(0f, 0.5f);
                subTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                subTxt.rectTransform.offsetMin = new Vector2(56f, -24f);
                subTxt.rectTransform.offsetMax = new Vector2(-54f, 2f);

                string badge = st.HasTrauma ? "创伤" : (isDep ? "出战" : "待命");
                Color badgeColor = st.HasTrauma ? PrepUiTheme.ErrorRed : (isDep ? PrepUiTheme.SuccessGreen : PrepUiTheme.TextMuted);
                TMP_Text badgeTxt = PrepUiTheme.CreateText("Badge", row.transform, badge, 12f, badgeColor, TextAlignmentOptions.Right, FontStyles.Bold);
                badgeTxt.rectTransform.anchorMin = new Vector2(1f, 0.5f);
                badgeTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                badgeTxt.rectTransform.pivot = new Vector2(1f, 0.5f);
                badgeTxt.rectTransform.anchoredPosition = new Vector2(-10f, 0f);
                badgeTxt.rectTransform.sizeDelta = new Vector2(46f, 24f);

                spawned.Add(row.gameObject);
            }
        }

        public static void UpdateHeaderCharLabel(TMP_Text label, CharacterProgressionState st)
        {
            if (label == null || st == null)
            {
                return;
            }

            Config.Character.TryGet(st.CharacterId, out CharacterConfig ch);
            Config.Class.TryGet(st.CurrentClassId, out ClassConfig cls);
            string chName = ch != null ? ch.Name : st.CharacterId.ToString();
            string clsName = cls != null ? cls.Name : string.Empty;
            string traumaMark = st.HasTrauma ? "  <color=#F25C5C>[创伤]</color>" : string.Empty;
            label.richText = true;
            label.text = $"{chName} · Lv.{st.Level} <color=#49C5E8>EXP {st.CurrentExp}/100</color> · {clsName}{traumaMark}";
        }

        public static Transform CreateScrollContent(Transform parent, string name, float padL, float padR, float padB, float padT, float spacing)
        {
            RectTransform scrollGo = PrepUiTheme.CreateRect(name, parent);
            scrollGo.anchorMin = Vector2.zero;
            scrollGo.anchorMax = Vector2.one;
            scrollGo.offsetMin = new Vector2(padL, padB);
            scrollGo.offsetMax = new Vector2(-padR, -padT);
            Image catcher = scrollGo.gameObject.AddComponent<Image>();
            catcher.color = new Color(0f, 0f, 0f, 0f);
            catcher.raycastTarget = true;

            ScrollRect scroll = scrollGo.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = true;
            scroll.scrollSensitivity = 48f;

            RectTransform vp = PrepUiTheme.CreateRect("Viewport", scrollGo);
            PrepUiTheme.Stretch(vp);
            vp.gameObject.AddComponent<RectMask2D>();

            RectTransform content = PrepUiTheme.CreateRect("Content", vp);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            VerticalLayoutGroup vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = spacing;
            vlg.padding = new RectOffset(2, 2, 2, 6);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter csf = content.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = vp;
            scroll.content = content;
            return content;
        }

        public static void EnsureValidSelectedChar(PrepSessionState session, ref int selectedCharacterId)
        {
            if (session == null || session.RosterCharacterIds.Count == 0)
            {
                return;
            }

            if (!ContainsInt(session.RosterCharacterIds, selectedCharacterId))
            {
                selectedCharacterId = session.RosterCharacterIds[0];
            }
        }

        public static int StepCharacterId(PrepSessionState session, int currentId, int delta)
        {
            if (session == null || session.RosterCharacterIds.Count == 0)
            {
                return currentId;
            }

            IReadOnlyList<int> roster = session.RosterCharacterIds;
            int idx = -1;
            for (int i = 0; i < roster.Count; i++)
            {
                if (roster[i] == currentId)
                {
                    idx = i;
                    break;
                }
            }

            if (idx < 0)
            {
                return roster[0];
            }

            int next = (idx + delta) % roster.Count;
            if (next < 0)
            {
                next += roster.Count;
            }

            return roster[next];
        }

        public static void HandleQuickSwitchHotkeys(PrepSessionState session, ref int selectedCharacterId, Action onSwitched)
        {
            if (session == null || session.RosterCharacterIds.Count <= 1)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.Q))
            {
                int next = StepCharacterId(session, selectedCharacterId, -1);
                if (next != selectedCharacterId)
                {
                    selectedCharacterId = next;
                    onSwitched?.Invoke();
                }
            }
            else if (Input.GetKeyDown(KeyCode.E))
            {
                int next = StepCharacterId(session, selectedCharacterId, 1);
                if (next != selectedCharacterId)
                {
                    selectedCharacterId = next;
                    onSwitched?.Invoke();
                }
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public static string ExecuteDebugLevelUp(CharacterProgressionState st)
        {
            LevelUpResult r = st.ApplyFixedLevelUp();
            var parts = new List<string>();
            if (r.Gains.Hp > 0) parts.Add($"HP+{r.Gains.Hp}");
            if (r.Gains.Patk > 0) parts.Add($"力+{r.Gains.Patk}");
            if (r.Gains.Matk > 0) parts.Add($"魔+{r.Gains.Matk}");
            if (r.Gains.Pdef > 0) parts.Add($"物防+{r.Gains.Pdef}");
            if (r.Gains.Mdef > 0) parts.Add($"魔防+{r.Gains.Mdef}");
            if (r.Gains.Spd > 0) parts.Add($"速+{r.Gains.Spd}");
            if (r.Gains.Dex > 0) parts.Add($"技+{r.Gains.Dex}");
            if (r.Gains.Lck > 0) parts.Add($"运+{r.Gains.Lck}");
            if (r.Gains.Build > 0) parts.Add($"体格+{r.Gains.Build}");
            string gainStr = parts.Count > 0 ? string.Join(" ", parts) : "0跳点（余数已累计）";
            return $"升级 Lv.{r.OldLevel}→{r.NewLevel}：{gainStr}";
        }

        public static string ExecuteDebugMastery(CharacterProgressionState st)
        {
            ClassMasteryGainResult r = st.AddClassMasteryExp(50);
            if (r.NewlyMastered && Config.Passive.TryGet(r.UnlockedPassiveId, out PassiveConfig p))
            {
                return $"职业精通！已解锁可带走特技《{p.Name}》。";
            }

            return $"当前职业精通经验：{r.NewMasteryExp}/{r.RequiredExp}";
        }

        public static string ExecuteDebugToggleTrauma(CharacterProgressionState st, out bool isError)
        {
            st.SetTrauma(!st.HasTrauma);
            isError = st.HasTrauma;
            return st.HasTrauma
                ? "已施加创伤（全属性-2 + 弱点《战地创伤》）。"
                : "已清除创伤。";
        }
#endif

        public static void ShowToast(TMP_Text toastText, string msg, bool isError = false)
        {
            if (toastText == null)
            {
                return;
            }

            toastText.text = msg ?? string.Empty;
            toastText.color = isError ? PrepUiTheme.ErrorRed : PrepUiTheme.GoldBright;
        }

        public static bool ContainsInt(IReadOnlyList<int> list, int value)
        {
            if (list == null)
            {
                return false;
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == value)
                {
                    return true;
                }
            }

            return false;
        }

        public static string WeaponCatLabel(WeaponCategoryCfg c)
        {
            switch (c)
            {
                case WeaponCategoryCfg.Sword: return "剑";
                case WeaponCategoryCfg.Lance: return "枪";
                case WeaponCategoryCfg.Axe: return "斧";
                case WeaponCategoryCfg.Bow: return "弓";
                case WeaponCategoryCfg.Tome: return "魔导书";
                case WeaponCategoryCfg.Crossbow: return "弩·机括";
                default: return c.ToString();
            }
        }

        public static void PlaceRightSmallBtn(Button btn, float rightOffsetX, float width, float height = 28f)
        {
            var r = (RectTransform)btn.transform;
            r.anchorMin = new Vector2(1f, 0.5f);
            r.anchorMax = new Vector2(1f, 0.5f);
            r.pivot = new Vector2(1f, 0.5f);
            r.anchoredPosition = new Vector2(rightOffsetX, 0f);
            r.sizeDelta = new Vector2(width, height);
        }

        public static void ClearList(List<GameObject> list)
        {
            if (list == null)
            {
                return;
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null)
                {
                    if (Application.isPlaying)
                    {
                        UnityEngine.Object.Destroy(list[i]);
                    }
                    else
                    {
                        UnityEngine.Object.DestroyImmediate(list[i]);
                    }
                }
            }

            list.Clear();
        }
    }
}
