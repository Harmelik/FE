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

        public static bool TryParseTimestamp(string text, out DateTimeOffset utc)
        {
            utc = default;
            if (text == null || !System.Text.RegularExpressions.Regex.IsMatch(text,
                @"\A[0-9]{4}-[0-9]{2}-[0-9]{2}(?: [0-9]{2}:[0-9]{2}:[0-9]{2}|T[0-9]{2}:[0-9]{2}:[0-9]{2}(?:\.[0-9]{1,7})?(?:Z|[+-][0-9]{2}:?[0-9]{2}))\z"))
                return false;
            return DateTimeOffset.TryParseExact(text, TimestampFormats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out utc);
        }

        /// <summary>Pass default for empty slots. Equal instants favor the lower index. No valid slot returns -1.</summary>
        public static int FindLatestSlotIndex(IReadOnlyList<SaveSlotSummary> slots)
        {
            if (slots == null) throw new ArgumentNullException(nameof(slots));
            int best = -1;
            DateTimeOffset latest = default;
            for (int i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                if (slot.SaveVersion != CampaignSaveSerializer.CurrentSaveVersion || slot.StageId <= 0 ||
                    !TryParseTimestamp(slot.SavedAtUtc, out var savedAt))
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

            root["completedStageIds"] = WriteIntList(state.CompletedStageIds
                .Where(id => Config.Config.Stage.TryGet(id, out _)).Distinct().ToList());
            root["isCampaignCleared"] = state.IsCampaignCleared;
            var chapters = new JSONArray();
            var records = state.UniqueChapters().ToList();
            foreach (var chapter in records)
            {
                var row = new JSONObject
                {
                    ["stageId"] = chapter.StageId,
                    ["stageName"] = chapter.StageName,
                    ["turns"] = chapter.Turns,
                    ["rewinds"] = chapter.Rewinds,
                    ["defeatedEnemies"] = chapter.DefeatedEnemies,
                    ["totalEnemies"] = chapter.TotalEnemies,
                    ["bonusObjectiveAchieved"] = chapter.BonusObjectiveAchieved
                };
                if (chapter.UnitContributions != null)
                    row["unitContributions"] = WriteUnits(chapter.UnitContributions);
                chapters.Add(row);
            }
            root["chapterRecords"] = chapters;
            root["unitRecords"] = WriteUnits(state.UnitTotals(records).Values);
            if (state.LegacyUnits != null) root["legacyUnitRecords"] = WriteUnits(state.LegacyUnits.Values);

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

        // SimpleJSON accepts incomplete documents. Build its nodes only from complete tokens,
        // bounding nesting and checking integer lexemes before any conversion to double.
        private sealed class SaveReader
        {
            private readonly string text;
            private int index;
            public SaveReader(string text) => this.text = text;

            public JSONObject Read()
            {
                var root = Value(0) as JSONObject;
                WhiteSpace();
                if (root == null || index != text.Length) throw new FormatException();
                return root;
            }

            private char Peek => index < text.Length ? text[index] : '\0';
            private void WhiteSpace()
            {
                while (Peek == ' ' || Peek == '\t' || Peek == '\r' || Peek == '\n') index++;
            }

            private bool Take(char c)
            {
                if (Peek != c) return false;
                index++;
                return true;
            }

            private JSONNode Value(int depth)
            {
                if (depth > 64) throw new FormatException();
                WhiteSpace();
                if (Take('{'))
                {
                    var obj = new JSONObject();
                    WhiteSpace();
                    if (Take('}')) return obj;
                    do
                    {
                        WhiteSpace();
                        string key = ReadString();
                        WhiteSpace();
                        if (!Take(':') || obj.HasKey(key)) throw new FormatException();
                        obj[key] = Value(depth + 1);
                        WhiteSpace();
                    } while (Take(','));
                    if (!Take('}')) throw new FormatException();
                    return obj;
                }
                if (Take('['))
                {
                    var array = new JSONArray();
                    WhiteSpace();
                    if (Take(']')) return array;
                    do
                    {
                        array.Add(Value(depth + 1));
                        WhiteSpace();
                    } while (Take(','));
                    if (!Take(']')) throw new FormatException();
                    return array;
                }
                if (Peek == '"') return ReadString();
                if (Peek == 't') { Literal("true"); return true; }
                if (Peek == 'f') { Literal("false"); return false; }
                if (Peek == 'n') { Literal("null"); return JSONNull.CreateOrGet(); }

                // The save schema contains only signed Int32 numbers.
                int start = index;
                Take('-');
                if (!Take('0'))
                {
                    if (Peek < '1' || Peek > '9') throw new FormatException();
                    while (Peek >= '0' && Peek <= '9') index++;
                }
                return int.Parse(text.Substring(start, index - start), NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture);
            }

            private void Literal(string token)
            {
                foreach (char c in token)
                    if (!Take(c)) throw new FormatException();
            }

            private string ReadString()
            {
                if (!Take('"')) throw new FormatException();
                var value = new System.Text.StringBuilder();
                while (!Take('"'))
                {
                    if (Peek < ' ') throw new FormatException();
                    char c = text[index++];
                    if (c == '\\')
                    {
                        if (Take('u'))
                        {
                            c = (char)ushort.Parse(text.Substring(index, 4), NumberStyles.AllowHexSpecifier,
                                CultureInfo.InvariantCulture);
                            index += 4;
                        }
                        else
                        {
                            int escape = "\"\\/bfnrt".IndexOf(Peek);
                            if (escape < 0) throw new FormatException();
                            c = "\"\\/\b\f\n\r\t"[escape];
                            index++;
                        }
                    }
                    value.Append(c);
                }
                return value.ToString();
            }
        }

        private static int Integer(JSONNode node) =>
            node.IsNumber ? node.AsInt : throw new FormatException();

        private static int Number(JSONNode row, string key, int fallback = 0) =>
            row.HasKey(key) ? Integer(row[key]) : fallback;

        private static bool Flag(JSONNode row, string key)
        {
            if (!row.HasKey(key)) return false;
            return row[key].IsBoolean ? row[key].AsBool : throw new FormatException();
        }

        private static JSONArray ArrayField(JSONNode row, string key)
        {
            if (!row.HasKey(key)) return new JSONArray();
            return row[key] as JSONArray ?? throw new FormatException();
        }

        private static JSONArray WriteUnits(IEnumerable<CampaignUnitRecord> records)
        {
            var units = new JSONArray();
            foreach (var unit in records.OrderBy(u => u.CharacterId))
            {
                units.Add(new JSONObject
                {
                    ["characterId"] = unit.CharacterId,
                    ["battlesDeployed"] = unit.BattlesDeployed,
                    ["totalKills"] = unit.TotalKills,
                    ["totalRetreats"] = unit.TotalRetreats
                });
            }
            return units;
        }

        private static Dictionary<int, CampaignUnitRecord> ReadUnits(JSONArray rows, CampaignRosterState roster,
            bool perChapter = false)
        {
            var result = new Dictionary<int, CampaignUnitRecord>();
            foreach (var row in rows.Children)
            {
                int id = Integer(row["characterId"]);
                int deployed = Number(row, "battlesDeployed");
                int kills = Number(row, "totalKills");
                int retreats = Number(row, "totalRetreats");
                if (deployed < 0 || kills < 0 || retreats < 0 || retreats > deployed ||
                    (perChapter && (deployed != 1 || result.ContainsKey(id)))) throw new FormatException();
                if (roster.IsAlly(id)) result[id] = new CampaignUnitRecord(id, deployed, kills, retreats);
            }
            return result;
        }

        public static bool TryReadSummary(string json, out SaveSlotSummary summary)
            => Deserialize(json, out _, out summary);

        public static bool Deserialize(string json, out CampaignProgressState state, out SaveSlotSummary summary)
        {
            state = null;
            summary = default;
            if (string.IsNullOrWhiteSpace(json)) return false;
            try
            {
                var root = new SaveReader(json).Read();
                int stageId = Integer(root["currentStageId"]);
                int difficulty = Number(root, "difficultyId", 1);
                int gold = Number(root, "gold");
                int xpCap = Number(root, "campaignXpCap");
                if (Integer(root["saveVersion"]) != CurrentSaveVersion || gold < 0 || xpCap < 0 ||
                    stageId <= 0 || (Config.Config.IsLoaded && !Config.Config.Stage.TryGet(stageId, out _)) ||
                    difficulty <= 0 || (Config.Config.IsLoaded ? !Config.Config.Difficulty.TryGet(difficulty, out _) : difficulty > 3) ||
                    !root["characters"].IsArray) return false;

                // Early v1 exports could contain only the stage and characters.
                bool fullSave = root.HasKey("savedAtUtc") || root.HasKey("isCampaignCleared");
                if (fullSave && (!root.HasKey("campaignXpCap") || !root["completedStageIds"].IsArray ||
                    !root.HasKey("convoy") || (Config.Config.IsLoaded && root["characters"].Count == 0))) return false;
                if (root.HasKey("convoy") && (!root["convoy"].IsObject ||
                    !root["convoy"]["weapons"].IsArray || !root["convoy"]["items"].IsArray)) return false;
                if (root.HasKey("savedAtUtc") && !SaveSlotSelector.TryParseTimestamp(root["savedAtUtc"].Value, out _))
                    return false;
                var completed = ReadIntList(root, "completedStageIds")
                    .Where(id => Config.Config.Stage.TryGet(id, out _)).Distinct().ToList();
                bool cleared = root.HasKey("isCampaignCleared") ? Flag(root, "isCampaignCleared") :
                    completed.Any(id => Config.Config.Stage.Get(id).NextStageId == 0);

                var roster = ReadRoster(root["characters"], ReadConvoy(root["convoy"]),
                    allowCompactRows: !fullSave && !root.HasKey("convoy") && !root.HasKey("campaignXpCap"));
                var presetStore = new CommanderDeckPresetStore();
                foreach (var preset in ArrayField(root, "deckPresets").Children)
                    presetStore.SavePreset(Integer(preset["commanderId"]), ReadIntList(preset, "cardIds"));

                state = new CampaignProgressState(stageId, xpCap, difficulty, roster, presetStore, completed)
                {
                    Gold = gold, IsCampaignCleared = cleared
                };
                var chapters = new Dictionary<int, CampaignChapterRecord>();
                bool hasLedger = root.HasKey("legacyUnitRecords");
                foreach (var row in ArrayField(root, "chapterRecords").Children)
                {
                    // Even a discarded chapter identifies the accounting format.
                    hasLedger |= row.HasKey("unitContributions");
                    int id = Integer(row["stageId"]);
                    if (!Config.Config.Stage.TryGet(id, out _)) continue;
                    int defeated = Number(row, "defeatedEnemies");
                    int total = Number(row, "totalEnemies");
                    if (defeated < 0 || defeated > total) throw new FormatException();
                    var contributions = row.HasKey("unitContributions")
                        ? ReadUnits(ArrayField(row, "unitContributions"), roster, true) : null;
                    if (contributions != null && contributions.Values.Sum(u => (long)u.TotalKills) > defeated)
                        throw new FormatException();
                    chapters[id] = new CampaignChapterRecord(id, row["stageName"].Value, Number(row, "turns"),
                        Number(row, "rewinds"), defeated, total, Flag(row, "bonusObjectiveAchieved"), contributions?.Values);
                }
                state.ChapterRecords.AddRange(chapters.Values);
                // Validate the cached totals, but only import them from pre-ledger saves.
                var units = ReadUnits(ArrayField(root, "unitRecords"), roster);
                if (hasLedger)
                {
                    state.RebuildUnitRecords(ReadUnits(ArrayField(root, "legacyUnitRecords"), roster));
                }
                else
                {
                    foreach (var pair in units) state.UnitRecords.Add(pair.Key, pair.Value);
                }


                int stockStageId = Number(root, "shopStockStageId");
                if (root.HasKey("shopPurchasedCounts"))
                {
                    if (!root["shopPurchasedCounts"].IsObject) throw new FormatException();
                    foreach (var pair in root["shopPurchasedCounts"])
                    {
                        int count = Integer(pair.Value);
                        if (stockStageId == stageId && count > 0) state.ShopPurchasedCounts[pair.Key] = count;
                    }
                }
                foreach (var id in ReadIntList(root, "unlockedCardIds"))
                    if (id > 0 && !state.UnlockedCardIds.Contains(id)) state.UnlockedCardIds.Add(id);
                state.SelectedCommanderId = Number(root, "selectedCommanderId");
                state.SavedDeploymentStageId = Number(root, "savedDeploymentStageId");
                foreach (var position in ArrayField(root, "savedDeployedPositions").Children)
                {
                    int id = Integer(position["charId"]);
                    var grid = new GridCoord(Integer(position["x"]), Integer(position["y"]));
                    if (id > 0) state.SavedDeployedPositions[id] = grid;
                }
                summary = new SaveSlotSummary(CurrentSaveVersion, stageId, root["stageName"].Value, xpCap,
                    completed.Union(chapters.Keys).Count(), root["savedAtUtc"].Value, root["label"].Value,
                    difficulty, CampaignEndingService.GetDifficultyName(difficulty), gold, cleared,
                    (int)Math.Min(int.MaxValue, chapters.Values.Sum(c => (long)c.Turns)));
                return true;
            }
            catch
            {
                state = null;
                return false;
            }
        }

        private static ConvoyInventory ReadConvoy(JSONNode data)
        {
            var convoy = new ConvoyInventory();
            if (data == null) return convoy;
            foreach (var row in data["weapons"].Children)
            {
                int id = Integer(row["id"]), qty = Integer(row["qty"]);
                if (id <= 0 || qty < 0) throw new FormatException();
                convoy.AddWeapon(id, qty);
            }
            foreach (var row in data["items"].Children)
            {
                int id = Integer(row["id"]), qty = Integer(row["qty"]);
                var uses = ReadIntList(row, "uses");
                if (id <= 0 || qty < uses.Count) throw new FormatException();
                foreach (int remaining in uses)
                {
                    if (remaining <= 0) throw new FormatException();
                    convoy.StoreItem(new ConsumableBackpackEntry(id, remaining));
                }
                convoy.AddItem(id, qty - uses.Count);
            }
            return convoy;
        }

        private static CampaignRosterState ReadRoster(JSONNode characters, ConvoyInventory convoy, bool allowCompactRows)
        {
            var roster = new CampaignRosterState(convoy);
            foreach (var row in characters.Children)
            {
                int charId = Integer(row["characterId"]);
                int classId = Integer(row["currentClassId"]);
                if (roster.Characters.ContainsKey(charId)) throw new FormatException();
                var character = roster.GetOrCreateCharacter(charId);
                if (character == null || !roster.IsAlly(charId)) throw new FormatException();

                // Early v1 rows stored only character, class and optionally level.
                bool compact = allowCompactRows && row.Count == (row.HasKey("level") ? 3 : 2);
                if (compact && !Config.Config.Class.TryGet(classId, out _)) classId = character.CurrentClassId;
                var stats = compact ? character.CurrentStats : ReadStatBlock(row, "stats");
                if (classId <= 0 || !Config.Config.Class.TryGet(classId, out _) ||
                    stats.Hp <= 0 || stats.Patk < 0 || stats.Matk < 0 || stats.Pdef < 0 || stats.Mdef < 0 ||
                    stats.Spd < 0 || stats.Dex < 0 || stats.Lck < 0 || stats.Build < 0 ||
                    (!compact && !row["weapons"].IsArray)) throw new FormatException();

                var weapons = compact ? character.WeaponIds.ToList() : ReadIntList(row, "weapons");
                var items = ArrayField(row, "consumables");
                if (weapons.Count + items.Count > BattleUnit.MaxInventoryCapacity ||
                    weapons.Any(id => !Config.Config.Weapon.TryGet(id, out _)))
                    throw new FormatException();

                var profs = row.HasKey("profs")
                    ? ReadIntList(row, "profs").Select(id => (WeaponCategoryCfg)id).ToList()
                    : character.UnlockedProficiencies.ToList();
                var mastery = new Dictionary<int, int>();
                foreach (var entry in ArrayField(row, "masteryExp").Children)
                    mastery[Integer(entry["classId"])] = Integer(entry["exp"]);

                var consumables = new List<ConsumableBackpackEntry>();
                foreach (var entry in items.Children)
                {
                    int id = Integer(entry["id"]);
                    if (!Config.Config.Item.TryGet(id, out var item)) throw new FormatException();
                    int remaining = Number(entry, "uses", Math.Max(1, item.MaxUses));
                    if (remaining <= 0) throw new FormatException();
                    consumables.Add(new ConsumableBackpackEntry(id, remaining));
                }
                character.RestoreFromSaveData(
                    Number(row, "level", character.Level), Number(row, "currentExp"), classId,
                    stats, compact ? character.GrowthAccumulators : ReadStatBlock(row, "growthAcc"), Flag(row, "hasTrauma"),
                    profs, mastery, ReadIntList(row, "masteredClasses"), ReadIntList(row, "unlockedPassives"),
                    ReadIntList(row, "equippedPassives"), weapons, consumables);
            }
            return roster;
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

        private static StatBlock9Runtime ReadStatBlock(JSONNode row, string key)
        {
            if (!row.HasKey(key)) return default;
            var o = row[key];
            if (!o.IsObject) throw new FormatException();
            return new StatBlock9Runtime
            {
                Hp = Number(o, "hp"),
                Patk = Number(o, "patk"),
                Matk = Number(o, "matk"),
                Pdef = Number(o, "pdef"),
                Mdef = Number(o, "mdef"),
                Spd = Number(o, "spd"),
                Dex = Number(o, "dex"),
                Lck = Number(o, "lck"),
                Build = Number(o, "build")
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

        private static List<int> ReadIntList(JSONNode row, string key) =>
            ArrayField(row, key).Children.Select(Integer).ToList();
    }
}
