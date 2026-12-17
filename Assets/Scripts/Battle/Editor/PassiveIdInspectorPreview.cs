using System.Collections.Generic;
using System.Text;
using FE.Core.Config;
using UnityEditor;

namespace FE.Battle.Editor
{
    internal static class PassivePreviewHelper
    {
        public static void DrawPassivePreviewBox(string title, IReadOnlyList<int> ids)
        {
            if (ids == null || ids.Count == 0)
            {
                return;
            }

            BattleConfigLoader.EnsureLoaded();
            StringBuilder sb = new StringBuilder();
            sb.Append(title).Append("：\n");
            for (int i = 0; i < ids.Count; i++)
            {
                int id = ids[i];
                if (id <= 0)
                {
                    continue;
                }

                if (Config.Passive.TryGet(id, out PassiveConfig cfg))
                {
                    sb.Append("• [").Append(id).Append("] ")
                        .Append(cfg.Name)
                        .Append(" (").Append(cfg.Category.GetDisplayName())
                        .Append(" / ").Append(cfg.Scope.GetDisplayName()).Append(")：")
                        .Append(cfg.Desc);
                }
                else
                {
                    sb.Append("• [").Append(id).Append("] <未在 Passive.json 中找到>");
                }

                if (i < ids.Count - 1)
                {
                    sb.Append('\n');
                }
            }

            EditorGUILayout.HelpBox(sb.ToString(), MessageType.Info);
        }
    }

    [CustomEditor(typeof(UnitDataDefinition))]
    [CanEditMultipleObjects]
    public sealed class UnitDataDefinitionEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            UnitDataDefinition def = (UnitDataDefinition)target;
            PassivePreviewHelper.DrawPassivePreviewBox("个人特技预览", def.PersonalPassiveIds);
            PassivePreviewHelper.DrawPassivePreviewBox("可装备特技预览", def.EquippedPassiveIds);
        }
    }

    [CustomEditor(typeof(UnitClassDefinition))]
    [CanEditMultipleObjects]
    public sealed class UnitClassDefinitionEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            UnitClassDefinition def = (UnitClassDefinition)target;
            PassivePreviewHelper.DrawPassivePreviewBox("职业特技预览", def.ClassPassiveIds);
        }
    }
}
