using System;
using System.Collections.Generic;
using FE.Core;
using UnityEngine;

namespace FE.Battle
{
    [Serializable]
    public class DeckCardEntry
    {
        [SerializeField] private CardDefinition card;
        [SerializeField, Min(1)] private int count = 1;

        public CardDefinition Card => card;
        public int Count => count;
    }

    [CreateAssetMenu(
        fileName = "BattleDeckConfig",
        menuName = "FE/Battle/Battle Deck Config")]
    public class BattleDeckConfig : ScriptableObject
    {
        [Header("Energy Rules")]
        [SerializeField, Min(0)] private int startingEnergy = 2;
        [SerializeField, Min(0)] private int maxEnergy = 6;
        [SerializeField, Min(0)] private int turnStartEnergy;
        [SerializeField, Min(0)] private int combatGain = 1;
        [SerializeField, Min(0)] private int killBonusGain = 1;

        [Header("Card Draw Rules")]
        [SerializeField, Min(0)] private int openingHandSize = 4;
        [SerializeField, Min(0)] private int turnStartDrawCount = 2;
        [SerializeField, Min(0)] private int maxHandSize = 6;
        [SerializeField] private bool discardHandAtTurnEnd;

        [Header("Deck List")]
        [SerializeField] private List<DeckCardEntry> cards = new List<DeckCardEntry>();

        public int StartingEnergy => startingEnergy;
        public int MaxEnergy => maxEnergy;
        public int TurnStartEnergy => turnStartEnergy;
        public int CombatGain => combatGain;
        public int KillBonusGain => killBonusGain;
        public int OpeningHandSize => openingHandSize;
        public int TurnStartDrawCount => turnStartDrawCount;
        public int MaxHandSize => maxHandSize;
        public bool DiscardHandAtTurnEnd => discardHandAtTurnEnd;
        public IReadOnlyList<DeckCardEntry> Cards => cards;

        public BattleEnergyRules CreateEnergyRules()
        {
            int clampedStart = Mathf.Clamp(startingEnergy, 0, maxEnergy);
            return new BattleEnergyRules(
                clampedStart,
                maxEnergy,
                turnStartEnergy,
                combatGain,
                killBonusGain);
        }

        public BattleCardRules CreateCardRules()
        {
            return new BattleCardRules(
                openingHandSize,
                turnStartDrawCount,
                maxHandSize,
                discardHandAtTurnEnd);
        }

        public List<CardProfile> CreateDeckProfiles()
        {
            var profiles = new List<CardProfile>();
            if (cards == null)
            {
                return profiles;
            }

            foreach (DeckCardEntry entry in cards)
            {
                if (entry == null || entry.Card == null)
                {
                    continue;
                }

                int copies = Mathf.Max(1, entry.Count);
                CardProfile profile = entry.Card.CreateProfile();
                for (int i = 0; i < copies; i++)
                {
                    profiles.Add(profile);
                }
            }

            return profiles;
        }

        public BattleEnergyState CreateEnergyState()
        {
            return new BattleEnergyState(CreateEnergyRules());
        }

        public BattleCardController CreateCardController()
        {
            return new BattleCardController(
                CreateCardRules(),
                CreateDeckProfiles());
        }

        public CardDefinition FindCardDefinition(string cardId)
        {
            if (string.IsNullOrWhiteSpace(cardId) || cards == null)
            {
                return null;
            }

            foreach (DeckCardEntry entry in cards)
            {
                if (entry?.Card != null &&
                    entry.Card.CardId == cardId)
                {
                    return entry.Card;
                }
            }

            return null;
        }

        private void OnValidate()
        {
            if (startingEnergy > maxEnergy)
            {
                Debug.LogWarning(
                    $"{name}: startingEnergy ({startingEnergy}) exceeds maxEnergy ({maxEnergy}).",
                    this);
            }

            if (cards == null)
            {
                return;
            }

            for (int i = 0; i < cards.Count; i++)
            {
                DeckCardEntry entry = cards[i];
                if (entry == null || entry.Card == null)
                {
                    Debug.LogWarning(
                        $"{name}: cards[{i}] has no CardDefinition assigned.",
                        this);
                    continue;
                }

                if (entry.Count < 1)
                {
                    Debug.LogWarning(
                        $"{name}: cards[{i}] ({entry.Card.name}) count must be at least 1.",
                        this);
                }
            }
        }
    }
}
