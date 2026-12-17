using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FE.Editor.ConfigExporter
{
    public static class ExcelConfigMenu
    {
        public static string GetDesignDataDirectory()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return Path.Combine(projectRoot, "DesignData");
        }

        public static string GetJsonOutputDirectory()
        {
            return Path.Combine(Application.dataPath, "Resources", "ConfigData");
        }

        public static string GetGeneratedCSharpPath()
        {
            return Path.Combine(Application.dataPath, "Scripts", "Core", "Config", "Generated", "GameConfigs.Generated.cs");
        }

        [MenuItem("Tools/FE/Export Excel Configs #%e")]
        public static void ExportExcelConfigs()
        {
            string designDataDir = GetDesignDataDirectory();
            string jsonOutDir = GetJsonOutputDirectory();
            string csOutPath = GetGeneratedCSharpPath();

            ConfigExportResult result = ExcelConfigExporter.ExportAll(designDataDir, jsonOutDir, csOutPath);

            for (int i = 0; i < result.Warnings.Count; i++)
            {
                Debug.LogWarning("[FE Config Exporter] " + result.Warnings[i]);
            }

            if (!result.Success)
            {
                for (int i = 0; i < result.Errors.Count; i++)
                {
                    Debug.LogError("[FE Config Exporter] " + result.Errors[i]);
                }

                return;
            }

            AssetDatabase.Refresh();
            Debug.Log(string.Format(
                "[FE Config Exporter] 导表成功！工作簿 {0} 个，枚举 {1} 个，数据表 {2} 张（共 {3} 行），C# 代码{4}。JSON 输出：{5}",
                result.WorkbookCount,
                result.EnumCount,
                result.SheetCount,
                result.TotalRowCount,
                result.CsFileChanged ? "已更新" : "无变化",
                "Assets/Resources/ConfigData/"));
        }
    }
}
