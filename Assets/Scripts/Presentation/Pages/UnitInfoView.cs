using FE.Core;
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

        public bool IsVisible { get; private set; }
        public RectTransform PanelRect => transform as RectTransform;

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
                (unit.BaseStats.PhyDef +
                 terrain.PhyDefBonus).ToString());
            SetText(
                m_MDEF,
                (unit.BaseStats.MagicDef +
                 terrain.MagicDefBonus).ToString());
            SetText(m_SPDLabel, "SPD");
            SetText(
                m_SPD,
                unit.AttackSpeed.ToString());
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

