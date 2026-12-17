using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace FE.Core
{
    public readonly struct BattleCounterEntry
    {
        public string Key { get; }
        public int Value { get; }

        public BattleCounterEntry(string key, int value)
        {
            Key = key ?? string.Empty;
            Value = value;
        }
    }

    public sealed class BattleCounterSnapshot
    {
        public static readonly BattleCounterSnapshot Empty =
            new BattleCounterSnapshot(Array.Empty<BattleCounterEntry>(), Array.Empty<BattleCounterEntry>());

        public ReadOnlyCollection<BattleCounterEntry> TurnEntries { get; }
        public ReadOnlyCollection<BattleCounterEntry> BattleEntries { get; }

        public BattleCounterSnapshot(
            BattleCounterEntry[] turnEntries,
            BattleCounterEntry[] battleEntries)
        {
            TurnEntries = Array.AsReadOnly(turnEntries ?? Array.Empty<BattleCounterEntry>());
            BattleEntries = Array.AsReadOnly(battleEntries ?? Array.Empty<BattleCounterEntry>());
        }
    }

    /// <summary>
    /// Universal turn-scoped and battle-scoped integer counters with full Rewind snapshot support.
    /// Replaces ad-hoc per-skill counter fields in core controllers.
    /// </summary>
    public sealed class BattleCounterStore
    {
        public const string CardPlayedTotalKey = "card.played.total";

        private readonly Dictionary<string, int> turnCounters = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> battleCounters = new Dictionary<string, int>(StringComparer.Ordinal);

        public static string CardPlayedColorKey(CardColor color) =>
            "card.played.color." + color;

        public static string CardPlayedColorModeKey(CardColor color, CardCastMode castMode) =>
            "card.played.colormode." + color + "." + castMode;

        public static string PassiveBattleUsageKey(UnitId unitId, int passiveId) =>
            "passive.battle." + unitId.Value + "." + passiveId;

        public static string PassiveTurnPendingKey(UnitId unitId, int passiveId) =>
            "passive.turn." + unitId.Value + "." + passiveId;

        public int GetTurn(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return 0;
            }

            return turnCounters.TryGetValue(key, out int value) ? value : 0;
        }

        public int IncrementTurn(string key, int delta = 1)
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentException("Counter key cannot be empty.", nameof(key));
            }

            int next = GetTurn(key) + delta;
            turnCounters[key] = next;
            return next;
        }

        public void SetTurn(string key, int value)
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentException("Counter key cannot be empty.", nameof(key));
            }

            if (value == 0)
            {
                turnCounters.Remove(key);
            }
            else
            {
                turnCounters[key] = value;
            }
        }

        public void ClearTurn()
        {
            turnCounters.Clear();
        }

        public int GetBattle(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return 0;
            }

            return battleCounters.TryGetValue(key, out int value) ? value : 0;
        }

        public int IncrementBattle(string key, int delta = 1)
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentException("Counter key cannot be empty.", nameof(key));
            }

            int next = GetBattle(key) + delta;
            battleCounters[key] = next;
            return next;
        }

        public void SetBattle(string key, int value)
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentException("Counter key cannot be empty.", nameof(key));
            }

            if (value == 0)
            {
                battleCounters.Remove(key);
            }
            else
            {
                battleCounters[key] = value;
            }
        }

        public BattleCounterSnapshot CaptureState()
        {
            return new BattleCounterSnapshot(
                ToEntryArray(turnCounters),
                ToEntryArray(battleCounters));
        }

        internal void RestoreState(BattleCounterSnapshot snapshot)
        {
            turnCounters.Clear();
            battleCounters.Clear();

            if (snapshot == null)
            {
                return;
            }

            for (int i = 0; i < snapshot.TurnEntries.Count; i++)
            {
                BattleCounterEntry entry = snapshot.TurnEntries[i];
                turnCounters[entry.Key] = entry.Value;
            }

            for (int i = 0; i < snapshot.BattleEntries.Count; i++)
            {
                BattleCounterEntry entry = snapshot.BattleEntries[i];
                battleCounters[entry.Key] = entry.Value;
            }
        }

        private static BattleCounterEntry[] ToEntryArray(Dictionary<string, int> dict)
        {
            if (dict.Count == 0)
            {
                return Array.Empty<BattleCounterEntry>();
            }

            BattleCounterEntry[] entries = new BattleCounterEntry[dict.Count];
            int idx = 0;
            foreach (KeyValuePair<string, int> kv in dict)
            {
                entries[idx++] = new BattleCounterEntry(kv.Key, kv.Value);
            }

            Array.Sort(entries, (a, b) => string.Compare(a.Key, b.Key, StringComparison.Ordinal));
            return entries;
        }
    }
}
