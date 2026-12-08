using FE.Core;
using TMPro;
using UnityEngine;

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

        private void Awake()
        {
            objectiveText ??=
                FindText("ObjectiveText");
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
            context = battleContext;
            commandProcessor = processor;
            commandProcessor.StateChanged += Refresh;
            Refresh(context);
        }

        public void Refresh(BattleContext battleContext)
        {
            if (objectiveText == null ||
                battleContext == null)
            {
                return;
            }

            BattleObjectiveProgress progress =
                battleContext.Objective.GetProgress(
                    battleContext);

            string objective =
                GetObjectiveLabel(
                    battleContext.Objective.Kind);
            string status = progress.IsSatisfied
                ? "OBJECTIVE COMPLETE"
                : $"Defeated: {progress.Completed} / " +
                  $"{progress.Required}";

            objectiveText.text =
                $"MAIN OBJECTIVE\n{objective}\n{status}";
            objectiveText.color = progress.IsSatisfied
                ? completedColor
                : inProgressColor;
        }

        private void OnDestroy()
        {
            Unbind();
        }

        private void Unbind()
        {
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

        private static string GetObjectiveLabel(
            BattleObjectiveKind kind)
        {
            return kind switch
            {
                BattleObjectiveKind.Rout =>
                    "Defeat all enemies",
                BattleObjectiveKind.DefeatBoss =>
                    "Defeat the enemy commander",
                _ => string.Empty
            };
        }
    }
}
