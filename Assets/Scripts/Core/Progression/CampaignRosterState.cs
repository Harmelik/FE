using System;
using System.Linq;
using System.Collections.Generic;
using FE.Core.Config;

namespace FE.Core
{
    /// <summary>
    /// Holds all playable characters' progression states, shared convoy inventory,
    /// and Trauma weakness / bench-recovery logic across a campaign.
    /// </summary>
    public sealed class CampaignRosterState
    {
        public const int DefaultTraumaWeaknessCardId = 9003;

        private readonly Dictionary<int, CharacterProgressionState> characters = new Dictionary<int, CharacterProgressionState>();

        public List<int> UnlockedCardIds { get; } = new();
        // Prep receives the shared roster. Standalone rosters keep the stage's default rules.
        internal int? CampaignDifficultyId { get; set; }
        public ConvoyInventory Convoy { get; }
        public int TraumaWeaknessCardId { get; }
        public IReadOnlyDictionary<int, CharacterProgressionState> Characters => characters;

        public CampaignRosterState(
            ConvoyInventory convoy = null,
            int traumaWeaknessCardId = DefaultTraumaWeaknessCardId)
        {
            Convoy = convoy ?? ConvoyInventory.CreateDefaultTestConvoy();
            TraumaWeaknessCardId = traumaWeaknessCardId;
        }

        internal bool IsAlly(int id) => characters.ContainsKey(id) &&
            FE.Core.Config.Config.Stage.List.Any(stage => stage.RosterCharacterIds?.Contains(id) == true);

        public CharacterProgressionState GetOrCreateCharacter(int characterId)
        {
            if (characters.TryGetValue(characterId, out CharacterProgressionState existing))
            {
                return existing;
            }

            if (!FE.Core.Config.Config.Character.TryGet(characterId, out CharacterConfig cfg))
            {
                return null;
            }

            var state = new CharacterProgressionState(cfg);
            characters[characterId] = state;
            return state;
        }

        public List<int> BuildTraumaWeaknessCards(
            IReadOnlyCollection<int> deployedCharacterIds,
            int difficultyId)
        {
            var weaknesses = new List<int>();
            if (deployedCharacterIds == null || TraumaWeaknessCardId <= 0 || !FE.Core.Config.Config.IsLoaded)
            {
                return weaknesses;
            }

            if (FE.Core.Config.Config.Difficulty.TryGet(difficultyId, out DifficultyConfig diff) && !diff.EnableTraumaWeakness)
            {
                return weaknesses;
            }

            foreach (int charId in deployedCharacterIds)
            {
                if (characters.TryGetValue(charId, out CharacterProgressionState state) && state.HasTrauma)
                {
                    weaknesses.Add(TraumaWeaknessCardId);
                }
            }

            return weaknesses;
        }

        /// <summary>
        /// Automatically heals Trauma on every character who sat out the battle on the bench.
        /// </summary>
        public List<int> ResolvePostBattleBenchRecovery(IReadOnlyCollection<int> deployedCharacterIds)
        {
            var deployedSet = deployedCharacterIds != null
                ? new HashSet<int>(deployedCharacterIds)
                : new HashSet<int>();
            var cured = new List<int>();

            foreach (KeyValuePair<int, CharacterProgressionState> kv in characters)
            {
                if (kv.Value.HasTrauma && !deployedSet.Contains(kv.Key))
                {
                    kv.Value.SetTrauma(false);
                    cured.Add(kv.Key);
                }
            }

            return cured;
        }
    }
}
