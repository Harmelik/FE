using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using FE.Battle;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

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

        [MenuItem("Tools/FE/Export Luban Configs #%e")]
        public static void ExportLubanConfigs()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string genBatPath = Path.Combine(projectRoot, "ConfigTables", "gen.bat");
            if (!File.Exists(genBatPath))
            {
                Debug.LogError("[FE Luban] 未找到导表脚本: " + genBatPath);
                return;
            }

            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/c \"" + genBatPath + "\"",
                    WorkingDirectory = Path.GetDirectoryName(genBatPath) ?? projectRoot,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                using Process process = Process.Start(startInfo);
                if (process == null)
                {
                    Debug.LogError("[FE Luban] 启动 gen.bat 失败。");
                    return;
                }

                string stdout = process.StandardOutput.ReadToEnd();
                string stderr = process.StandardError.ReadToEnd();
                process.WaitForExit();

                if (process.ExitCode != 0)
                {
                    Debug.LogError("[FE Luban] 导表失败 (ExitCode=" + process.ExitCode + ")\n" + stdout + "\n" + stderr);
                    return;
                }

                AssetDatabase.Refresh();
                BattleConfigLoader.Reload();
                Debug.Log("[FE Luban] 导表成功并已重新加载配置！\n" + stdout);
            }
            catch (Exception ex)
            {
                Debug.LogError("[FE Luban] 导表异常: " + ex);
            }
        }

        [MenuItem("Tools/FE/Legacy/Export Excel Configs (Old)")]
        public static void ExportExcelConfigsLegacy()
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
                "[FE Config Exporter] 旧版导表成功！工作簿 {0} 个，枚举 {1} 个，数据表 {2} 张（共 {3} 行），C# 代码{4}。JSON 输出：{5}",
                result.WorkbookCount,
                result.EnumCount,
                result.SheetCount,
                result.TotalRowCount,
                result.CsFileChanged ? "已更新" : "无变化",
                "Assets/Resources/ConfigData/"));
        }
    }
}
