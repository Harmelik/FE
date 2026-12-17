using System.Collections.Generic;
using FE.Core;
using FE.Core.Config;
using TMPro;
using UnityEngine;

namespace FE.Presentation
{
    /// <summary>
    /// 
    /// </summary>
    public class UnitInfoView : MonoBehaviour
    {
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private TMP_Text m_UnitName;
        [SerializeField] private TMP_Text m_OccupationName;
        [SerializeField] private TMP_Text m_Lv;
        [SerializeField] private TMP_Text m_HP;
        [SerializeField] private TMP_Text m_ATKLabel;
        [SerializeField] private TMP_Text m_ATK;
        [SerializeField] private TMP_Text m_Hit;
        [SerializeField] private TMP_Text m_PDEF;
        [SerializeField] private TMP_Text m_MDEF;
        [SerializeField] private TMP_Text m_SPDLabel;
        [SerializeField] private TMP_Text m_SPD;
        [SerializeField] private TMP_Text m_StatusSummary;
        [SerializeField] private TMP_Text m_PassiveSummary;

        public bool IsVisible { get; private set; }
        public RectTransform PanelRect => transform as RectTransform;
        public TMP_Text StatusSummaryText => m_StatusSummary;
        public TMP_Text PassiveSummaryText => m_PassiveSummary;

        private void Awake()
        {
            ResolveReferences();
            Hide();
        }

        public void Show(BattleUnit unit)
        {
            Show(unit, null);
        }

        public void Show(BattleUnit unit, BattleMap map)
        {
            if (unit == null || unit.IsDead)
            {
                Hide();
                return;
            }

            ResolveReferences();
            SetVisible(true);
            SetText(m_UnitName, unit.DisplayName);
            SetText(m_OccupationName, unit.UnitClass.DisplayName);
            SetText(m_Lv, unit.Level.ToString());
            bool isMagical =
                unit.EquippedWeapon.DamageType == DamageType.Magical;
            TerrainProfile terrain =
                map != null && map.IsInside(unit.CurGrid)
                    ? map.GetTerrain(unit.CurGrid)
                    : TerrainCatalog.Get(TerrainType.Plain);

            SetText(m_ATKLabel, isMagical ? "MATK" : "PATK");
            SetText(
                m_ATK,
                unit.GetAttackPower(terrain).ToString());
            SetText(
                m_HP,
                $"{unit.CurHP}/{unit.BaseStats.MaxHP}");
            SetText(
                m_Hit,
                unit.GetPanelHit().ToString());
            SetText(
                m_PDEF,
                unit.GetEffectiveDefense(DamageType.Physical, terrain).ToString());
            SetText(
                m_MDEF,
                unit.GetEffectiveDefense(DamageType.Magical, terrain).ToString());
            SetText(m_SPDLabel, "SPD");
            SetText(
                m_SPD,
                unit.AttackSpeed.ToString());

            string statusSummary = FormatStatusSummary(unit);
            bool hasStatus = !string.IsNullOrEmpty(statusSummary);
            if (m_StatusSummary != null)
            {
                m_StatusSummary.text = statusSummary;
                m_StatusSummary.gameObject.SetActive(hasStatus);
            }

            string passiveSummary = FormatPassiveSummary(unit);
            bool hasPassives = !string.IsNullOrEmpty(passiveSummary);
            if (m_PassiveSummary != null)
            {
                m_PassiveSummary.text = passiveSummary;
                m_PassiveSummary.gameObject.SetActive(hasPassives);
                if (hasPassives && m_StatusSummary != null)
                {
                    Vector2 basePos = m_StatusSummary.rectTransform.anchoredPosition;
                    m_PassiveSummary.rectTransform.anchoredPosition = hasStatus
                        ? new Vector2(basePos.x, basePos.y - 34f)
                        : basePos;
                }
            }
        }

        public static string FormatPassiveSummary(BattleUnit unit)
        {
            if (unit?.AllPassiveIds == null || unit.AllPassiveIds.Count == 0 || !Config.IsLoaded)
            {
                return string.Empty;
            }

            var names = new List<string>(unit.AllPassiveIds.Count);
            for (int i = 0; i < unit.AllPassiveIds.Count; i++)
            {
                if (Config.Passive.TryGet(unit.AllPassiveIds[i], out PassiveConfig cfg) &&
                    !string.IsNullOrEmpty(cfg.Name))
                {
                    names.Add(cfg.Name);
                }
            }

            return names.Count == 0
                ? string.Empty
                : $"特技：{string.Join(" · ", names)}";
        }

        public static string FormatStatusSummary(BattleUnit unit)
        {
            if (unit?.Statuses == null || unit.Statuses.Count == 0)
            {
                return string.Empty;
            }

            var parts = new List<string>();
            for (int i = 0; i < unit.Statuses.Count; i++)
            {
                UnitStatusInstance status = unit.Statuses[i];
                if (status.Type == UnitStatusType.Shield ||
                    (status.Type == UnitStatusType.MovementDelta && status.Value == 0))
                {
                    continue;
                }

                string turnSuffix = status.IsPermanent || status.Scope == StatusScope.NextStrike
                    ? string.Empty
                    : $"({status.RemainingTurns}回合)";

                string entry = status.Type switch
                {
                    UnitStatusType.Rooted => $"禁足{turnSuffix}",
                    UnitStatusType.PercentMaxHpDot => $"流血{status.Value}%{turnSuffix}",
                    UnitStatusType.Poisoned => $"中毒{status.Value}{turnSuffix}",
                    UnitStatusType.NextStrikeDamageBonus => $"下次攻击+{status.Value}",
                    UnitStatusType.NextStrikeCritBonus => $"下次暴击+{status.Value}%",
                    UnitStatusType.AttackSpeedBonus => $"攻速+{status.Value}{turnSuffix}",
                    UnitStatusType.ApplyPoisonOnHit => $"下次攻击淬毒({status.Value})",
                    UnitStatusType.Broken => "破防(无法反击)",
                    UnitStatusType.PAtkDelta when status.Value >= 0 => $"物攻+{status.Value}{turnSuffix}",
                    UnitStatusType.PAtkDelta => $"物攻{status.Value}{turnSuffix}",
                    UnitStatusType.MAtkDelta when status.Value >= 0 => $"魔攻+{status.Value}{turnSuffix}",
                    UnitStatusType.MAtkDelta => $"魔攻{status.Value}{turnSuffix}",
                    UnitStatusType.PhyDefDelta when status.Value >= 0 => $"物防+{status.Value}{turnSuffix}",
                    UnitStatusType.PhyDefDelta => $"物防{status.Value}{turnSuffix}",
                    UnitStatusType.MagicDefDelta when status.Value >= 0 => $"魔防+{status.Value}{turnSuffix}",
                    UnitStatusType.MagicDefDelta => $"魔防{status.Value}{turnSuffix}",
                    UnitStatusType.AllStatsDelta when status.Value >= 0 => $"全属性+{status.Value}{turnSuffix}",
                    UnitStatusType.AllStatsDelta => $"全属性{status.Value}{turnSuffix}",
                    UnitStatusType.MovementDelta when status.Value > 0 => $"移动+{status.Value}{turnSuffix}",
                    UnitStatusType.MovementDelta when status.Value < 0 => $"移动{status.Value}{turnSuffix}",
                    _ => string.Empty
                };

                if (!string.IsNullOrEmpty(entry))
                {
                    parts.Add(entry);
                }
            }

            return parts.Count == 0
                ? string.Empty
                : $"状态：{string.Join(" · ", parts)}";
        }

        public void Hide()
        {
            SetVisible(false);
        }

        private void ResolveReferences()
        {
            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
            }

            m_UnitName ??= FindText("UnitName");
            m_OccupationName ??= FindText("OccupationName");
            m_Lv ??= FindText("LvText") ??
                     FindText("Lv") ??
                     FindText("LevelText");
            m_HP ??= FindText("HPText");
            m_ATKLabel ??= FindText("Atk");
            m_ATK ??= FindText("AtkText");
            m_Hit ??= FindText("HitText");
            m_PDEF ??= FindText("PDEFText");
            m_MDEF ??= FindText("MDEFText");
            m_SPDLabel ??= FindText("SPD");
            m_SPD ??= FindText("SPDText");
            EnsureSpeedRow();
            m_StatusSummary ??= FindText("StatusSummaryText");
            EnsureStatusSummaryRow();
            m_PassiveSummary ??= FindText("PassiveSummaryText");
            EnsurePassiveSummaryRow();
        }

        private void EnsurePassiveSummaryRow()
        {
            if (m_PassiveSummary != null || m_StatusSummary == null)
            {
                return;
            }

            m_PassiveSummary = Instantiate(m_StatusSummary, m_StatusSummary.transform.parent, false);
            m_PassiveSummary.name = "PassiveSummaryText";
            m_PassiveSummary.text = string.Empty;
            m_PassiveSummary.color = new Color(0.72f, 0.90f, 1f, 1f);
            RectTransform rect = m_PassiveSummary.rectTransform;
            Vector2 basePos = m_StatusSummary.rectTransform.anchoredPosition;
            rect.anchoredPosition = new Vector2(basePos.x, basePos.y - 34f);
            m_PassiveSummary.gameObject.SetActive(false);
        }

        private void EnsureStatusSummaryRow()
        {
            if (m_StatusSummary != null)
            {
                return;
            }

            TMP_Text template = m_SPDLabel != null ? m_SPDLabel : FindText("MDEF");
            if (template != null)
            {
                m_StatusSummary = Instantiate(template, template.transform.parent, false);
                m_StatusSummary.name = "StatusSummaryText";
                RectTransform rect = m_StatusSummary.rectTransform;
                rect.pivot = new Vector2(0f, 1f);
                Vector2 basePos = template.rectTransform.anchoredPosition;
                rect.anchoredPosition = new Vector2(basePos.x, basePos.y - 32f);
                rect.sizeDelta = new Vector2(310f, 38f);
                m_StatusSummary.fontSize = Mathf.Max(14f, template.fontSize * 0.72f);
            }
            else
            {
                var go = new GameObject("StatusSummaryText", typeof(RectTransform), typeof(TextMeshProUGUI));
                var rect = go.GetComponent<RectTransform>();
                rect.SetParent(transform, false);
                rect.anchorMin = new Vector2(0f, 0f);
                rect.anchorMax = new Vector2(1f, 0f);
                rect.pivot = new Vector2(0.5f, 0f);
                rect.anchoredPosition = new Vector2(0f, 8f);
                rect.sizeDelta = new Vector2(-24f, 36f);
                m_StatusSummary = go.GetComponent<TextMeshProUGUI>();
                if (TMP_Settings.defaultFontAsset != null)
                {
                    m_StatusSummary.font = TMP_Settings.defaultFontAsset;
                }

                m_StatusSummary.fontSize = 15f;
            }

            m_StatusSummary.text = string.Empty;
            m_StatusSummary.alignment = TextAlignmentOptions.TopLeft;
            m_StatusSummary.enableWordWrapping = true;
            m_StatusSummary.overflowMode = TextOverflowModes.Truncate;
            m_StatusSummary.color = new Color(0.96f, 0.85f, 0.50f, 1f);
            m_StatusSummary.raycastTarget = false;
            m_StatusSummary.gameObject.SetActive(false);
        }

        private void EnsureSpeedRow()
        {
            if (m_SPD != null)
            {
                return;
            }

            TMP_Text mdefLabel = FindText("MDEF");
            if (mdefLabel != null && m_SPDLabel == null)
            {
                m_SPDLabel = Instantiate(mdefLabel, mdefLabel.transform.parent, false);
                m_SPDLabel.name = "SPD";
                m_SPDLabel.text = "SPD";
                Vector2 labelPos = mdefLabel.rectTransform.anchoredPosition;
                labelPos.y -= 44f;
                m_SPDLabel.rectTransform.anchoredPosition = labelPos;
            }

            if (m_MDEF != null)
            {
                m_SPD = Instantiate(m_MDEF, m_MDEF.transform.parent, false);
                m_SPD.name = "SPDText";
                m_SPD.text = "0";
                Vector2 valuePos = m_MDEF.rectTransform.anchoredPosition;
                valuePos.y -= 44f;
                m_SPD.rectTransform.anchoredPosition = valuePos;
            }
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

        private static void SetText(TMP_Text text, string value)
        {
            if (text != null)
            {
                text.text = value;
            }
        }

        private void SetVisible(bool isVisible)
        {
            IsVisible = isVisible;
            if (canvasGroup == null)
            {
                return;
            }

            canvasGroup.alpha = isVisible ? 1f : 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }
    }
}

