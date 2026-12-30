using System;
using System.Collections.Generic;
using System.Linq;
using FE.Core.Config;

namespace FE.Core
{
    /// <summary>
    /// Pure C# deckbuilding, XP-budget validation, upgrade-family grouping, and diff service driven by Luban configs.
    /// </summary>
    public static class LubanDeckbuilderService
    {
        public static bool IsCardUnlocked(CardConfig card, IReadOnlyCollection<int> unlockedCardIds) =>
            !card.Tags.Contains("CampaignUnlock") || (unlockedCardIds != null && unlockedCardIds.Contains(card.Id));

        public static int GetRequiredCustomCount(int deployedAllyCount)
        {
            int baseSize = FE.Core.Config.Config.IsLoaded && FE.Core.Config.Config.GlobalConst != null
                ? FE.Core.Config.Config.GlobalConst.BaseDeckSize
                : 10;
            return Math.Max(0, baseSize + Math.Max(0, deployedAllyCount));
        }

        public static bool IsCardRuntimeSupported(CardConfig card)
        {
            return card != null && card.CastMode != CardCastModeCfg.FieldConstruct;
        }

        public static int GetEffectiveUpgradeGroup(CardConfig card)
        {
            if (card == null)
            {
                return 0;
            }

            return card.UpgradeGroup > 0 ? card.UpgradeGroup : card.Id;
        }

        public static int GetCardMaxCopies(CardConfig card)
        {
            if (card == null)
            {
                return 0;
            }

            if (card.MaxCopiesOverride > 0)
            {
                return card.MaxCopiesOverride;
            }

            GlobalConst g = FE.Core.Config.Config.IsLoaded ? FE.Core.Config.Config.GlobalConst : null;
            switch (card.Role)
            {
                case CardRoleCfg.Basic:
                    return g != null ? g.BasicCardMaxCopies : 3;
                case CardRoleCfg.CharacterSignature:
                    return g != null ? g.CharSigMaxCopies : 1;
                case CardRoleCfg.Normal:
                    return g != null ? g.NonBasicCardMaxCopies : 1;
                default:
                    return 0;
            }
        }

        /// <summary>
        /// Returns the maximum allowed XP level for the given color under the commander,
        /// or -1 if the commander has no access to that color.
        /// Neutral cards return 0 (allowed for Basic / Lv0 neutral cards).
        /// </summary>
        public static int GetCommanderMaxXpForColor(CommanderConfig commander, CardColorCfg color)
        {
            if (color == CardColorCfg.Neutral)
            {
                return 0;
            }

            if (commander == null || commander.Allowances == null)
            {
                return -1;
            }

            for (int i = 0; i < commander.Allowances.Count; i++)
            {
                if (commander.Allowances[i].Color == color)
                {
                    return commander.Allowances[i].MaxXpLevel;
                }
            }

            return -1;
        }

        public static string GetColorDisplayName(CardColorCfg color)
        {
            switch (color)
            {
                case CardColorCfg.Neutral: return "中立";
                case CardColorCfg.Red: return "红烈锋";
                case CardColorCfg.Blue: return "蓝坚盾";
                case CardColorCfg.Green: return "绿游影";
                case CardColorCfg.Purple: return "紫秘术";
                case CardColorCfg.Yellow: return "黄运筹";
                default: return color.ToString();
            }
        }

        public static Dictionary<int, int> BuildSignatureOwnerLookup()
        {
            var lookup = new Dictionary<int, int>();
            if (!FE.Core.Config.Config.IsLoaded)
            {
                return lookup;
            }

            IReadOnlyList<CharacterConfig> chars = FE.Core.Config.Config.Character.List;
            for (int i = 0; i < chars.Count; i++)
            {
                CharacterConfig ch = chars[i];
                if (ch?.SignatureCardIds == null)
                {
                    continue;
                }

                for (int j = 0; j < ch.SignatureCardIds.Count; j++)
                {
                    int sigId = ch.SignatureCardIds[j];
                    if (sigId > 0 && !lookup.ContainsKey(sigId))
                    {
                        lookup[sigId] = ch.Id;
                    }
                }
            }

            return lookup;
        }

        /// <summary>
        /// Groups selectable cards by upgradeGroup for the given commander and deployed squad.
        /// Variants exceeding the commander's color XP allowance remain included with IsAllowedByCommander=false
        /// so the collection dot-pager can display them as locked dots.
        /// </summary>
        public static List<CardUpgradeFamily> BuildAvailableCardFamilies(
            int commanderId,
            IReadOnlyCollection<int> deployedCharacterIds,
            bool includeUnimplemented = false,
            IReadOnlyCollection<int> unlockedCardIds = null)
        {
            var families = new List<CardUpgradeFamily>();
            if (!FE.Core.Config.Config.IsLoaded)
            {
                return families;
            }

            if (!FE.Core.Config.Config.Commander.TryGet(commanderId, out CommanderConfig commander))
            {
                return families;
            }

            var deployedSet = deployedCharacterIds != null
                ? new HashSet<int>(deployedCharacterIds)
                : new HashSet<int>();
            Dictionary<int, int> signatureOwners = BuildSignatureOwnerLookup();

            var grouped = new Dictionary<int, List<CardUpgradeVariantState>>();
            var groupMeta = new Dictionary<int, (CardColorCfg color, CardRoleCfg role, int ownerId, string ownerName)>();

            IReadOnlyList<CardConfig> allCards = FE.Core.Config.Config.Card.List;
            for (int i = 0; i < allCards.Count; i++)
            {
                CardConfig card = allCards[i];
                if (card == null)
                {
                    continue;
                }

                // Legacy collection views request the entire catalogue. Prep supplies its
                // own campaign pool and enforces it again when editing/validating a deck.
                if (unlockedCardIds != null && !IsCardUnlocked(card, unlockedCardIds)) continue;
                bool isSupported = IsCardRuntimeSupported(card);
                if (!isSupported && !includeUnimplemented)
                {
                    continue;
                }

                bool include = false;
                bool isAllowed = true;
                string lockReason = string.Empty;
                int ownerId = 0;
                string ownerName = string.Empty;

                if (card.Role == CardRoleCfg.Basic)
                {
                    include = true;
                    isAllowed = true;
                }
                else if (card.Role == CardRoleCfg.Normal)
                {
                    int maxXp = GetCommanderMaxXpForColor(commander, card.Color);
                    if (maxXp >= 0)
                    {
                        include = true;
                        if (card.XpLevel > maxXp)
                        {
                            isAllowed = false;
                            lockReason = $"需{GetColorDisplayName(card.Color)} ≥ {card.XpLevel}级";
                        }
                    }
                }
                else if (card.Role == CardRoleCfg.CharacterSignature)
                {
                    if (signatureOwners.TryGetValue(card.Id, out ownerId) && deployedSet.Contains(ownerId))
                    {
                        include = true;
                        isAllowed = true;
                        ownerName = FE.Core.Config.Config.Character.TryGet(ownerId, out CharacterConfig owner)
                            ? owner.Name
                            : string.Empty;
                    }
                }

                if (!include)
                {
                    continue;
                }

                if (!isSupported)
                {
                    isAllowed = false;
                    lockReason = "设施机制暂未实装";
                }

                int groupKey = GetEffectiveUpgradeGroup(card);
                if (!grouped.TryGetValue(groupKey, out List<CardUpgradeVariantState> variants))
                {
                    variants = new List<CardUpgradeVariantState>();
                    grouped[groupKey] = variants;
                    groupMeta[groupKey] = (card.Color, card.Role, ownerId, ownerName);
                }

                variants.Add(new CardUpgradeVariantState(card, isAllowed, isSupported, lockReason));
            }

            foreach (KeyValuePair<int, List<CardUpgradeVariantState>> kv in grouped)
            {
                kv.Value.Sort((a, b) =>
                {
                    int xpCmp = a.Card.XpLevel.CompareTo(b.Card.XpLevel);
                    return xpCmp != 0 ? xpCmp : a.Card.Id.CompareTo(b.Card.Id);
                });

                var meta = groupMeta[kv.Key];
                families.Add(new CardUpgradeFamily(
                    kv.Key,
                    meta.color,
                    meta.role,
                    meta.ownerId,
                    meta.ownerName,
                    kv.Value));
            }

            families.Sort((a, b) =>
            {
                int roleCmp = RoleSortOrder(a.Role).CompareTo(RoleSortOrder(b.Role));
                if (roleCmp != 0)
                {
                    return roleCmp;
                }

                int colorCmp = a.Color.CompareTo(b.Color);
                if (colorCmp != 0)
                {
                    return colorCmp;
                }

                return a.UpgradeGroup.CompareTo(b.UpgradeGroup);
            });

            return families;
        }

        private static int RoleSortOrder(CardRoleCfg role)
        {
            switch (role)
            {
                case CardRoleCfg.CharacterSignature: return 0;
                case CardRoleCfg.Basic: return 1;
                case CardRoleCfg.Normal: return 2;
                default: return 3;
            }
        }

        public static LubanDeckValidationResult ValidateDeck(
            int commanderId,
            IReadOnlyCollection<int> deployedCharacterIds,
            IReadOnlyList<int> customCardIds,
            int campaignXpCap,
            IReadOnlyList<int> extraWeaknessCardIds = null,
            bool allowUnimplementedConstructs = false,
            IReadOnlyCollection<int> unlockedCardIds = null)
        {
            var issues = new List<DeckValidationIssue>();
            var issuesByCardId = new Dictionary<int, List<DeckValidationIssue>>();
            var mandatoryIds = new List<int>();
            var finalDeckIds = new List<int>();

            void AddIssue(DeckValidationIssue issue)
            {
                issues.Add(issue);
                if (issue.CardId > 0)
                {
                    if (!issuesByCardId.TryGetValue(issue.CardId, out List<DeckValidationIssue> cardIssues))
                    {
                        cardIssues = new List<DeckValidationIssue>();
                        issuesByCardId[issue.CardId] = cardIssues;
                    }

                    cardIssues.Add(issue);
                }
            }

            if (!FE.Core.Config.Config.IsLoaded)
            {
                AddIssue(new DeckValidationIssue(
                    DeckValidationIssueKind.ConfigNotLoaded,
                    "配置表尚未加载。",
                    "未加载"));
                return new LubanDeckValidationResult(
                    false, 0, customCardIds?.Count ?? 0, 0, 0, campaignXpCap,
                    mandatoryIds, finalDeckIds, issues, issuesByCardId);
            }

            var deployedSet = deployedCharacterIds != null
                ? new HashSet<int>(deployedCharacterIds)
                : new HashSet<int>();
            int requiredCount = GetRequiredCustomCount(deployedSet.Count);
            int currentCount = customCardIds?.Count ?? 0;

            if (!FE.Core.Config.Config.Commander.TryGet(commanderId, out CommanderConfig commander))
            {
                AddIssue(new DeckValidationIssue(
                    DeckValidationIssueKind.MissingCommander,
                    $"找不到指挥官配置 ID={commanderId}。",
                    "无主帅"));
                return new LubanDeckValidationResult(
                    false, requiredCount, currentCount, 0, 0, campaignXpCap,
                    mandatoryIds, finalDeckIds, issues, issuesByCardId);
            }

            if (!deployedSet.Contains(commanderId))
            {
                AddIssue(new DeckValidationIssue(
                    DeckValidationIssueKind.CommanderNotDeployed,
                    "当前选定的指挥官未在出战阵容中。",
                    "主帅未上"));
            }

            mandatoryIds.Add(commander.SignatureCardId);
            mandatoryIds.Add(commander.WeaknessCardId);
            if (extraWeaknessCardIds != null)
            {
                for (int i = 0; i < extraWeaknessCardIds.Count; i++)
                {
                    if (extraWeaknessCardIds[i] > 0)
                    {
                        mandatoryIds.Add(extraWeaknessCardIds[i]);
                    }
                }
            }

            if (currentCount != requiredCount)
            {
                AddIssue(new DeckValidationIssue(
                    DeckValidationIssueKind.DeckSizeMismatch,
                    $"自选牌数需为 {requiredCount} 张（当前 {currentCount} 张）。",
                    currentCount < requiredCount ? $"缺{requiredCount - currentCount}张" : $"超{currentCount - requiredCount}张"));
            }

            Dictionary<int, int> signatureOwners = BuildSignatureOwnerLookup();
            var copyCounts = new Dictionary<int, int>();
            var groupCounts = new Dictionary<int, int>();
            int usedXp = 0;

            if (customCardIds != null)
            {
                for (int i = 0; i < customCardIds.Count; i++)
                {
                    int cardId = customCardIds[i];
                    if (!FE.Core.Config.Config.Card.TryGet(cardId, out CardConfig card))
                    {
                        AddIssue(new DeckValidationIssue(
                            DeckValidationIssueKind.CardNotFound,
                            $"不存在卡牌 ID={cardId}。",
                            "不存在",
                            cardId: cardId));
                        continue;
                    }

                    int groupKey = GetEffectiveUpgradeGroup(card);

                    if (!IsCardUnlocked(card, unlockedCardIds))
                    {
                        AddIssue(new DeckValidationIssue(DeckValidationIssueKind.CardNotSelectableRole,
                            $"《{card.Name}》尚未在战役中解锁。", "未解锁", cardId: cardId, upgradeGroup: groupKey));
                    }
                    if (!allowUnimplementedConstructs && !IsCardRuntimeSupported(card))
                    {
                        AddIssue(new DeckValidationIssue(
                            DeckValidationIssueKind.CardNotImplemented,
                            $"《{card.Name}》为战地设施卡，局内机制暂未实装。",
                            "未实装",
                            cardId: card.Id,
                            upgradeGroup: groupKey));
                    }

                    if (card.Role != CardRoleCfg.Basic &&
                        card.Role != CardRoleCfg.Normal &&
                        card.Role != CardRoleCfg.CharacterSignature)
                    {
                        AddIssue(new DeckValidationIssue(
                            DeckValidationIssueKind.CardNotSelectableRole,
                            $"《{card.Name}》不可放入自选卡槽。",
                            "锁定卡",
                            cardId: card.Id,
                            upgradeGroup: groupKey));
                    }
                    else if (card.Role == CardRoleCfg.CharacterSignature)
                    {
                        if (!signatureOwners.TryGetValue(card.Id, out int ownerId) || !deployedSet.Contains(ownerId))
                        {
                            AddIssue(new DeckValidationIssue(
                                DeckValidationIssueKind.CharacterSignatureNotDeployed,
                                $"《{card.Name}》所属角色未上场。",
                                "未上场",
                                cardId: card.Id,
                                upgradeGroup: groupKey));
                        }
                    }
                    else
                    {
                        int maxXp = GetCommanderMaxXpForColor(commander, card.Color);
                        if (maxXp < 0)
                        {
                            AddIssue(new DeckValidationIssue(
                                DeckValidationIssueKind.ColorNotAllowed,
                                $"当前指挥官无法携带{GetColorDisplayName(card.Color)}卡牌《{card.Name}》。",
                                "超权限",
                                cardId: card.Id,
                                upgradeGroup: groupKey));
                        }
                        else if (card.XpLevel > maxXp)
                        {
                            AddIssue(new DeckValidationIssue(
                                DeckValidationIssueKind.XpLevelExceedsAllowance,
                                $"《{card.Name}》(Lv.{card.XpLevel}) 超出指挥官{GetColorDisplayName(card.Color)}上限(Lv.{maxXp})。",
                                "超等级",
                                cardId: card.Id,
                                upgradeGroup: groupKey));
                        }
                    }

                    usedXp += card.XpLevel;

                    int maxCopies = GetCardMaxCopies(card);
                    copyCounts.TryGetValue(card.Id, out int existingCopies);
                    existingCopies++;
                    copyCounts[card.Id] = existingCopies;
                    if (existingCopies > maxCopies)
                    {
                        AddIssue(new DeckValidationIssue(
                            DeckValidationIssueKind.CopyLimitExceeded,
                            $"《{card.Name}》超出携带上限（最多 {maxCopies} 张）。",
                            "超上限",
                            cardId: card.Id,
                            upgradeGroup: groupKey));
                    }

                    if (card.Role != CardRoleCfg.Basic)
                    {
                        groupCounts.TryGetValue(groupKey, out int existingGroupCopies);
                        existingGroupCopies++;
                        groupCounts[groupKey] = existingGroupCopies;
                        if (existingGroupCopies > maxCopies)
                        {
                            AddIssue(new DeckValidationIssue(
                                DeckValidationIssueKind.UpgradeGroupDuplicate,
                                $"同系卡牌《{card.Name}》不可同时携带多个等级版本。",
                                "同系重复",
                                cardId: card.Id,
                                upgradeGroup: groupKey));
                        }
                    }

                    finalDeckIds.Add(card.Id);
                }
            }

            if (usedXp > campaignXpCap)
            {
                AddIssue(new DeckValidationIssue(
                    DeckValidationIssueKind.XpBudgetExceeded,
                    $"构筑总 XP（{usedXp}）超出本关战役预算上限（{campaignXpCap}）。",
                    "超XP"));
            }

            for (int i = 0; i < mandatoryIds.Count; i++)
            {
                finalDeckIds.Add(mandatoryIds[i]);
            }

            bool isValid = issues.Count == 0;
            int totalDeckCount = currentCount + mandatoryIds.Count;

            return new LubanDeckValidationResult(
                isValid,
                requiredCount,
                currentCount,
                totalDeckCount,
                usedXp,
                campaignXpCap,
                mandatoryIds,
                finalDeckIds, // Keep the preview visible during edits. IsValid still gates launch.
                issues,
                issuesByCardId);
        }

        public static DeckChangeDiff EvaluateTransitionDiff(
            int commanderId,
            IReadOnlyCollection<int> previousDeployedCharacterIds,
            IReadOnlyCollection<int> nextDeployedCharacterIds,
            IReadOnlyList<int> currentCustomCardIds,
            int campaignXpCap,
            bool allowUnimplementedConstructs = false,
            IReadOnlyCollection<int> unlockedCardIds = null,
            IReadOnlyList<int> extraWeaknessCardIds = null)
        {
            int prevRequired = GetRequiredCustomCount(previousDeployedCharacterIds?.Count ?? 0);
            int nextRequired = GetRequiredCustomCount(nextDeployedCharacterIds?.Count ?? 0);
            int slotDelta = nextRequired - prevRequired;

            LubanDeckValidationResult validation = ValidateDeck(
                commanderId,
                nextDeployedCharacterIds,
                currentCustomCardIds,
                campaignXpCap,
                extraWeaknessCardIds,
                allowUnimplementedConstructs: allowUnimplementedConstructs,
                unlockedCardIds: unlockedCardIds);

            var invalidCardIds = validation.IssuesByCardId.Keys.ToList();
            invalidCardIds.Sort();

            var prevSet = previousDeployedCharacterIds != null
                ? new HashSet<int>(previousDeployedCharacterIds)
                : new HashSet<int>();
            var nextSet = nextDeployedCharacterIds != null
                ? new HashSet<int>(nextDeployedCharacterIds)
                : new HashSet<int>();

            var newlyUnlocked = new List<int>();
            if (FE.Core.Config.Config.IsLoaded)
            {
                foreach (int charId in nextSet)
                {
                    if (prevSet.Contains(charId))
                    {
                        continue;
                    }

                    if (!FE.Core.Config.Config.Character.TryGet(charId, out CharacterConfig ch) || ch.SignatureCardIds == null)
                    {
                        continue;
                    }

                    for (int i = 0; i < ch.SignatureCardIds.Count; i++)
                    {
                        int sigId = ch.SignatureCardIds[i];
                        if (sigId > 0 && !newlyUnlocked.Contains(sigId))
                        {
                            newlyUnlocked.Add(sigId);
                        }
                    }
                }
            }

            return new DeckChangeDiff(slotDelta, invalidCardIds, newlyUnlocked, validation);
        }

        /// <summary>
        /// Builds a guaranteed-valid default custom deck: deployed character signatures first,
        /// then Lv0 cards from the commander's allowed colors, then Basic cards up to the required count.
        /// </summary>
        public static List<int> BuildDefaultCustomDeck(
            int commanderId,
            IReadOnlyCollection<int> deployedCharacterIds,
            int campaignXpCap)
        {
            var result = new List<int>();
            if (!FE.Core.Config.Config.IsLoaded)
            {
                return result;
            }

            int requiredCount = GetRequiredCustomCount(deployedCharacterIds?.Count ?? 0);
            int remainingXp = Math.Max(0, campaignXpCap);

            List<CardUpgradeFamily> families = BuildAvailableCardFamilies(
                commanderId,
                deployedCharacterIds,
                includeUnimplemented: false,
                unlockedCardIds: Array.Empty<int>());

            var usedGroups = new HashSet<int>();

            // Pass 1: deployed character signatures
            for (int i = 0; i < families.Count && result.Count < requiredCount; i++)
            {
                CardUpgradeFamily fam = families[i];
                if (fam.Role != CardRoleCfg.CharacterSignature)
                {
                    continue;
                }

                CardUpgradeVariantState pick = FindCheapestAllowedVariant(fam, remainingXp);
                if (pick != null)
                {
                    result.Add(pick.Card.Id);
                    usedGroups.Add(fam.UpgradeGroup);
                    remainingXp -= pick.Card.XpLevel;
                }
            }

            // Pass 2: normal allowed color cards (1 copy per family, cheapest allowed)
            for (int i = 0; i < families.Count && result.Count < requiredCount; i++)
            {
                CardUpgradeFamily fam = families[i];
                if (fam.Role != CardRoleCfg.Normal || usedGroups.Contains(fam.UpgradeGroup))
                {
                    continue;
                }

                CardUpgradeVariantState pick = FindCheapestAllowedVariant(fam, remainingXp);
                if (pick != null)
                {
                    result.Add(pick.Card.Id);
                    usedGroups.Add(fam.UpgradeGroup);
                    remainingXp -= pick.Card.XpLevel;
                }
            }

            // Pass 3: fill remaining slots with Basic cards (up to max copies each)
            for (int i = 0; i < families.Count && result.Count < requiredCount; i++)
            {
                CardUpgradeFamily fam = families[i];
                if (fam.Role != CardRoleCfg.Basic || fam.Variants.Count == 0)
                {
                    continue;
                }

                CardConfig basic = fam.Variants[0].Card;
                int maxCopies = GetCardMaxCopies(basic);
                for (int c = 0; c < maxCopies && result.Count < requiredCount; c++)
                {
                    result.Add(basic.Id);
                }
            }

            return result;
        }

        private static CardUpgradeVariantState FindCheapestAllowedVariant(CardUpgradeFamily family, int maxXp)
        {
            for (int i = 0; i < family.Variants.Count; i++)
            {
                CardUpgradeVariantState v = family.Variants[i];
                if (v.IsAllowedByCommander && v.IsRuntimeSupported && v.Card.XpLevel <= maxXp)
                {
                    return v;
                }
            }

            return null;
        }
    }
}
