using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FE.Core.Config;
using Luban.SimpleJSON;

namespace FE.Core
{
    public readonly struct SaveSlotSummary
    {
        public int SaveVersion { get; }
        public int StageId { get; }
        public string StageName { get; }
        public int CampaignXpCap { get; }
        public int CompletedCount { get; }
        public int CompletedChapterCount => CompletedCount;
        public int DifficultyId { get; }
        public string DifficultyName { get; }
        public int Gold { get; }
        public bool IsCampaignCleared { get; }
        public int TotalTurns { get; }
        public string SavedAtUtc { get; }
        public string Label { get; }

        public SaveSlotSummary(
            int saveVersion,
            int stageId,
            string stageName,
            int campaignXpCap,
            int completedCount,
            string savedAtUtc,
            string label)
            : this(saveVersion, stageId, stageName, campaignXpCap, completedCount, savedAtUtc, label,
                0, string.Empty, 0, false, 0)
        {
        }

        public SaveSlotSummary(int saveVersion, int stageId, string stageName, int campaignXpCap,
            int completedCount, string savedAtUtc, string label, int difficultyId, string difficultyName,
            int gold, bool isCampaignCleared, int totalTurns)
        {
            SaveVersion = saveVersion;
            StageId = stageId;
            StageName = stageName ?? string.Empty;
            CampaignXpCap = campaignXpCap;
            CompletedCount = completedCount;
            SavedAtUtc = savedAtUtc ?? string.Empty;
            Label = label ?? string.Empty;
            DifficultyId = difficultyId;
            DifficultyName = difficultyName ?? string.Empty;
            Gold = gold;
            IsCampaignCleared = isCampaignCleared;
            TotalTurns = totalTurns;
        }
    }

    public static class SaveSlotSelector
    {
        private static readonly string[] TimestampFormats =
        {
            "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK", "yyyy-MM-dd'T'HH:mm:ssK",
            "yyyy-MM-dd HH:mm:ss" // Original v1 saves stored UTC without a zone.
        };

        /// <summary>Pass default for empty slots. Equal instants favor the lower index. No valid slot returns -1.</summary>
        public static int FindLatestSlotIndex(IReadOnlyList<SaveSlotSummary> slots)
        {
            if (slots == null) throw new ArgumentNullException(nameof(slots));
            int best = -1;
            DateTimeOffset latest = default;
            for (int i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                if (slot.SaveVersion <= 0 || slot.StageId <= 0 ||
                    !DateTimeOffset.TryParseExact(slot.SavedAtUtc, TimestampFormats, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var savedAt))
                    continue;
                if (best < 0 || savedAt > latest)
                {
                    best = i;
                    latest = savedAt;
                }
            }
            return best;
        }
    }

    /// <summary>
    /// Pure C# JSON serializer for CampaignProgressState using the existing Luban.SimpleJSON runtime
    /// (zero UnityEngine dependencies). Preserves full Engage fixed-growth accumulators, reclass state,
    /// consumable remaining charges (1.3B), convoy items, and commander deck presets.
    /// </summary>
    public static class CampaignSaveSerializer
    {
        public const int CurrentSaveVersion = 1;

        public static string Serialize(CampaignProgressState state, string label = "")
        {
            if (state == null) throw new ArgumentNullException(nameof(state));

            string stageName = FE.Core.Config.Config.IsLoaded && FE.Core.Config.Config.Stage.TryGet(state.CurrentStageId, out StageConfig st)
                ? st.Name
                : $"Stage {state.CurrentStageId}";

            var root = new JSONObject();
            root["saveVersion"] = CurrentSaveVersion;
            root["label"] = label ?? string.Empty;
            root["savedAtUtc"] = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            root["currentStageId"] = state.CurrentStageId;
            root["stageName"] = stageName;
            root["campaignXpCap"] = state.CampaignXpCap;
            root["gold"] = state.Gold;
            root["shopStockStageId"] = state.ShopStockStageId;
            var purchases = new JSONObject();
            foreach (var pair in state.ShopPurchasedCounts)
                purchases[pair.Key] = pair.Value;
            root["shopPurchasedCounts"] = purchases;
            root["unlockedCardIds"] = WriteIntList(state.UnlockedCardIds);
            root["difficultyId"] = state.DifficultyId;
            root["selectedCommanderId"] = state.SelectedCommanderId;
            root["savedDeploymentStageId"] = state.SavedDeploymentStageId;

            var savedPosArr = new JSONArray();
            foreach (KeyValuePair<int, GridCoord> kv in state.SavedDeployedPositions)
            {
                var po = new JSONObject();
                po["charId"] = kv.Key;
                po["x"] = kv.Value.x;
                po["y"] = kv.Value.y;
                savedPosArr.Add(po);
            }
            root["savedDeployedPositions"] = savedPosArr;

            root["completedStageIds"] = WriteIntList(state.CompletedStageIds);
            root["isCampaignCleared"] = state.IsCampaignCleared;
            var chapters = new JSONArray();
            foreach (var chapter in state.ChapterRecords)
            {
                chapters.Add(new JSONObject
                {
                    ["stageId"] = chapter.StageId,
                    ["stageName"] = chapter.StageName,
                    ["turns"] = chapter.Turns,
                    ["rewinds"] = chapter.Rewinds,
                    ["defeatedEnemies"] = chapter.DefeatedEnemies,
                    ["totalEnemies"] = chapter.TotalEnemies,
                    ["bonusObjectiveAchieved"] = chapter.BonusObjectiveAchieved
                });
            }
            root["chapterRecords"] = chapters;
            var units = new JSONArray();
            foreach (var unit in state.UnitRecords.Values.OrderBy(u => u.CharacterId))
            {
                units.Add(new JSONObject
                {
                    ["characterId"] = unit.CharacterId,
                    ["battlesDeployed"] = unit.BattlesDeployed,
                    ["totalKills"] = unit.TotalKills,
                    ["totalRetreats"] = unit.TotalRetreats
                });
            }
            root["unitRecords"] = units;

            // Convoy
            var convoyObj = new JSONObject();
            var convoyWeapons = new JSONArray();
            List<KeyValuePair<int, int>> wpns = state.RosterState.Convoy.GetWeaponEntries();
            for (int i = 0; i < wpns.Count; i++)
            {
                var e = new JSONObject();
                e["id"] = wpns[i].Key;
                e["qty"] = wpns[i].Value;
                convoyWeapons.Add(e);
            }
            convoyObj["weapons"] = convoyWeapons;

            var convoyItems = new JSONArray();
            List<KeyValuePair<int, int>> items = state.RosterState.Convoy.GetItemEntries();
            for (int i = 0; i < items.Count; i++)
            {
                var e = new JSONObject();
                e["id"] = items[i].Key;
                e["qty"] = items[i].Value;
                var uses = new JSONArray();
                foreach (int remaining in state.RosterState.Convoy.GetStoredUses(items[i].Key))
                    uses.Add(remaining);
                if (uses.Count > 0) e["uses"] = uses;
                convoyItems.Add(e);
            }
            convoyObj["items"] = convoyItems;
            root["convoy"] = convoyObj;

            // Characters
            var charsArr = new JSONArray();
            foreach (KeyValuePair<int, CharacterProgressionState> kv in state.RosterState.Characters)
            {
                CharacterProgressionState c = kv.Value;
                var co = new JSONObject();
                co["characterId"] = c.CharacterId;
                co["level"] = c.Level;
                co["currentExp"] = c.CurrentExp;
                co["currentClassId"] = c.CurrentClassId;
                co["hasTrauma"] = c.HasTrauma;
                co["stats"] = WriteStatBlock(c.CurrentStats);
                co["growthAcc"] = WriteStatBlock(c.GrowthAccumulators);

                var profs = new JSONArray();
                foreach (WeaponCategoryCfg p in c.UnlockedProficiencies)
                {
                    profs.Add((int)p);
                }
                co["profs"] = profs;

                var mExp = new JSONArray();
                foreach (KeyValuePair<int, int> mkv in c.ClassMasteryExpMap)
                {
                    var mo = new JSONObject();
                    mo["classId"] = mkv.Key;
                    mo["exp"] = mkv.Value;
                    mExp.Add(mo);
                }
                co["masteryExp"] = mExp;

                var mClasses = new JSONArray();
                foreach (int cid in c.MasteredClassIds)
                {
                    mClasses.Add(cid);
                }
                co["masteredClasses"] = mClasses;

                co["unlockedPassives"] = WriteIntList(c.UnlockedMasteryPassiveIds);
                co["equippedPassives"] = WriteIntList(c.EquippedCrossClassPassiveIds);
                co["weapons"] = WriteIntList(c.WeaponIds);

                var consArr = new JSONArray();
                for (int i = 0; i < c.Consumables.Count; i++)
                {
                    var ce = new JSONObject();
                    ce["id"] = c.Consumables[i].ItemId;
                    ce["uses"] = c.Consumables[i].RemainingUses;
                    consArr.Add(ce);
                }
                co["consumables"] = consArr;

                charsArr.Add(co);
            }
            root["characters"] = charsArr;

            // Commander deck presets
            var presetsArr = new JSONArray();
            if (FE.Core.Config.Config.IsLoaded)
            {
                IReadOnlyList<CommanderConfig> commanders = FE.Core.Config.Config.Commander.List;
                for (int i = 0; i < commanders.Count; i++)
                {
                    int cmdId = commanders[i].Id;
                    if (!state.PresetStore.HasPreset(cmdId))
                    {
                        continue;
                    }

                    var po = new JSONObject();
                    po["commanderId"] = cmdId;
                    po["cardIds"] = WriteIntList(state.PresetStore.GetPreset(cmdId));
                    presetsArr.Add(po);
                }
            }
            root["deckPresets"] = presetsArr;

            return root.ToString(2);
        }

        public static bool TryReadSummary(string json, out SaveSlotSummary summary)
            => TryReadSummary(json, out summary, out _, out _);

        private static bool TryReadSummary(string json, out SaveSlotSummary summary, out JSONNode root,
            out Dictionary<int, CampaignChapterRecord> chapters)
        {
            summary = default;
            root = null;
            chapters = new Dictionary<int, CampaignChapterRecord>();
            if (string.IsNullOrWhiteSpace(json))
            {
                return false;
            }

            try
            {
                root = JSON.Parse(json);
                if (root == null || !root.IsObject)
                {
                    return false;
                }

                var records = root["chapterRecords"];
                if (records.IsArray)
                {
                    for (int i = 0; i < records.Count; i++)
                    {
                        var row = records[i];
                        int id = row["stageId"].AsInt;
                        if (id <= 0) continue;
                        chapters[id] = new CampaignChapterRecord(id, row["stageName"].Value, row["turns"].AsInt,
                            row["rewinds"].AsInt, row["defeatedEnemies"].AsInt, row["totalEnemies"].AsInt,
                            row["bonusObjectiveAchieved"].AsBool);
                    }
                }
                int difficultyId = Math.Max(1, root["difficultyId"].AsInt);
                int completedCount = ReadIntList(root["completedStageIds"]).Where(id => id > 0).Union(chapters.Keys).Count();
                summary = new SaveSlotSummary(
                    root["saveVersion"].AsInt,
                    root["currentStageId"].AsInt,
                    root["stageName"].Value,
                    root["campaignXpCap"].AsInt,
                    completedCount,
                    root["savedAtUtc"].Value,
                    root["label"].Value,
                    difficultyId,
                    CampaignEndingService.GetDifficultyName(difficultyId),
                    root["gold"].AsInt,
                    root["isCampaignCleared"].AsBool,
                    (int)Math.Min(int.MaxValue, chapters.Values.Sum(c => (long)c.Turns)));
                return summary.SaveVersion > 0 && summary.StageId > 0;
            }
            catch
            {
                return false;
            }
        }

        public static bool Deserialize(string json, out CampaignProgressState state, out SaveSlotSummary summary)
        {
            state = null;
            summary = default;
            if (!TryReadSummary(json, out summary, out var root, out var chapters))
            {
                return false;
            }

            try
            {
                var convoy = new ConvoyInventory();
                JSONNode convoyObj = root["convoy"];
                if (convoyObj != null && convoyObj.IsObject)
                {
                    JSONNode wArr = convoyObj["weapons"];
                    if (wArr != null && wArr.IsArray)
                    {
                        for (int i = 0; i < wArr.Count; i++)
                        {
                            convoy.AddWeapon(wArr[i]["id"].AsInt, wArr[i]["qty"].AsInt);
                        }
                    }

                    JSONNode iArr = convoyObj["items"];
                    if (iArr != null && iArr.IsArray)
                    {
                        for (int i = 0; i < iArr.Count; i++)
                        {
                            int id = iArr[i]["id"].AsInt;
                            int qty = iArr[i]["qty"].AsInt;
                            JSONNode uses = iArr[i]["uses"];
                            if (uses != null && uses.IsArray)
                            {
                                for (int j = 0; j < uses.Count && qty > 0; j++, qty--)
                                    convoy.StoreItem(new ConsumableBackpackEntry(id, uses[j].AsInt));
                            }
                            convoy.AddItem(id, qty);
                        }
                    }
                }

                var roster = new CampaignRosterState(convoy);
                JSONNode charsArr = root["characters"];
                if (charsArr != null && charsArr.IsArray)
                {
                    for (int i = 0; i < charsArr.Count; i++)
                    {
                        JSONNode co = charsArr[i];
                        int charId = co["characterId"].AsInt;
                        CharacterProgressionState chState = roster.GetOrCreateCharacter(charId);
                        if (chState == null)
                        {
                            continue;
                        }

                        var profs = new List<WeaponCategoryCfg>();
                        JSONNode pArr = co["profs"];
                        if (pArr != null && pArr.IsArray)
                        {
                            for (int p = 0; p < pArr.Count; p++)
                            {
                                profs.Add((WeaponCategoryCfg)pArr[p].AsInt);
                            }
                        }
                        else profs.AddRange(chState.UnlockedProficiencies);

                        var mExpMap = new Dictionary<int, int>();
                        JSONNode mArr = co["masteryExp"];
                        if (mArr != null && mArr.IsArray)
                        {
                            for (int m = 0; m < mArr.Count; m++)
                            {
                                mExpMap[mArr[m]["classId"].AsInt] = mArr[m]["exp"].AsInt;
                            }
                        }

                        var consList = new List<ConsumableBackpackEntry>();
                        JSONNode cArr = co["consumables"];
                        if (cArr != null && cArr.IsArray)
                        {
                            for (int k = 0; k < cArr.Count; k++)
                            {
                                int id = cArr[k]["id"].AsInt;
                                JSONNode uses = cArr[k]["uses"];
                                int remaining = uses != null ? uses.AsInt :
                                    FE.Core.Config.Config.Item.TryGet(id, out var item) ? Math.Max(1, item.MaxUses) : 0;
                                consList.Add(new ConsumableBackpackEntry(id, remaining));
                            }
                        }

                        chState.RestoreFromSaveData(
                            co["level"].AsInt,
                            co["currentExp"].AsInt,
                            co["currentClassId"].AsInt,
                            ReadStatBlock(co["stats"]),
                            ReadStatBlock(co["growthAcc"]),
                            co["hasTrauma"].AsBool,
                            profs,
                            mExpMap,
                            ReadIntList(co["masteredClasses"]),
                            ReadIntList(co["unlockedPassives"]),
                            ReadIntList(co["equippedPassives"]),
                            ReadIntList(co["weapons"]),
                            consList);
                    }
                }

                var presetStore = new CommanderDeckPresetStore();
                JSONNode presetsArr = root["deckPresets"];
                if (presetsArr != null && presetsArr.IsArray)
                {
                    for (int i = 0; i < presetsArr.Count; i++)
                    {
                        int cmdId = presetsArr[i]["commanderId"].AsInt;
                        presetStore.SavePreset(cmdId, ReadIntList(presetsArr[i]["cardIds"]));
                    }
                }

                state = new CampaignProgressState(
                    summary.StageId,
                    summary.CampaignXpCap,
                    summary.DifficultyId,
                    roster,
                    presetStore,
                    ReadIntList(root["completedStageIds"]));
                state.Gold = summary.Gold;
                state.IsCampaignCleared = summary.IsCampaignCleared;
                state.ChapterRecords.AddRange(chapters.Values);
                var units = root["unitRecords"];
                if (units.IsArray)
                {
                    for (int i = 0; i < units.Count; i++)
                    {
                        var row = units[i];
                        int id = row["characterId"].AsInt;
                        if (id > 0)
                            state.UnitRecords[id] = new CampaignUnitRecord(id, row["battlesDeployed"].AsInt,
                                row["totalKills"].AsInt, row["totalRetreats"].AsInt);
                    }
                }
                JSONNode purchases = root["shopPurchasedCounts"];
                if (purchases != null && purchases.IsObject && root["shopStockStageId"].AsInt == state.CurrentStageId)
                {
                    foreach (var pair in purchases)
                        if (pair.Value.AsInt > 0) state.ShopPurchasedCounts[pair.Key] = pair.Value.AsInt;
                }
                foreach (var id in ReadIntList(root["unlockedCardIds"]))
                    if (id > 0 && !state.UnlockedCardIds.Contains(id)) state.UnlockedCardIds.Add(id);
                if (root["selectedCommanderId"] != null)
                {
                    state.SelectedCommanderId = root["selectedCommanderId"].AsInt;
                }
                if (root["savedDeploymentStageId"] != null)
                {
                    state.SavedDeploymentStageId = root["savedDeploymentStageId"].AsInt;
                }
                JSONNode posArr = root["savedDeployedPositions"];
                if (posArr != null && posArr.IsArray)
                {
                    for (int i = 0; i < posArr.Count; i++)
                    {
                        JSONNode po = posArr[i];
                        int charId = po["charId"].AsInt;
                        if (charId > 0)
                        {
                            state.SavedDeployedPositions[charId] = new GridCoord(po["x"].AsInt, po["y"].AsInt);
                        }
                    }
                }
                return true;
            }
            catch
            {
                state = null;
                return false;
            }
        }

        private static JSONObject WriteStatBlock(StatBlock9Runtime s)
        {
            var o = new JSONObject();
            o["hp"] = s.Hp;
            o["patk"] = s.Patk;
            o["matk"] = s.Matk;
            o["pdef"] = s.Pdef;
            o["mdef"] = s.Mdef;
            o["spd"] = s.Spd;
            o["dex"] = s.Dex;
            o["lck"] = s.Lck;
            o["build"] = s.Build;
            return o;
        }

        private static StatBlock9Runtime ReadStatBlock(JSONNode o)
        {
            if (o == null || !o.IsObject) return default;
            return new StatBlock9Runtime
            {
                Hp = o["hp"].AsInt,
                Patk = o["patk"].AsInt,
                Matk = o["matk"].AsInt,
                Pdef = o["pdef"].AsInt,
                Mdef = o["mdef"].AsInt,
                Spd = o["spd"].AsInt,
                Dex = o["dex"].AsInt,
                Lck = o["lck"].AsInt,
                Build = o["build"].AsInt
            };
        }

        private static JSONArray WriteIntList(IReadOnlyList<int> list)
        {
            var arr = new JSONArray();
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    arr.Add(list[i]);
                }
            }
            return arr;
        }

        private static List<int> ReadIntList(JSONNode node)
        {
            var list = new List<int>();
            if (node != null && node.IsArray)
            {
                for (int i = 0; i < node.Count; i++)
                {
                    list.Add(node[i].AsInt);
                }
            }
            return list;
        }
    }
}
