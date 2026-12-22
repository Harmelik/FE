using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace FE.Core
{
    public enum CardColor
    {
        Neutral,
        Red,
        Blue,
        Green,
        Purple,
        Yellow
    }

    public enum CardRole
    {
        Normal,
        Signature,
        Weakness,
        AllySynergy
    }

    [Flags]
    public enum CardTags
    {
        None = 0,
        Trap = 1 << 0,
        Projectile = 1 << 1,
        AoE = 1 << 2,
        Heal = 1 << 3,
        Buff = 1 << 4,
        Debuff = 1 << 5,
        Terrain = 1 << 6,
        Revelation = 1 << 7
    }

    public enum CasterWeaponRequirement
    {
        Any,
        Bow,
        Tome,
        Melee,
        Physical,
        Sword,
        Lance,
        Axe,
        Crossbow,
        Shielded
    }

    public readonly struct ColorXpAllowance
    {
        public CardColor Color { get; }
        public int MaxXpLevel { get; }

        public ColorXpAllowance(CardColor color, int maxXpLevel)
        {
            if (maxXpLevel < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxXpLevel),
                    maxXpLevel,
                    "Max XP level cannot be negative.");
            }

            Color = color;
            MaxXpLevel = maxXpLevel;
        }
    }

    public sealed class CommanderProfile
    {
        private readonly ReadOnlyCollection<ColorXpAllowance> allowancesView;

        public string CommanderId { get; }
        public string DisplayName { get; }
        public IReadOnlyList<ColorXpAllowance> Allowances => allowancesView;
        public int CustomCardCount { get; }
        public int XpBudget { get; }
        public CardProfile SignatureCard { get; }
        public CardProfile WeaknessCard { get; }
        public IBattleRuleModifier PassiveRule { get; }

        public CommanderProfile(
            string commanderId,
            string displayName,
            IList<ColorXpAllowance> allowances,
            int customCardCount,
            int xpBudget,
            CardProfile signatureCard,
            CardProfile weaknessCard,
            IBattleRuleModifier passiveRule = null)
        {
            if (string.IsNullOrWhiteSpace(commanderId))
            {
                throw new ArgumentException("Commander ID cannot be empty.", nameof(commanderId));
            }

            if (string.IsNullOrWhiteSpace(displayName))
            {
                throw new ArgumentException("Commander display name cannot be empty.", nameof(displayName));
            }

            if (customCardCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(customCardCount));
            }

            if (xpBudget < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(xpBudget));
            }

            CommanderId = commanderId;
            DisplayName = displayName;
            allowancesView = new ReadOnlyCollection<ColorXpAllowance>(
                allowances ?? Array.Empty<ColorXpAllowance>());
            CustomCardCount = customCardCount;
            XpBudget = xpBudget;
            SignatureCard = signatureCard ?? throw new ArgumentNullException(nameof(signatureCard));
            WeaknessCard = weaknessCard ?? throw new ArgumentNullException(nameof(weaknessCard));
            PassiveRule = passiveRule;
        }

        public bool CanIncludeCard(CardProfile card, out string reason)
        {
            reason = string.Empty;
            if (card == null)
            {
                reason = "Card profile is null.";
                return false;
            }

            if (card.Color == CardColor.Neutral)
            {
                return true;
            }

            for (int i = 0; i < allowancesView.Count; i++)
            {
                if (allowancesView[i].Color == card.Color)
                {
                    if (card.XpLevel > allowancesView[i].MaxXpLevel)
                    {
                        reason =
                            $"{DisplayName} cannot include {card.DisplayName} " +
                            $"(Lv.{card.XpLevel} exceeds {card.Color} max Lv.{allowancesView[i].MaxXpLevel}).";
                        return false;
                    }

                    return true;
                }
            }

            reason = $"{DisplayName} does not have access to {card.Color} cards.";
            return false;
        }
    }

    public sealed class DeckValidationResult
    {
        public bool IsValid { get; }
        public int UsedXp { get; }
        public IReadOnlyList<string> Errors { get; }
        public IReadOnlyList<CardProfile> FinalDeck { get; }

        public DeckValidationResult(
            bool isValid,
            int usedXp,
            IList<string> errors,
            IList<CardProfile> finalDeck)
        {
            IsValid = isValid;
            UsedXp = usedXp;
            Errors = new ReadOnlyCollection<string>(errors ?? Array.Empty<string>());
            FinalDeck = new ReadOnlyCollection<CardProfile>(finalDeck ?? Array.Empty<CardProfile>());
        }
    }

    public static class DeckValidationService
    {
        public static DeckValidationResult Validate(
            CommanderProfile commander,
            IReadOnlyList<CardProfile> customCards,
            IReadOnlyList<CardProfile> deployedAllyCards = null)
        {
            var errors = new List<string>();
            if (commander == null)
            {
                errors.Add("Commander profile is required.");
                return new DeckValidationResult(false, 0, errors, Array.Empty<CardProfile>());
            }

            var cards = customCards ?? Array.Empty<CardProfile>();
            if (cards.Count != commander.CustomCardCount)
            {
                errors.Add(
                    $"Custom deck must contain exactly {commander.CustomCardCount} cards " +
                    $"(currently {cards.Count}).");
            }

            int totalXp = 0;
            var copyCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            var finalDeck = new List<CardProfile>(cards.Count + 2 + (deployedAllyCards?.Count ?? 0));

            for (int i = 0; i < cards.Count; i++)
            {
                CardProfile card = cards[i];
                if (card == null)
                {
                    errors.Add($"Card at index {i} is null.");
                    continue;
                }

                if (card.Role != CardRole.Normal)
                {
                    errors.Add(
                        $"{card.DisplayName} has role {card.Role} and cannot be picked as a custom deck slot.");
                }

                if (!commander.CanIncludeCard(card, out string colorError))
                {
                    errors.Add(colorError);
                }

                totalXp += card.XpLevel;

                copyCounts.TryGetValue(card.CardId, out int existingCopies);
                existingCopies++;
                copyCounts[card.CardId] = existingCopies;
                if (card.MaxCopies > 0 && existingCopies > card.MaxCopies)
                {
                    errors.Add(
                        $"{card.DisplayName} exceeds max copy limit ({card.MaxCopies}).");
                }

                finalDeck.Add(card);
            }

            if (totalXp > commander.XpBudget)
            {
                errors.Add(
                    $"Total XP ({totalXp}) exceeds {commander.DisplayName}'s budget ({commander.XpBudget}).");
            }

            finalDeck.Add(commander.SignatureCard);
            finalDeck.Add(commander.WeaknessCard);

            if (deployedAllyCards != null)
            {
                for (int i = 0; i < deployedAllyCards.Count; i++)
                {
                    if (deployedAllyCards[i] != null)
                    {
                        finalDeck.Add(deployedAllyCards[i]);
                    }
                }
            }

            bool isValid = errors.Count == 0;
            return new DeckValidationResult(
                isValid,
                totalXp,
                errors,
                isValid ? finalDeck : Array.Empty<CardProfile>());
        }
    }

    public sealed class BattleLaunchData
    {
        public CommanderProfile Commander { get; }
        public IReadOnlyList<CardProfile> BattleDeck { get; }
        public BattleCardRules CardRules { get; }

        public BattleLaunchData(
            CommanderProfile commander,
            IReadOnlyList<CardProfile> battleDeck,
            BattleCardRules? cardRules = null)
        {
            Commander = commander;
            BattleDeck = battleDeck ?? Array.Empty<CardProfile>();
            CardRules = cardRules ?? BattleCardRules.MoraleDefault;
        }
    }
}
