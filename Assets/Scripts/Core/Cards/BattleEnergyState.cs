using System;

namespace FE.Core
{
    public readonly struct BattleEnergyRules
    {
        public static BattleEnergyRules Default =>
            new BattleEnergyRules(
                startingEnergy: 2,
                maxEnergy: 6,
                turnStartEnergy: 0,
                combatGain: 1,
                killBonusGain: 1);

        public int StartingEnergy { get; }
        public int MaxEnergy { get; }
        public int TurnStartEnergy { get; }
        public int CombatGain { get; }
        public int KillBonusGain { get; }

        public BattleEnergyRules(
            int startingEnergy,
            int maxEnergy,
            int turnStartEnergy,
            int combatGain,
            int killBonusGain)
        {
            if (maxEnergy < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxEnergy),
                    maxEnergy,
                    "Max energy cannot be negative.");
            }

            if (startingEnergy < 0 || startingEnergy > maxEnergy)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(startingEnergy),
                    startingEnergy,
                    "Starting energy must be within [0, MaxEnergy].");
            }

            if (turnStartEnergy < 0 || combatGain < 0 || killBonusGain < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(combatGain),
                    "Energy gain amounts cannot be negative.");
            }

            StartingEnergy = startingEnergy;
            MaxEnergy = maxEnergy;
            TurnStartEnergy = turnStartEnergy;
            CombatGain = combatGain;
            KillBonusGain = killBonusGain;
        }
    }

    public readonly struct BattleEnergySnapshot
    {
        public int CurrentEnergy { get; }
        public int MaxEnergy { get; }

        public BattleEnergySnapshot(int currentEnergy, int maxEnergy)
        {
            if (maxEnergy < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxEnergy),
                    maxEnergy,
                    "Max energy cannot be negative.");
            }

            if (currentEnergy < 0 || currentEnergy > maxEnergy)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(currentEnergy),
                    currentEnergy,
                    "Snapshot energy must be within [0, MaxEnergy].");
            }

            CurrentEnergy = currentEnergy;
            MaxEnergy = maxEnergy;
        }
    }

    /// <summary>
    /// Tracks battle energy pool, spending, combat/kill recovery, and snapshots.
    /// </summary>
    public sealed class BattleEnergyState
    {
        public BattleEnergyRules Rules { get; }
        public int CurrentEnergy { get; private set; }
        public int MaxEnergy => Rules.MaxEnergy;

        public BattleEnergyState(BattleEnergyRules rules)
        {
            Rules = rules;
            CurrentEnergy = rules.StartingEnergy;
        }

        public BattleEnergyState()
            : this(BattleEnergyRules.Default)
        {
        }

        public bool CanSpend(int cost)
        {
            return cost >= 0 && CurrentEnergy >= cost;
        }

        internal bool TrySpend(int cost)
        {
            if (!CanSpend(cost))
            {
                return false;
            }

            CurrentEnergy -= cost;
            return true;
        }

        internal int Gain(int amount)
        {
            if (amount <= 0)
            {
                return 0;
            }

            int before = CurrentEnergy;
            CurrentEnergy = Math.Min(MaxEnergy, CurrentEnergy + amount);
            return CurrentEnergy - before;
        }

        public BattleEnergySnapshot CaptureState()
        {
            return new BattleEnergySnapshot(CurrentEnergy, MaxEnergy);
        }

        internal void RestoreState(BattleEnergySnapshot snapshot)
        {
            if (snapshot.MaxEnergy != MaxEnergy)
            {
                throw new InvalidOperationException(
                    "Snapshot energy max does not match the battle energy rules.");
            }

            CurrentEnergy = snapshot.CurrentEnergy;
        }
    }
}
