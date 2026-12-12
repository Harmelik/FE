using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace FE.Core
{
    public readonly struct CardDrawTriggerEvent
    {
        public CardInstanceId CardInstanceId { get; }
        public string CardId { get; }
        public string CardName { get; }
        public string Summary { get; }
        public bool AutoDiscarded { get; }

        public CardDrawTriggerEvent(
            CardInstanceId cardInstanceId,
            string cardId,
            string cardName,
            string summary,
            bool autoDiscarded)
        {
            CardInstanceId = cardInstanceId;
            CardId = cardId ?? string.Empty;
            CardName = cardName ?? string.Empty;
            Summary = summary ?? string.Empty;
            AutoDiscarded = autoDiscarded;
        }
    }

    public interface IBattleRuleModifier
    {
        int ModifyCardCost(BattleContext context, CardProfile card, int currentCost);
        int ModifyCardMaxRange(BattleContext context, CardProfile card, int currentMaxRange);
        bool CanPlayCard(BattleContext context, CardProfile card, out string reason);
        void OnCardDrawn(BattleContext context, CardInstance card, IList<CardDrawTriggerEvent> events);
    }

    public abstract class BattleRuleModifierBase : IBattleRuleModifier
    {
        public virtual int ModifyCardCost(BattleContext context, CardProfile card, int currentCost) =>
            currentCost;

        public virtual int ModifyCardMaxRange(BattleContext context, CardProfile card, int currentMaxRange) =>
            currentMaxRange;

        public virtual bool CanPlayCard(BattleContext context, CardProfile card, out string reason)
        {
            reason = string.Empty;
            return true;
        }

        public virtual void OnCardDrawn(
            BattleContext context,
            CardInstance card,
            IList<CardDrawTriggerEvent> events)
        {
        }
    }

    /// <summary>
    /// Extensible rule pipeline mediating commander passives, weaknesses, and future character traits.
    /// </summary>
    public sealed class BattleRulePipeline
    {
        private readonly List<IBattleRuleModifier> modifiers = new();
        private readonly ReadOnlyCollection<IBattleRuleModifier> modifiersView;

        public IReadOnlyList<IBattleRuleModifier> Modifiers => modifiersView;

        public BattleRulePipeline()
        {
            modifiersView = new ReadOnlyCollection<IBattleRuleModifier>(modifiers);
        }

        public void Register(IBattleRuleModifier modifier)
        {
            if (modifier != null && !modifiers.Contains(modifier))
            {
                modifiers.Add(modifier);
            }
        }

        public bool Unregister(IBattleRuleModifier modifier)
        {
            return modifier != null && modifiers.Remove(modifier);
        }

        public int GetEffectiveEnergyCost(BattleContext context, CardProfile card)
        {
            if (card == null)
            {
                return 0;
            }

            int cost = card.EnergyCost;
            for (int i = 0; i < modifiers.Count; i++)
            {
                cost = modifiers[i].ModifyCardCost(context, card, cost);
            }

            return Math.Max(0, cost);
        }

        public int GetEffectiveMaxRange(BattleContext context, CardProfile card)
        {
            if (card == null)
            {
                return 0;
            }

            int maxRange = card.MaxRange;
            for (int i = 0; i < modifiers.Count; i++)
            {
                maxRange = modifiers[i].ModifyCardMaxRange(context, card, maxRange);
            }

            return Math.Max(card.MinRange, maxRange);
        }

        public bool CanPlayCard(BattleContext context, CardProfile card, out string reason)
        {
            reason = string.Empty;
            if (card == null)
            {
                reason = "Card profile is required.";
                return false;
            }

            // Check in-hand weakness locks (e.g., 法力短缺 locks Purple UnitSkills while in hand).
            if (context?.Cards != null)
            {
                IReadOnlyList<CardInstance> hand = context.Cards.Hand;
                for (int i = 0; i < hand.Count; i++)
                {
                    CardProfile handCard = hand[i].Profile;
                    if (!handCard.BlocksHandColor.HasValue ||
                        handCard.BlocksHandColor.Value != card.Color)
                    {
                        continue;
                    }

                    if (!handCard.BlocksHandCastMode.HasValue ||
                        handCard.BlocksHandCastMode.Value == card.CastMode)
                    {
                        reason = $"{handCard.DisplayName} prevents playing {card.DisplayName}.";
                        return false;
                    }
                }
            }

            for (int i = 0; i < modifiers.Count; i++)
            {
                if (!modifiers[i].CanPlayCard(context, card, out reason))
                {
                    return false;
                }
            }

            return true;
        }

        internal void ProcessDrawnCard(
            BattleContext context,
            CardInstance card,
            IList<CardDrawTriggerEvent> events)
        {
            if (context == null || card == null)
            {
                return;
            }

            if (card.Profile.TriggerOnDraw)
            {
                CardEffectResolver.Resolve(context, card, default, energySpent: 0);
                bool moved = card.Profile.ExhaustsOnPlay
                    ? context.Cards.MoveFromHandToExhaust(card.InstanceId, out _, recordFlowEvent: false)
                    : context.Cards.MoveFromHandToDiscard(card.InstanceId, out _, recordFlowEvent: false);

                events?.Add(new CardDrawTriggerEvent(
                    card.InstanceId,
                    card.Profile.CardId,
                    card.Profile.DisplayName,
                    card.Profile.Description,
                    moved));
            }

            for (int i = 0; i < modifiers.Count; i++)
            {
                modifiers[i].OnCardDrawn(context, card, events);
            }
        }
    }
}
