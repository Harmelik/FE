using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace FE.Core
{
    public sealed class BattleHistoryService
    {
        private readonly BattleContext context;
        private readonly List<BattleHistoryEntry> entries = new();
        private readonly ReadOnlyCollection<BattleHistoryEntry> entriesView;
        private int maxEntries = int.MaxValue;
        private readonly int maxRewinds;
        internal event Action Rewound;

        public IReadOnlyList<BattleHistoryEntry> Entries => entriesView;
        public int Count => entries.Count;
        public int MaxEntries => maxEntries;
        public bool CanRewind => !context.VictorySettled && entries.Count > 0 &&
            (maxRewinds < 0 || context.RewindCount < maxRewinds);

        public BattleHistoryService(BattleContext context, int maxRewinds = -1)
        {
            this.maxRewinds = maxRewinds;
            this.context = context ??
                throw new ArgumentNullException(nameof(context));
            entriesView =
                new ReadOnlyCollection<BattleHistoryEntry>(entries);
        }

        public void SetMaxEntries(int limit)
        {
            if (limit <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(limit),
                    limit,
                    "History limit must be greater than zero.");
            }

            maxEntries = limit;
            TrimOldestEntries();
        }

        public bool TryRewindToBefore(int entryIndex)
        {
            if (!CanRewind || entryIndex < 0 || entryIndex >= entries.Count)
            {
                return false;
            }

            BattleSnapshot snapshot =
                entries[entryIndex].BeforeState;
            BattleSnapshotService.Restore(context, snapshot);
            entries.RemoveRange(entryIndex, entries.Count - entryIndex);
            context.RewindCount++;
            Rewound?.Invoke();
            return true;
        }

        internal void RecordUnitAction(
            BattleSnapshot beforeState,
            UnitId actorUnitId,
            Faction actorFaction,
            IReadOnlyList<BattleHistoryStep> steps)
        {
            var copiedSteps =
                new BattleHistoryStep[steps.Count];

            for (int i = 0; i < steps.Count; i++)
            {
                copiedSteps[i] = steps[i];
            }

            entries.Add(new BattleHistoryEntry(
                BattleHistoryKind.UnitAction,
                beforeState,
                actorUnitId,
                actorFaction,
                copiedSteps));
            TrimOldestEntries();
        }

        internal void RecordPhaseTransition(
            BattleSnapshot beforeState,
            BattlePhaseTransitionResult transition)
        {
            entries.Add(new BattleHistoryEntry(
                BattleHistoryKind.PhaseTransition,
                beforeState,
                null,
                null,
                Array.Empty<BattleHistoryStep>(),
                transition));
            TrimOldestEntries();
        }

        internal void RecordCardPlay(
            BattleSnapshot beforeState,
            CardPlayResult cardPlayResult,
            IReadOnlyList<BattleHistoryStep> priorSteps = null)
        {
            BattleHistoryStep[] copiedSteps = Array.Empty<BattleHistoryStep>();
            if (priorSteps != null && priorSteps.Count > 0)
            {
                copiedSteps = new BattleHistoryStep[priorSteps.Count];
                for (int i = 0; i < priorSteps.Count; i++)
                {
                    copiedSteps[i] = priorSteps[i];
                }
            }

            entries.Add(new BattleHistoryEntry(
                BattleHistoryKind.CardPlay,
                beforeState,
                cardPlayResult.CasterUnitId,
                cardPlayResult.CasterUnitId.HasValue ? Faction.Player : null,
                copiedSteps,
                null,
                cardPlayResult));
            TrimOldestEntries();
        }

        private void TrimOldestEntries()
        {
            int removeCount = entries.Count - maxEntries;
            if (removeCount > 0)
            {
                entries.RemoveRange(0, removeCount);
            }
        }
    }
}
