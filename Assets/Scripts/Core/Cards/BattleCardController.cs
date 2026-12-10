using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace FE.Core
{
    public readonly struct BattleCardRules
    {
        public static BattleCardRules Default =>
            new BattleCardRules(
                openingHandSize: 4,
                turnStartDrawCount: 2,
                maxHandSize: 6,
                discardHandAtTurnEnd: false);

        public static BattleCardRules MoraleDefault =>
            new BattleCardRules(
                openingHandSize: 4,
                turnStartDrawCount: 1,
                maxHandSize: 6,
                discardHandAtTurnEnd: false,
                moraleBonusDrawCount: 1);

        public int OpeningHandSize { get; }
        public int TurnStartDrawCount { get; }
        public int MaxHandSize { get; }
        public bool DiscardHandAtTurnEnd { get; }
        public int MoraleBonusDrawCount { get; }

        public BattleCardRules(
            int openingHandSize,
            int turnStartDrawCount,
            int maxHandSize,
            bool discardHandAtTurnEnd,
            int moraleBonusDrawCount = 0)
        {
            if (openingHandSize < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(openingHandSize),
                    openingHandSize,
                    "Opening hand size cannot be negative.");
            }

            if (turnStartDrawCount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(turnStartDrawCount),
                    turnStartDrawCount,
                    "Turn start draw count cannot be negative.");
            }

            if (maxHandSize < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxHandSize),
                    maxHandSize,
                    "Max hand size cannot be negative.");
            }

            if (moraleBonusDrawCount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(moraleBonusDrawCount),
                    moraleBonusDrawCount,
                    "Morale bonus draw count cannot be negative.");
            }

            OpeningHandSize = openingHandSize;
            TurnStartDrawCount = turnStartDrawCount;
            MaxHandSize = maxHandSize;
            DiscardHandAtTurnEnd = discardHandAtTurnEnd;
            MoraleBonusDrawCount = moraleBonusDrawCount;
        }
    }

    public sealed class BattleCardSnapshot
    {
        private readonly CardInstance[] drawPile;
        private readonly CardInstance[] hand;
        private readonly CardInstance[] discardPile;
        private readonly CardInstance[] exhaustPile;

        public ReadOnlyCollection<CardInstance> DrawPile { get; }
        public ReadOnlyCollection<CardInstance> Hand { get; }
        public ReadOnlyCollection<CardInstance> DiscardPile { get; }
        public ReadOnlyCollection<CardInstance> ExhaustPile { get; }
        public int NextInstanceId { get; }
        public bool IsInitialized { get; }
        public bool MoraleEarnedThisTurn { get; }

        internal BattleCardSnapshot(
            CardInstance[] drawPile,
            CardInstance[] hand,
            CardInstance[] discardPile,
            int nextInstanceId,
            bool isInitialized,
            CardInstance[] exhaustPile = null,
            bool moraleEarnedThisTurn = false)
        {
            this.drawPile = drawPile ??
                throw new ArgumentNullException(nameof(drawPile));
            this.hand = hand ??
                throw new ArgumentNullException(nameof(hand));
            this.discardPile = discardPile ??
                throw new ArgumentNullException(nameof(discardPile));
            this.exhaustPile = exhaustPile ?? Array.Empty<CardInstance>();
            NextInstanceId = nextInstanceId;
            IsInitialized = isInitialized;
            MoraleEarnedThisTurn = moraleEarnedThisTurn;
            DrawPile = Array.AsReadOnly(this.drawPile);
            Hand = Array.AsReadOnly(this.hand);
            DiscardPile = Array.AsReadOnly(this.discardPile);
            ExhaustPile = Array.AsReadOnly(this.exhaustPile);
        }
    }

    /// <summary>
    /// Manages draw pile, hand, discard pile, exhaust pile, morale draw bonus, deterministic reshuffles, and snapshots.
    /// </summary>
    public sealed class BattleCardController
    {
        private readonly List<CardInstance> drawPile = new();
        private readonly List<CardInstance> hand = new();
        private readonly List<CardInstance> discardPile = new();
        private readonly List<CardInstance> exhaustPile = new();
        private readonly ReadOnlyCollection<CardInstance> drawPileView;
        private readonly ReadOnlyCollection<CardInstance> handView;
        private readonly ReadOnlyCollection<CardInstance> discardPileView;
        private readonly ReadOnlyCollection<CardInstance> exhaustPileView;
        private int nextInstanceId = 1;

        public BattleCardRules Rules { get; }
        public IReadOnlyList<CardInstance> DrawPile => drawPileView;
        public IReadOnlyList<CardInstance> Hand => handView;
        public IReadOnlyList<CardInstance> DiscardPile => discardPileView;
        public IReadOnlyList<CardInstance> ExhaustPile => exhaustPileView;
        public bool IsInitialized { get; private set; }
        public bool MoraleEarnedThisTurn { get; private set; }
        public bool HasDeck =>
            drawPile.Count > 0 || hand.Count > 0 || discardPile.Count > 0 || exhaustPile.Count > 0;

        public BattleCardController(
            BattleCardRules rules,
            IEnumerable<CardProfile> initialDeck = null)
        {
            Rules = rules;
            drawPileView = new ReadOnlyCollection<CardInstance>(drawPile);
            handView = new ReadOnlyCollection<CardInstance>(hand);
            discardPileView = new ReadOnlyCollection<CardInstance>(discardPile);
            exhaustPileView = new ReadOnlyCollection<CardInstance>(exhaustPile);

            if (initialDeck == null)
            {
                return;
            }

            foreach (CardProfile profile in initialDeck)
            {
                if (profile == null)
                {
                    throw new ArgumentException(
                        "Initial deck cannot contain null card profiles.",
                        nameof(initialDeck));
                }

                drawPile.Add(new CardInstance(
                    new CardInstanceId(nextInstanceId++),
                    profile));
            }
        }

        public BattleCardController(IEnumerable<CardProfile> initialDeck = null)
            : this(BattleCardRules.Default, initialDeck)
        {
        }

        public void InitializeForBattle(
            IBattleRandom random,
            BattleContext context = null,
            IList<CardDrawTriggerEvent> triggerEvents = null)
        {
            if (IsInitialized)
            {
                return;
            }

            IsInitialized = true;
            if (!HasDeck)
            {
                return;
            }

            if (random == null)
            {
                throw new ArgumentNullException(nameof(random));
            }

            Shuffle(drawPile, random);
            Draw(Rules.OpeningHandSize, random, context, triggerEvents);
        }

        public void NotifyMoraleEarned()
        {
            MoraleEarnedThisTurn = true;
        }

        public int Draw(int count, IBattleRandom random)
        {
            return Draw(count, random, null, null);
        }

        public int Draw(
            int count,
            IBattleRandom random,
            BattleContext context,
            IList<CardDrawTriggerEvent> triggerEvents = null)
        {
            if (count < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(count),
                    count,
                    "Draw count cannot be negative.");
            }

            if (count == 0 || !HasDeck)
            {
                return 0;
            }

            int drawn = 0;
            while (drawn < count && hand.Count < Rules.MaxHandSize)
            {
                if (drawPile.Count == 0)
                {
                    if (discardPile.Count == 0)
                    {
                        break;
                    }

                    if (random == null)
                    {
                        throw new ArgumentNullException(
                            nameof(random),
                            "Random source is required to reshuffle discard pile.");
                    }

                    drawPile.AddRange(discardPile);
                    discardPile.Clear();
                    Shuffle(drawPile, random);
                }

                CardInstance nextCard = drawPile[0];
                drawPile.RemoveAt(0);
                hand.Add(nextCard);
                drawn++;

                if (context?.Rules != null)
                {
                    context.Rules.ProcessDrawnCard(context, nextCard, triggerEvents);
                }
            }

            return drawn;
        }

        public bool TryGetHandCard(
            CardInstanceId instanceId,
            out CardInstance card)
        {
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i].InstanceId == instanceId)
                {
                    card = hand[i];
                    return true;
                }
            }

            card = null;
            return false;
        }

        public bool TryDiscardFromHand(
            CardInstanceId instanceId,
            out CardInstance card)
        {
            if (TryGetHandCard(instanceId, out card) &&
                card.Profile.Role == CardRole.Weakness)
            {
                card = null;
                return false;
            }

            return MoveFromHandToDiscard(instanceId, out card);
        }

        internal bool MoveFromHandToDiscard(
            CardInstanceId instanceId,
            out CardInstance card)
        {
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i].InstanceId == instanceId)
                {
                    card = hand[i];
                    hand.RemoveAt(i);
                    discardPile.Add(card);
                    return true;
                }
            }

            card = null;
            return false;
        }

        internal bool MoveFromHandToExhaust(
            CardInstanceId instanceId,
            out CardInstance card)
        {
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i].InstanceId == instanceId)
                {
                    card = hand[i];
                    hand.RemoveAt(i);
                    exhaustPile.Add(card);
                    return true;
                }
            }

            card = null;
            return false;
        }

        internal int OnPlayerPhaseStarted(
            IBattleRandom random,
            BattleContext context = null,
            IList<CardDrawTriggerEvent> triggerEvents = null)
        {
            if (!HasDeck)
            {
                MoraleEarnedThisTurn = false;
                return 0;
            }

            int totalDraw = Rules.TurnStartDrawCount +
                            (MoraleEarnedThisTurn ? Rules.MoraleBonusDrawCount : 0);
            MoraleEarnedThisTurn = false;
            return Draw(totalDraw, random, context, triggerEvents);
        }

        internal void OnPlayerPhaseEnded()
        {
            if (!Rules.DiscardHandAtTurnEnd || hand.Count == 0)
            {
                return;
            }

            discardPile.AddRange(hand);
            hand.Clear();
        }

        public BattleCardSnapshot CaptureState()
        {
            return new BattleCardSnapshot(
                drawPile.ToArray(),
                hand.ToArray(),
                discardPile.ToArray(),
                nextInstanceId,
                IsInitialized,
                exhaustPile.ToArray(),
                MoraleEarnedThisTurn);
        }

        internal void RestoreState(BattleCardSnapshot snapshot)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            drawPile.Clear();
            drawPile.AddRange(snapshot.DrawPile);
            hand.Clear();
            hand.AddRange(snapshot.Hand);
            discardPile.Clear();
            discardPile.AddRange(snapshot.DiscardPile);
            exhaustPile.Clear();
            exhaustPile.AddRange(snapshot.ExhaustPile);
            nextInstanceId = snapshot.NextInstanceId;
            IsInitialized = snapshot.IsInitialized;
            MoraleEarnedThisTurn = snapshot.MoraleEarnedThisTurn;
        }

        private static void Shuffle(List<CardInstance> cards, IBattleRandom random)
        {
            for (int i = cards.Count - 1; i > 0; i--)
            {
                int swapIndex = random.NextInt(i + 1);
                if (swapIndex != i)
                {
                    CardInstance temp = cards[i];
                    cards[i] = cards[swapIndex];
                    cards[swapIndex] = temp;
                }
            }
        }
    }
}
