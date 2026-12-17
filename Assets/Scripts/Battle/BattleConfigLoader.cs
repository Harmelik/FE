using System;
using System.IO;
using FE.Core.Config;
using UnityEngine;

namespace FE.Battle
{
    /// <summary>
    /// Loads exported JSON config tables from Unity Resources/ConfigData into FE.Core.Config.Config.
    /// </summary>
    public static class BattleConfigLoader
    {
        private const string ResourcesFolder = "ConfigData/";

        public static void EnsureLoaded()
        {
            if (Config.IsLoaded)
            {
                return;
            }

            Reload();
        }

        public static void Reload()
        {
            Config.LoadAll(LoadJsonAsset);
        }

        private static string LoadJsonAsset(string tableName)
        {
            if (string.IsNullOrEmpty(tableName))
            {
                throw new ArgumentException("Table name cannot be null or empty.", nameof(tableName));
            }

            string resourcePath = ResourcesFolder + tableName;
            TextAsset asset = Resources.Load<TextAsset>(resourcePath);
            if (asset == null)
            {
                throw new FileNotFoundException(
                    "Missing exported config TextAsset at Resources/" + resourcePath + ".json. Run 'Tools/FE/Export Excel Configs' first.",
                    resourcePath);
            }

            return asset.text;
        }
    }
}
