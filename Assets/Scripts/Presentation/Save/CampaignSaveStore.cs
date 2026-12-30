using System;
using System.IO;
using System.Text;
using FE.Core;
using UnityEngine;

namespace FE.Presentation
{
    /// <summary>
    /// Local JSON save/load storage under Application.persistentDataPath/Saves/.
    /// Slot 0 = Auto-save (written after clearing a chapter). Slots 1..3 = Manual save slots.
    /// </summary>
    public static class CampaignSaveStore
    {
        public const int AutoSaveSlot = 0;
        public const int ManualSlotCount = 3;
        public const int TotalSlotCount = 4;

        public static string SaveDirectory => Path.Combine(Application.persistentDataPath, "Saves");

        public static string GetSlotPath(int slotIndex)
        {
            return Path.Combine(SaveDirectory, $"slot_{slotIndex}.json");
        }

        public static bool HasSave(int slotIndex)
        {
            return File.Exists(GetSlotPath(slotIndex));
        }

        public static bool SaveSlot(int slotIndex, CampaignProgressState state, string label = "")
        {
            if (state == null || slotIndex < 0 || slotIndex >= TotalSlotCount)
            {
                return false;
            }

            string path = GetSlotPath(slotIndex);
            string temporary = path + ".tmp";
            try
            {
                Directory.CreateDirectory(SaveDirectory);
                string resolvedLabel = string.IsNullOrWhiteSpace(label)
                    ? (slotIndex == AutoSaveSlot ? "自动存档" : $"手动存档 {slotIndex}")
                    : label;
                string json = CampaignSaveSerializer.Serialize(state, resolvedLabel);
                if (!CampaignSaveSerializer.TryReadSummary(json, out _)) return false;
                File.WriteAllText(temporary, json, Encoding.UTF8);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"CampaignSaveStore: failed to save slot {slotIndex}: {ex.Message}");
                return false;
            }
            finally
            {
                try { File.Delete(temporary); }
                catch (Exception ex)
                {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    Debug.LogWarning($"Failed to remove temporary save: {ex.Message}");
#else
                    _ = ex;
#endif
                }
            }
        }

        public static bool TryLoadSlot(int slotIndex, out CampaignProgressState state, out SaveSlotSummary summary)
        {
            state = null;
            summary = default;
            string path = GetSlotPath(slotIndex);
            if (!File.Exists(path))
            {
                return false;
            }

            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                if (!CampaignSaveSerializer.Deserialize(json, out state, out summary)) return false;
                if (FE.Core.Config.Config.IsLoaded &&
                    (!FE.Core.Config.Config.Stage.TryGet(state.CurrentStageId, out _) ||
                     !FE.Core.Config.Config.Difficulty.TryGet(state.DifficultyId, out _)))
                {
                    state = null;
                    summary = default;
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"CampaignSaveStore: failed to load slot {slotIndex}: {ex.Message}");
                return false;
            }
        }

        public static bool TryReadSummary(int slotIndex, out SaveSlotSummary summary)
        {
            summary = default;
            string path = GetSlotPath(slotIndex);
            if (!File.Exists(path))
            {
                return false;
            }

            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                return CampaignSaveSerializer.TryReadSummary(json, out summary);
            }
            catch
            {
                return false;
            }
        }

        public static bool TryFindLatestSlot(out int slotIndex, out SaveSlotSummary summary)
        {
            var slots = new SaveSlotSummary[TotalSlotCount];
            for (int i = 0; i < slots.Length; i++)
                if (TryLoadSlot(i, out _, out var item)) slots[i] = item;

            slotIndex = SaveSlotSelector.FindLatestSlotIndex(slots);
            summary = slotIndex >= 0 ? slots[slotIndex] : default;
            return slotIndex >= 0;
        }

        public static bool DeleteSlot(int slotIndex)
        {
            string path = GetSlotPath(slotIndex);
            if (!File.Exists(path))
            {
                return false;
            }

            try
            {
                File.Delete(path);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"CampaignSaveStore: failed to delete slot {slotIndex}: {ex.Message}");
                return false;
            }
        }
    }
}
