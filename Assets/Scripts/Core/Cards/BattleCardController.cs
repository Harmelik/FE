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
        private readonly CardInstance[] deferredOpeningWeaknesses;

        public ReadOnlyCollection<CardInstance> DrawPile { get; }
        public ReadOnlyCollection<CardInstance> Hand { get; }
        public ReadOnlyCollection<CardInstance> DiscardPile { get; }
        public ReadOnlyCollection<CardInstance> ExhaustPile { get; }
        public ReadOnlyCollection<CardInstance> DeferredOpeningWeaknesses { get; }
        public int NextInstanceId { get; }
        public bool IsInitialized { get; }
        public bool IsMulliganPending { get; }
        public bool MoraleEarnedThisTurn { get; }
        public int PurpleUnitSkillsPlayedThisTurn { get; }

        internal BattleCardSnapshot(
            CardInstance[] drawPile,
            CardInstance[] hand,
            CardInstance[] discardPile,
            int nextInstanceId,
            bool isInitialized,
            CardInstance[] exhaustPile = null,
            bool moraleEarnedThisTurn = false,
            int purpleUnitSkillsPlayedThisTurn = 0,
            CardInstance[] deferredOpeningWeaknesses = null,
            bool isMulliganPending = false)
        {
            this.drawPile = drawPile ??
                throw new ArgumentNullException(nameof(drawPile));
            this.hand = hand ??
                throw new ArgumentNullException(nameof(hand));
            this.discardPile = discardPile ??
                throw new ArgumentNullException(nameof(discardPile));
            this.exhaustPile = exhaustPile ?? Array.Empty<CardInstance>();
            this.deferredOpeningWeaknesses = deferredOpeningWeaknesses ?? Array.Empty<CardInstance>();
            NextInstanceId = nextInstanceId;
            IsInitialized = isInitialized;
            IsMulliganPending = isMulliganPending;
            MoraleEarnedThisTurn = moraleEarnedThisTurn;
            PurpleUnitSkillsPlayedThisTurn = purpleUnitSkillsPlayedThisTurn;
            DrawPile = Array.AsReadOnly(this.drawPile);
            Hand = Array.AsReadOnly(this.hand);
            DiscardPile = Array.AsReadOnly(this.discardPile);
            ExhaustPile = Array.AsReadOnly(this.exhaustPile);
            DeferredOpeningWeaknesses = Array.AsReadOnly(this.deferredOpeningWeaknesses);
        }
    }

    public enum CardFlowEventKind
    {
        Shuffled,
        DrawnToHand,
        RevealedOnDraw,
        PlayedToDiscard,
        PlayedToExhaust
    }

    public readonly struct CardFlowEvent
    {
        public CardFlowEventKind Kind { get; }
        public CardInstance Card { get; }
        public int Count { get; }
        public bool Exhausted { get; }

        private CardFlowEvent(
            CardFlowEventKind kind,
            CardInstance card,
            int count,
            bool exhausted)
        {
            Kind = kind;
            Card = card;
            Count = count;
            Exhausted = exhausted;
        }

        public static CardFlowEvent Shuffled(int count) =>
            new CardFlowEvent(CardFlowEventKind.Shuffled, null, count, false);

        public static CardFlowEvent DrawnToHand(CardInstance card) =>
            new CardFlowEvent(CardFlowEventKind.DrawnToHand, card, 1, false);

        public static CardFlowEvent RevealedOnDraw(CardInstance card, bool exhausted) =>
            new CardFlowEvent(CardFlowEventKind.RevealedOnDraw, card, 1, exhausted);

        public static CardFlowEvent PlayedToDiscard(CardInstance card) =>
            new CardFlowEvent(CardFlowEventKind.PlayedToDiscard, card, 1, false);

        public static CardFlowEvent PlayedToExhaust(CardInstance card) =>
            new CardFlowEvent(CardFlowEventKind.PlayedToExhaust, card, 1, true);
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
        private readonly List<CardInstance> deferredOpeningWeaknesses = new();
        private readonly List<CardDrawTriggerEvent> openingDrawTriggerEvents = new();
        private readonly List<CardFlowEvent> pendingFlowEvents = new();
        private readonly bool enableOpeningMulligan;
        private readonly ReadOnlyCollection<CardInstance> drawPileView;
        private readonly ReadOnlyCollection<CardInstance> handView;
        private readonly ReadOnlyCollection<CardInstance> discardPileView;
        private readonly ReadOnlyCollection<CardInstance> exhaustPileView;
        private readonly ReadOnlyCollection<CardDrawTriggerEvent> openingDrawTriggerEventsView;
        private readonly ReadOnlyCollection<CardFlowEvent> pendingFlowEventsView;
        private int nextInstanceId = 1;

        public BattleCardRules Rules { get; }
        public IReadOnlyList<CardInstance> DrawPile => drawPileView;
        public IReadOnlyList<CardInstance> Hand => handView;
        public IReadOnlyList<CardInstance> DiscardPile => discardPileView;
        public IReadOnlyList<CardInstance> ExhaustPile => exhaustPileView;
        public IReadOnlyList<CardDrawTriggerEvent> OpeningDrawTriggerEvents => openingDrawTriggerEventsView;
        public IReadOnlyList<CardFlowEvent> PendingFlowEvents => pendingFlowEventsView;
        public bool IsInitialized { get; private set; }
        public bool IsMulliganPending { get; private set; }
        public int DeferredWeaknessCount => deferredOpeningWeaknesses.Count;
        public bool MoraleEarnedThisTurn { get; private set; }
        public int PurpleUnitSkillsPlayedThisTurn { get; private set; }
        public bool HasDeck =>
            drawPile.Count > 0 || hand.Count > 0 || discardPile.Count > 0 || exhaustPile.Count > 0 || deferredOpeningWeaknesses.Count > 0;

        public BattleCardController(
            BattleCardRules rules,
            IEnumerable<CardProfile> initialDeck = null,
            bool enableOpeningMulligan = false)
        {
            Rules = rules;
            this.enableOpeningMulligan = enableOpeningMulligan;
            drawPileView = new ReadOnlyCollection<CardInstance>(drawPile);
            handView = new ReadOnlyCollection<CardInstance>(hand);
            discardPileView = new ReadOnlyCollection<CardInstance>(discardPile);
            exhaustPileView = new ReadOnlyCollection<CardInstance>(exhaustPile);
            openingDrawTriggerEventsView = new ReadOnlyCollection<CardDrawTriggerEvent>(openingDrawTriggerEvents);
            pendingFlowEventsView = new ReadOnlyCollection<CardFlowEvent>(pendingFlowEvents);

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

            if (enableOpeningMulligan)
            {
                deferredOpeningWeaknesses.Clear();
                for (int i = drawPile.Count - 1; i >= 0; i--)
                {
                    if (drawPile[i].Profile != null && drawPile[i].Profile.Role == CardRole.Weakness)
                    {
                        deferredOpeningWeaknesses.Add(drawPile[i]);
                        drawPile.RemoveAt(i);
                    }
                }
            }

            Shuffle(drawPile, random);
            openingDrawTriggerEvents.Clear();
            IList<CardDrawTriggerEvent> targetEvents = triggerEvents ?? openingDrawTriggerEvents;
            Draw(Rules.OpeningHandSize, random, context, targetEvents);

            if (enableOpeningMulligan && (hand.Count > 0 || deferredOpeningWeaknesses.Count > 0))
            {
                IsMulliganPending = true;
            }
        }

        /// <summary>
        /// Completes the one-time opening mulligan:
        /// 1. Returns selected hand cards back into the weakness-free draw pile, shuffles, and draws replacements.
        /// 2. Shuffles all deferred weakness cards into the draw pile so the opening hand is guaranteed weakness-free.
        /// </summary>
        public int ApplyOpeningMulligan(IReadOnlyCollection<CardInstanceId> replaceCardIds, IBattleRandom random)
        {
            if (!IsMulliganPending)
            {
                return 0;
            }

            if (random == null)
            {
                throw new ArgumentNullException(nameof(random));
            }

            pendingFlowEvents.Clear();
            var returnedCards = new List<CardInstance>();
            if (replaceCardIds != null && replaceCardIds.Count > 0)
            {
                var replaceSet = replaceCardIds as HashSet<CardInstanceId> ?? new HashSet<CardInstanceId>(replaceCardIds);
                for (int i = hand.Count - 1; i >= 0; i--)
                {
                    if (replaceSet.Contains(hand[i].InstanceId))
                    {
                        returnedCards.Add(hand[i]);
                        hand.RemoveAt(i);
                    }
                }

                if (returnedCards.Count > 0)
                {
                    int firstDraw = Math.Min(returnedCards.Count, drawPile.Count);
                    if (firstDraw > 0)
                    {
                        Draw(firstDraw, random, null, null);
                    }

                    drawPile.AddRange(returnedCards);
                    int remainingDraw = returnedCards.Count - firstDraw;
                    if (remainingDraw > 0)
                    {
                        Shuffle(drawPile, random);
                        Draw(remainingDraw, random, null, null);
                    }
                }
            }

            if (deferredOpeningWeaknesses.Count > 0)
            {
                drawPile.AddRange(deferredOpeningWeaknesses);
                deferredOpeningWeaknesses.Clear();
            }

            if (returnedCards.Count > 0 || drawPile.Count > 1)
            {
                Shuffle(drawPile, random);
            }

            IsMulliganPending = false;
            return returnedCards.Count;
        }

        public List<CardFlowEvent> DrainFlowEvents()
        {
            var drained = new List<CardFlowEvent>(pendingFlowEvents);
            pendingFlowEvents.Clear();
            return drained;
        }

        public void NotifyMoraleEarned()
        {
            MoraleEarnedThisTurn = true;
        }

        internal void RecordCardPlayed(CardProfile profile)
        {
            if (profile != null &&
                profile.Color == CardColor.Purple &&
                profile.CastMode == CardCastMode.UnitSkill)
            {
                PurpleUnitSkillsPlayedThisTurn++;
            }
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
                    pendingFlowEvents.Add(CardFlowEvent.Shuffled(drawPile.Count));
                }

                CardInstance nextCard = drawPile[0];
                drawPile.RemoveAt(0);
                hand.Add(nextCard);
                drawn++;

                if (nextCard.Profile.TriggerOnDraw && context?.Rules != null)
                {
                    context.Rules.ProcessDrawnCard(context, nextCard, triggerEvents);
                    pendingFlowEvents.Add(
                        CardFlowEvent.RevealedOnDraw(
                            nextCard,
                            nextCard.Profile.ExhaustsOnPlay));
                }
                else
                {
                    pendingFlowEvents.Add(CardFlowEvent.DrawnToHand(nextCard));
                    if (context?.Rules != null)
                    {
                        context.Rules.ProcessDrawnCard(context, nextCard, triggerEvents);
                    }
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
            out CardInstance card,
            bool recordFlowEvent = true)
        {
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i].InstanceId == instanceId)
                {
                    card = hand[i];
                    hand.RemoveAt(i);
                    discardPile.Add(card);
                    if (recordFlowEvent)
                    {
                        pendingFlowEvents.Add(CardFlowEvent.PlayedToDiscard(card));
                    }

                    return true;
                }
            }

            card = null;
            return false;
        }

        internal bool MoveFromHandToExhaust(
            CardInstanceId instanceId,
            out CardInstance card,
            bool recordFlowEvent = true)
        {
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i].InstanceId == instanceId)
                {
                    card = hand[i];
                    hand.RemoveAt(i);
                    exhaustPile.Add(card);
                    if (recordFlowEvent)
                    {
                        pendingFlowEvents.Add(CardFlowEvent.PlayedToExhaust(card));
                    }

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
                PurpleUnitSkillsPlayedThisTurn = 0;
                return 0;
            }

            int totalDraw = Rules.TurnStartDrawCount +
                            (MoraleEarnedThisTurn ? Rules.MoraleBonusDrawCount : 0);
            MoraleEarnedThisTurn = false;
            PurpleUnitSkillsPlayedThisTurn = 0;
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

        internal bool CanAddRewardCards(long count) =>
            count == 0 || (nextInstanceId > 0 && nextInstanceId + count <= int.MaxValue);

        public CardInstance AddRewardToHand(CardProfile profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            var card = new CardInstance(new CardInstanceId(nextInstanceId++), profile);
            hand.Add(card);
            pendingFlowEvents.Add(CardFlowEvent.DrawnToHand(card));
            return card;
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
                MoraleEarnedThisTurn,
                PurpleUnitSkillsPlayedThisTurn,
                deferredOpeningWeaknesses.ToArray(),
                IsMulliganPending);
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
            deferredOpeningWeaknesses.Clear();
            deferredOpeningWeaknesses.AddRange(snapshot.DeferredOpeningWeaknesses);
            nextInstanceId = snapshot.NextInstanceId;
            IsInitialized = snapshot.IsInitialized;
            IsMulliganPending = snapshot.IsMulliganPending;
            MoraleEarnedThisTurn = snapshot.MoraleEarnedThisTurn;
            PurpleUnitSkillsPlayedThisTurn = snapshot.PurpleUnitSkillsPlayedThisTurn;
            pendingFlowEvents.Clear();
            openingDrawTriggerEvents.Clear();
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
