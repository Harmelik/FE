#if UNITY_EDITOR || DEVELOPMENT_BUILD
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    public sealed class BattleAiDebugDrawer : MonoBehaviour
    {
        private TMP_Text info;
        private TMP_Text difficulty;

        private void Awake()
        {
            var rect = (RectTransform)transform;
            rect.sizeDelta = new Vector2(860f, rect.sizeDelta.y);
            Button show = PrepUiTheme.CreateButton("DbgAiInfo", transform, "", 13f,
                PrepUiTheme.InkBgRow, PrepUiTheme.GoldBright, PrepUiTheme.GoldDim);
            Button mode = PrepUiTheme.CreateButton("DbgAiDifficulty", transform, "", 13f,
                PrepUiTheme.InkBgRow, PrepUiTheme.GoldBright, PrepUiTheme.GoldDim);
            info = show.GetComponentInChildren<TMP_Text>();
            difficulty = mode.GetComponentInChildren<TMP_Text>();
            show.onClick.AddListener(BattleAiDebugOptions.ToggleInfo);
            mode.onClick.AddListener(BattleAiDebugOptions.CycleDifficulty);
        }

        private void OnEnable()
        {
            BattleAiDebugOptions.Changed += Refresh;
            Refresh();
        }

        private void OnDisable()
        {
            BattleAiDebugOptions.Changed -= Refresh;
        }

        private void Refresh()
        {
            info.text = BattleAiDebugOptions.ShowEnemyAiDebugInfo ? "F8 AI 信息 开" : "F8 AI 信息 关";
            difficulty.text = "F9 AI " + BattleAiDebugOptions.DifficultyLabel;
        }
    }
}
#endif
