using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using FE.Core.Config;

namespace FE.Core
{
    public enum DeckValidationIssueKind
    {
        ConfigNotLoaded,
        MissingCommander,
        CommanderNotDeployed,
        DeckSizeMismatch,
        CardNotFound,
        CardNotImplemented,
        CardNotSelectableRole,
        ColorNotAllowed,
        XpLevelExceedsAllowance,
        CharacterSignatureNotDeployed,
        CopyLimitExceeded,
        UpgradeGroupDuplicate,
        XpBudgetExceeded
    }

    public sealed class DeckValidationIssue
    {
        public DeckValidationIssueKind Kind { get; }
        public int CardId { get; }
        public int UpgradeGroup { get; }
        public string Message { get; }
        public string ShortBadge { get; }

        public DeckValidationIssue(
            DeckValidationIssueKind kind,
            string message,
            string shortBadge,
            int cardId = 0,
            int upgradeGroup = 0)
        {
            Kind = kind;
            Message = message ?? string.Empty;
            ShortBadge = shortBadge ?? string.Empty;
            CardId = cardId;
            UpgradeGroup = upgradeGroup;
        }
    }

    public sealed class CardUpgradeVariantState
    {
        public CardConfig Card { get; }
        public bool IsAllowedByCommander { get; }
        public bool IsRuntimeSupported { get; }
        public string LockReason { get; }

        public CardUpgradeVariantState(
            CardConfig card,
            bool isAllowedByCommander,
            bool isRuntimeSupported,
            string lockReason = "")
        {
            Card = card ?? throw new ArgumentNullException(nameof(card));
            IsAllowedByCommander = isAllowedByCommander;
            IsRuntimeSupported = isRuntimeSupported;
            LockReason = lockReason ?? string.Empty;
        }
    }

    public sealed class CardUpgradeFamily
    {
        public int UpgradeGroup { get; }
        public CardColorCfg Color { get; }
        public CardRoleCfg Role { get; }
        public int OwnerCharacterId { get; }
        public string OwnerCharacterName { get; }
        public IReadOnlyList<CardUpgradeVariantState> Variants { get; }

        public CardUpgradeFamily(
            int upgradeGroup,
            CardColorCfg color,
            CardRoleCfg role,
            int ownerCharacterId,
            string ownerCharacterName,
            IList<CardUpgradeVariantState> variants)
        {
            UpgradeGroup = upgradeGroup;
            Color = color;
            Role = role;
            OwnerCharacterId = ownerCharacterId;
            OwnerCharacterName = ownerCharacterName ?? string.Empty;
            Variants = new ReadOnlyCollection<CardUpgradeVariantState>(
                variants ?? Array.Empty<CardUpgradeVariantState>());
        }
    }

    public sealed class LubanDeckValidationResult
    {
        public bool IsValid { get; }
        public int RequiredCustomCount { get; }
        public int CurrentCustomCount { get; }
        public int TotalDeckCount { get; }
        public int UsedXp { get; }
        public int CampaignXpCap { get; }
        public IReadOnlyList<int> MandatoryCardIds { get; }
        public IReadOnlyList<int> FinalDeckCardIds { get; }
        public IReadOnlyList<DeckValidationIssue> Issues { get; }
        public IReadOnlyDictionary<int, List<DeckValidationIssue>> IssuesByCardId { get; }

        public LubanDeckValidationResult(
            bool isValid,
            int requiredCustomCount,
            int currentCustomCount,
            int totalDeckCount,
            int usedXp,
            int campaignXpCap,
            IList<int> mandatoryCardIds,
            IList<int> finalDeckCardIds,
            IList<DeckValidationIssue> issues,
            Dictionary<int, List<DeckValidationIssue>> issuesByCardId)
        {
            IsValid = isValid;
            RequiredCustomCount = requiredCustomCount;
            CurrentCustomCount = currentCustomCount;
            TotalDeckCount = totalDeckCount;
            UsedXp = usedXp;
            CampaignXpCap = campaignXpCap;
            MandatoryCardIds = new ReadOnlyCollection<int>(mandatoryCardIds ?? Array.Empty<int>());
            FinalDeckCardIds = new ReadOnlyCollection<int>(finalDeckCardIds ?? Array.Empty<int>());
            Issues = new ReadOnlyCollection<DeckValidationIssue>(issues ?? Array.Empty<DeckValidationIssue>());
            IssuesByCardId = new ReadOnlyDictionary<int, List<DeckValidationIssue>>(
                issuesByCardId ?? new Dictionary<int, List<DeckValidationIssue>>());
        }
    }

    public sealed class DeckChangeDiff
    {
        public int SlotDelta { get; }
        public IReadOnlyList<int> InvalidCardIds { get; }
        public IReadOnlyList<int> NewlyUnlockedSignatureCardIds { get; }
        public LubanDeckValidationResult Validation { get; }

        public DeckChangeDiff(
            int slotDelta,
            IList<int> invalidCardIds,
            IList<int> newlyUnlockedSignatureCardIds,
            LubanDeckValidationResult validation)
        {
            SlotDelta = slotDelta;
            InvalidCardIds = new ReadOnlyCollection<int>(invalidCardIds ?? Array.Empty<int>());
            NewlyUnlockedSignatureCardIds = new ReadOnlyCollection<int>(
                newlyUnlockedSignatureCardIds ?? Array.Empty<int>());
            Validation = validation;
        }
    }

    /// <summary>
    /// Stores per-commander custom deck presets across chapters and prep edits.
    /// </summary>
    public sealed class CommanderDeckPresetStore
    {
        private readonly Dictionary<int, List<int>> presets = new Dictionary<int, List<int>>();

        public bool HasPreset(int commanderId)
        {
            return presets.ContainsKey(commanderId);
        }

        public List<int> GetPreset(int commanderId)
        {
            if (presets.TryGetValue(commanderId, out List<int> saved) && saved != null)
            {
                return new List<int>(saved);
            }

            return new List<int>();
        }

        public void SavePreset(int commanderId, IReadOnlyList<int> customCardIds)
        {
            if (commanderId <= 0)
            {
                return;
            }

            if (customCardIds == null)
            {
                presets[commanderId] = new List<int>();
                return;
            }

            presets[commanderId] = new List<int>(customCardIds);
        }

        /// <summary>
        /// Removes illegal, missing, unimplemented, duplicate, or over-limit cards without touching valid selections.
        /// Trims trailing entries if the deck exceeds the required custom count.
        /// </summary>
        public List<int> StripInvalidCards(
            int commanderId,
            IReadOnlyCollection<int> deployedCharacterIds,
            int campaignXpCap,
            IReadOnlyList<int> currentCustomCardIds,
            bool allowUnimplementedConstructs = false,
            IReadOnlyCollection<int> unlockedCardIds = null)
        {
            var cleaned = new List<int>();
            if (currentCustomCardIds == null || currentCustomCardIds.Count == 0 || !FE.Core.Config.Config.IsLoaded)
            {
                return cleaned;
            }

            if (!FE.Core.Config.Config.Commander.TryGet(commanderId, out CommanderConfig commander))
            {
                return cleaned;
            }

            var deployedSet = deployedCharacterIds != null
                ? new HashSet<int>(deployedCharacterIds)
                : new HashSet<int>();
            Dictionary<int, int> signatureOwners = LubanDeckbuilderService.BuildSignatureOwnerLookup();
            int requiredCount = LubanDeckbuilderService.GetRequiredCustomCount(deployedSet.Count);

            var cardCounts = new Dictionary<int, int>();
            var groupCounts = new Dictionary<int, int>();

            for (int i = 0; i < currentCustomCardIds.Count; i++)
            {
                if (cleaned.Count >= requiredCount)
                {
                    break;
                }

                int cardId = currentCustomCardIds[i];
                if (!FE.Core.Config.Config.Card.TryGet(cardId, out CardConfig card))
                {
                    continue;
                }

                if (!LubanDeckbuilderService.IsCardUnlocked(card, unlockedCardIds) ||
                    (!allowUnimplementedConstructs && !LubanDeckbuilderService.IsCardRuntimeSupported(card)))
                {
                    continue;
                }

                if (card.Role != CardRoleCfg.Basic &&
                    card.Role != CardRoleCfg.Normal &&
                    card.Role != CardRoleCfg.CharacterSignature)
                {
                    continue;
                }

                if (card.Role == CardRoleCfg.CharacterSignature)
                {
                    if (!signatureOwners.TryGetValue(card.Id, out int ownerId) || !deployedSet.Contains(ownerId))
                    {
                        continue;
                    }
                }
                else
                {
                    int maxXp = LubanDeckbuilderService.GetCommanderMaxXpForColor(commander, card.Color);
                    if (maxXp < 0 || card.XpLevel > maxXp)
                    {
                        continue;
                    }
                }

                int maxCopies = LubanDeckbuilderService.GetCardMaxCopies(card);
                cardCounts.TryGetValue(card.Id, out int existingCopies);
                if (existingCopies + 1 > maxCopies)
                {
                    continue;
                }

                int groupKey = LubanDeckbuilderService.GetEffectiveUpgradeGroup(card);
                if (card.Role != CardRoleCfg.Basic)
                {
                    groupCounts.TryGetValue(groupKey, out int existingGroupCopies);
                    if (existingGroupCopies + 1 > maxCopies)
                    {
                        continue;
                    }

                    groupCounts[groupKey] = existingGroupCopies + 1;
                }

                cardCounts[card.Id] = existingCopies + 1;
                cleaned.Add(card.Id);
            }

            // If still over XP cap, keep dropping the highest-XP cards from the end until within budget.
            int usedXp = 0;
            for (int i = 0; i < cleaned.Count; i++)
            {
                usedXp += FE.Core.Config.Config.Card.TryGet(cleaned[i], out CardConfig card) ? card.XpLevel : 0;
            }

            while (usedXp > campaignXpCap && cleaned.Count > 0)
            {
                int dropIdx = -1;
                int highestXp = 0;
                for (int i = cleaned.Count - 1; i >= 0; i--)
                {
                    int xp = FE.Core.Config.Config.Card.TryGet(cleaned[i], out CardConfig card) ? card.XpLevel : 0;
                    if (xp > highestXp)
                    {
                        highestXp = xp;
                        dropIdx = i;
                    }
                }

                if (dropIdx < 0)
                {
                    break;
                }

                cleaned.RemoveAt(dropIdx);
                usedXp -= highestXp;
            }

            return cleaned;
        }

        /// <summary>
        /// Adds a card to the custom deck, or replaces an existing non-basic card in the same upgradeGroup in place.
        /// </summary>
        public bool TryAddOrUpgradeVariant(
            IReadOnlyList<int> currentCustomCardIds,
            int targetCardId,
            out List<int> nextCustomCardIds,
            out bool replacedExistingVariant)
        {
            replacedExistingVariant = false;
            nextCustomCardIds = currentCustomCardIds != null
                ? new List<int>(currentCustomCardIds)
                : new List<int>();

            if (!FE.Core.Config.Config.IsLoaded)
            {
                return false;
            }

            if (!FE.Core.Config.Config.Card.TryGet(targetCardId, out CardConfig target))
            {
                return false;
            }

            if (target.Role != CardRoleCfg.Basic &&
                target.Role != CardRoleCfg.Normal &&
                target.Role != CardRoleCfg.CharacterSignature)
            {
                return false;
            }

            int targetGroup = LubanDeckbuilderService.GetEffectiveUpgradeGroup(target);
            int maxCopies = LubanDeckbuilderService.GetCardMaxCopies(target);

            if (target.Role != CardRoleCfg.Basic)
            {
                for (int i = 0; i < nextCustomCardIds.Count; i++)
                {
                    if (!FE.Core.Config.Config.Card.TryGet(nextCustomCardIds[i], out CardConfig existing))
                    {
                        continue;
                    }

                    if (LubanDeckbuilderService.GetEffectiveUpgradeGroup(existing) == targetGroup)
                    {
                        if (existing.Id == target.Id)
                        {
                            // Already in deck at the exact same level.
                            return false;
                        }

                        nextCustomCardIds[i] = target.Id;
                        replacedExistingVariant = true;
                        return true;
                    }
                }
            }

            int sameIdCount = 0;
            for (int i = 0; i < nextCustomCardIds.Count; i++)
            {
                if (nextCustomCardIds[i] == target.Id)
                {
                    sameIdCount++;
                }
            }

            if (sameIdCount >= maxCopies)
            {
                return false;
            }

            nextCustomCardIds.Add(target.Id);
            return true;
        }
    }
}
