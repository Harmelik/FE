using System;
using System.Collections.Generic;
using FE.Core.Config;

namespace FE.Core
{
    public sealed class LubanUnitDeployment
    {
        public int CharacterId { get; }
        public GridCoord Grid { get; }
        public int? ClassIdOverride { get; }
        public int? LevelOverride { get; }
        public bool IsBoss { get; }
        public bool IsCommander { get; }
        public IReadOnlyList<int> WeaponIdsOverride { get; }
        public IReadOnlyList<int> ItemIdsOverride { get; }
        public IReadOnlyList<int> EquippedPassiveIds { get; }
        public UnitStats? StatsOverride { get; }
        public bool HasTrauma { get; }
        public int CurrentExp { get; }
        public StatBlock9Runtime? GrowthAccumulators { get; }
        public int ClassMasteryExp { get; }
        public bool ClassMastered { get; }
        public IReadOnlyList<ConsumableBackpackEntry> ConsumableEntries { get; }
        public WeaponCategory? WeaponProficiencies { get; }

        public LubanUnitDeployment(
            int characterId,
            GridCoord grid,
            int? classIdOverride = null,
            int? levelOverride = null,
            bool isBoss = false,
            bool isCommander = false,
            IReadOnlyList<int> weaponIdsOverride = null,
            IReadOnlyList<int> itemIdsOverride = null,
            IReadOnlyList<int> equippedPassiveIds = null,
            UnitStats? statsOverride = null,
            bool hasTrauma = false,
            int currentExp = 0,
            StatBlock9Runtime? growthAccumulators = null,
            int classMasteryExp = 0,
            bool classMastered = false,
            IReadOnlyList<ConsumableBackpackEntry> consumableEntries = null,
            WeaponCategory? weaponProficiencies = null)
        {
            CharacterId = characterId;
            Grid = grid;
            ClassIdOverride = classIdOverride;
            LevelOverride = levelOverride;
            IsBoss = isBoss;
            IsCommander = isCommander;
            WeaponIdsOverride = weaponIdsOverride;
            ItemIdsOverride = itemIdsOverride;
            EquippedPassiveIds = equippedPassiveIds;
            StatsOverride = statsOverride;
            HasTrauma = hasTrauma;
            CurrentExp = currentExp;
            GrowthAccumulators = growthAccumulators;
            ClassMasteryExp = classMasteryExp;
            ClassMastered = classMastered;
            ConsumableEntries = consumableEntries;
            WeaponProficiencies = weaponProficiencies;
        }
    }

    /// <summary>
    /// Converts Luban configuration tables into pure C# FE.Core runtime models and BattleContext instances.
    /// </summary>
    public static class LubanBattleFactory
    {
        public static WeaponCategory ToCoreWeaponCategory(WeaponCategoryCfg cfg)
        {
            switch (cfg)
            {
                case WeaponCategoryCfg.Sword: return WeaponCategory.Sword;
                case WeaponCategoryCfg.Lance: return WeaponCategory.Lance;
                case WeaponCategoryCfg.Axe: return WeaponCategory.Axe;
                case WeaponCategoryCfg.Bow: return WeaponCategory.Bow;
                case WeaponCategoryCfg.Tome: return WeaponCategory.Tome;
                case WeaponCategoryCfg.Crossbow: return WeaponCategory.Crossbow;
                default: return WeaponCategory.None;
            }
        }

        public static DamageType ToCoreDamageType(DamageTypeCfg cfg)
        {
            return cfg == DamageTypeCfg.Magical ? DamageType.Magical : DamageType.Physical;
        }

        public static MovementType ToCoreMovementType(MovementTypeCfg cfg)
        {
            switch (cfg)
            {
                case MovementTypeCfg.Flying:
                    return MovementType.Flying;
                case MovementTypeCfg.Foot:
                case MovementTypeCfg.Cavalry:
                case MovementTypeCfg.Armored:
                default:
                    return MovementType.Foot;
            }
        }

        public static CardColor ToCoreCardColor(CardColorCfg cfg)
        {
            switch (cfg)
            {
                case CardColorCfg.Red: return CardColor.Red;
                case CardColorCfg.Blue: return CardColor.Blue;
                case CardColorCfg.Green: return CardColor.Green;
                case CardColorCfg.Purple: return CardColor.Purple;
                case CardColorCfg.Yellow: return CardColor.Yellow;
                default: return CardColor.Neutral;
            }
        }

        public static CardCastMode ToCoreCardCastMode(CardCastModeCfg cfg)
        {
            return cfg == CardCastModeCfg.UnitSkill
                ? CardCastMode.UnitSkill
                : CardCastMode.CommanderTactic;
        }

        public static CardRole ToCoreCardRole(CardRoleCfg cfg)
        {
            switch (cfg)
            {
                case CardRoleCfg.CharacterSignature: return CardRole.AllySynergy;
                case CardRoleCfg.CommanderSignature: return CardRole.Signature;
                case CardRoleCfg.Weakness: return CardRole.Weakness;
                default: return CardRole.Normal;
            }
        }

        public static CardTargetKind ToCoreCardTargetKind(CardTargetKindCfg cfg)
        {
            switch (cfg)
            {
                case CardTargetKindCfg.Tile: return CardTargetKind.Tile;
                case CardTargetKindCfg.AllyUnit: return CardTargetKind.AllyUnit;
                case CardTargetKindCfg.EnemyUnit: return CardTargetKind.EnemyUnit;
                case CardTargetKindCfg.Direction: return CardTargetKind.Direction;
                case CardTargetKindCfg.Self: return CardTargetKind.Self;
                default: return CardTargetKind.Self;
            }
        }

        public static CasterWeaponRequirement ToCoreWeaponReq(CardWeaponReq cfg)
        {
            switch (cfg)
            {
                case CardWeaponReq.Sword: return CasterWeaponRequirement.Sword;
                case CardWeaponReq.Lance: return CasterWeaponRequirement.Lance;
                case CardWeaponReq.Axe: return CasterWeaponRequirement.Axe;
                case CardWeaponReq.Bow: return CasterWeaponRequirement.Bow;
                case CardWeaponReq.Tome: return CasterWeaponRequirement.Tome;
                case CardWeaponReq.Crossbow: return CasterWeaponRequirement.Crossbow;
                case CardWeaponReq.Melee: return CasterWeaponRequirement.Melee;
                case CardWeaponReq.Physical: return CasterWeaponRequirement.Physical;
                default: return CasterWeaponRequirement.Any;
            }
        }

        public static CardTags ToCoreCardTags(IReadOnlyList<string> rawTags)
        {
            CardTags result = CardTags.None;
            if (rawTags == null)
            {
                return result;
            }

            for (int i = 0; i < rawTags.Count; i++)
            {
                string tag = rawTags[i];
                if (string.IsNullOrWhiteSpace(tag))
                {
                    continue;
                }

                if (Enum.TryParse(tag.Trim(), ignoreCase: true, out CardTags parsed))
                {
                    result |= parsed;
                }
            }

            return result;
        }

        public static CardAreaShape CreateCardAreaShape(CardConfig cfg)
        {
            if (cfg == null)
            {
                return CardAreaShape.Single();
            }

            bool includeCenter = cfg.CustomArgs != null &&
                                 cfg.CustomArgs.TryGetValue("includeCenter", out int inc) &&
                                 inc != 0;

            switch (cfg.AreaShape)
            {
                case Config.CardAreaShape.UnoccupiedTile:
                    return FE.Core.CardAreaShape.UnoccupiedTile();
                case Config.CardAreaShape.Volley1x3:
                    return FE.Core.CardAreaShape.Volley1x3();
                case Config.CardAreaShape.Hammer3x3:
                    return FE.Core.CardAreaShape.Hammer3x3();
                case Config.CardAreaShape.Line4:
                    return FE.Core.CardAreaShape.Line(4);
                case Config.CardAreaShape.SelfDiamond2:
                    return FE.Core.CardAreaShape.SelfDiamond(2, includeCenter);
                default:
                    return FE.Core.CardAreaShape.Single();
            }
        }

        public static FE.Core.CardEffectAtom CreateCardEffectAtom(CardEffectConfig cfg)
        {
            if (cfg == null)
            {
                throw new ArgumentNullException(nameof(cfg));
            }

            int GetArg(string key, int fallback = 0)
            {
                if (cfg.Args != null && cfg.Args.TryGetValue(key, out int val))
                {
                    return val;
                }

                return fallback;
            }

            bool targetAllAllies = GetArg("targetAllAllies", 0) != 0;
            bool targetCaster = GetArg("targetCaster", 0) != 0;

            switch (cfg.AtomKind)
            {
                case Config.CardEffectAtom.PhysicalDamage:
                {
                    MovementType? effMove = null;
                    int effMult = Math.Max(1, GetArg("effMult", 1));
                    if (cfg.Args != null && cfg.Args.TryGetValue("effectiveMove", out int moveVal))
                    {
                        effMove = ToCoreMovementType((MovementTypeCfg)moveVal);
                    }

                    return FE.Core.CardEffectAtom.PhysicalDamage(cfg.Power, effMove, effMult);
                }

                case Config.CardEffectAtom.MagicalDamage:
                {
                    MovementType? effMove = null;
                    int effMult = Math.Max(1, GetArg("effMult", 1));
                    if (cfg.Args != null && cfg.Args.TryGetValue("effectiveMove", out int moveVal))
                    {
                        effMove = ToCoreMovementType((MovementTypeCfg)moveVal);
                    }

                    return FE.Core.CardEffectAtom.MagicalDamage(cfg.Power, effMove, effMult);
                }

                case Config.CardEffectAtom.Heal:
                    return FE.Core.CardEffectAtom.Heal(cfg.Power, targetAllAllies, targetCaster);

                case Config.CardEffectAtom.ApplyStatus:
                {
                    UnitStatusType statusType = UnitStatusType.Shield;
                    if (!string.IsNullOrWhiteSpace(cfg.StrParam) &&
                        !Enum.TryParse(cfg.StrParam.Trim(), ignoreCase: true, out statusType))
                    {
                        throw new InvalidOperationException(
                            $"Unknown UnitStatusType '{cfg.StrParam}' in CardEffect {cfg.Id}.");
                    }

                    int scopeRaw = GetArg("scope", (int)StatusScope.FullTurn);
                    StatusScope scope = Enum.IsDefined(typeof(StatusScope), scopeRaw)
                        ? (StatusScope)scopeRaw
                        : StatusScope.FullTurn;

                    int stackRaw = GetArg("stackMode", (int)StatusStackMode.Additive);
                    StatusStackMode stackMode = Enum.IsDefined(typeof(StatusStackMode), stackRaw)
                        ? (StatusStackMode)stackRaw
                        : StatusStackMode.Additive;

                    return FE.Core.CardEffectAtom.ApplyStatus(
                        statusType,
                        cfg.Power,
                        cfg.DurationTurns,
                        scope,
                        stackMode,
                        string.Empty,
                        targetAllAllies,
                        targetCaster);
                }

                case Config.CardEffectAtom.PlaceOverlay:
                {
                    TileOverlayType overlay = TileOverlayType.Mist;
                    if (!string.IsNullOrWhiteSpace(cfg.StrParam) &&
                        !Enum.TryParse(cfg.StrParam.Trim(), ignoreCase: true, out overlay))
                    {
                        throw new InvalidOperationException(
                            $"Unknown TileOverlayType '{cfg.StrParam}' in CardEffect {cfg.Id}.");
                    }

                    return FE.Core.CardEffectAtom.PlaceOverlay(
                        overlay,
                        cfg.DurationTurns,
                        cfg.Power,
                        cfg.SecondaryPower);
                }

                case Config.CardEffectAtom.ReplaceTerrain:
                {
                    TerrainType terrain = TerrainType.Plain;
                    if (!string.IsNullOrWhiteSpace(cfg.StrParam) &&
                        !Enum.TryParse(cfg.StrParam.Trim(), ignoreCase: true, out terrain))
                    {
                        throw new InvalidOperationException(
                            $"Unknown TerrainType '{cfg.StrParam}' in CardEffect {cfg.Id}.");
                    }

                    return FE.Core.CardEffectAtom.ReplaceBaseTerrain(terrain, cfg.DurationTurns);
                }

                case Config.CardEffectAtom.ClearSelf:
                    return FE.Core.CardEffectAtom.ClearSelf();

                default:
                    throw new InvalidOperationException(
                        $"Unsupported CardEffectAtom '{cfg.AtomKind}' in CardEffect {cfg.Id}.");
            }
        }

        public static CardProfile CreateCardProfile(CardConfig cfg)
        {
            if (cfg == null)
            {
                throw new ArgumentNullException(nameof(cfg));
            }

            if (cfg.CastMode == CardCastModeCfg.FieldConstruct)
            {
                throw new InvalidOperationException(
                    $"Card '{cfg.Name}' (ID={cfg.Id}) is a FieldConstruct and is not yet playable in battle.");
            }

            var atoms = new List<FE.Core.CardEffectAtom>();
            if (cfg.EffectIds != null)
            {
                for (int i = 0; i < cfg.EffectIds.Count; i++)
                {
                    int effectId = cfg.EffectIds[i];
                    if (!FE.Core.Config.Config.CardEffect.TryGet(effectId, out CardEffectConfig effectCfg))
                    {
                        throw new InvalidOperationException(
                            $"Card '{cfg.Name}' references missing CardEffect ID={effectId}.");
                    }

                    atoms.Add(CreateCardEffectAtom(effectCfg));
                }
            }

            CardColor? blocksColor = null;
            CardCastMode? blocksMode = null;
            if (string.Equals(cfg.CustomHandler, "BlockHandCard", StringComparison.OrdinalIgnoreCase) &&
                cfg.CustomArgs != null)
            {
                if (cfg.CustomArgs.TryGetValue("blockColor", out int bc))
                {
                    blocksColor = ToCoreCardColor((CardColorCfg)bc);
                }

                if (cfg.CustomArgs.TryGetValue("blockMode", out int bm))
                {
                    blocksMode = ToCoreCardCastMode((CardCastModeCfg)bm);
                }
            }

            return CardProfile.CreateComposable(
                cfg.Code,
                cfg.Name,
                cfg.Desc,
                cfg.EnergyCost,
                ToCoreCardCastMode(cfg.CastMode),
                ToCoreCardTargetKind(cfg.TargetKind),
                ToCoreCardColor(cfg.Color),
                atoms,
                CreateCardAreaShape(cfg),
                ToCoreCardRole(cfg.Role),
                ToCoreCardTags(cfg.Tags),
                cfg.XpLevel,
                LubanDeckbuilderService.GetCardMaxCopies(cfg),
                cfg.ExhaustOnPlay,
                cfg.TriggerOnDraw,
                ToCoreWeaponReq(cfg.WeaponReq),
                cfg.MinRange,
                cfg.MaxRange,
                durationTurns: 1,
                blocksHandColor: blocksColor,
                blocksHandCastMode: blocksMode,
                configId: cfg.Id,
                upgradeGroup: LubanDeckbuilderService.GetEffectiveUpgradeGroup(cfg));
        }

        public static WeaponProfile CreateWeaponProfile(WeaponConfig cfg)
        {
            if (cfg == null)
            {
                throw new ArgumentNullException(nameof(cfg));
            }

            return new WeaponProfile(
                cfg.Name,
                ToCoreWeaponCategory(cfg.Category),
                ToCoreDamageType(cfg.DamageType),
                cfg.Might,
                cfg.Hit,
                cfg.Crit,
                cfg.MinRange,
                cfg.MaxRange,
                cfg.Avoid,
                cfg.ReversesTriangle,
                cfg.Weight,
                cfg.Id,
                cfg.ExclusiveCharacterIds != null && cfg.ExclusiveCharacterIds.Count > 0);
        }

        public static ConsumableProfile CreateConsumableProfile(ItemConfig cfg)
        {
            if (cfg == null)
            {
                throw new ArgumentNullException(nameof(cfg));
            }

            return new ConsumableProfile(
                cfg.Code,
                cfg.Name,
                cfg.Desc,
                cfg.UsableInBattle ? ConsumableEffectKind.HealSelf : ConsumableEffectKind.CarryOnly,
                Math.Max(1, cfg.Power),
                Math.Max(1, cfg.MaxUses),
                configItemId: cfg.Id);
        }

        public static UnitClassProfile CreateClassProfile(ClassConfig cfg) => CreateClassProfile(cfg, null);

        private static UnitClassProfile CreateClassProfile(ClassConfig cfg, WeaponCategory? proficiencies)
        {
            if (cfg == null)
            {
                throw new ArgumentNullException(nameof(cfg));
            }

            WeaponCategory mask = WeaponCategory.None;
            if (cfg.EquippableWeapons != null)
            {
                for (int i = 0; i < cfg.EquippableWeapons.Count; i++)
                {
                    mask |= ToCoreWeaponCategory(cfg.EquippableWeapons[i]);
                }
            }

            if (proficiencies.HasValue) mask &= proficiencies.Value;
            bool immuneToBreak = false;
            var passiveIds = new List<int>();
            if (cfg.InnatePassiveIds != null)
            {
                for (int i = 0; i < cfg.InnatePassiveIds.Count; i++)
                {
                    int pid = cfg.InnatePassiveIds[i];
                    if (pid <= 0)
                    {
                        continue;
                    }

                    passiveIds.Add(pid);
                    if (FE.Core.Config.Config.Passive.TryGet(pid, out PassiveConfig pCfg) &&
                        string.Equals(pCfg.Behavior, "ImmuneToBreak", StringComparison.OrdinalIgnoreCase))
                    {
                        immuneToBreak = true;
                    }
                }
            }

            return new UnitClassProfile(
                cfg.Name,
                mask,
                cfg.Movement,
                ToCoreMovementType(cfg.MovementType),
                immuneToBreak,
                passiveIds);
        }

        public static BattleUnit CreateBattleUnit(
            UnitId id,
            Faction faction,
            LubanUnitDeployment deployment,
            StageEnemySpawn enemySpawn = null)
        {
            if (deployment == null)
            {
                throw new ArgumentNullException(nameof(deployment));
            }

            if (!FE.Core.Config.Config.Character.TryGet(deployment.CharacterId, out CharacterConfig ch))
            {
                throw new InvalidOperationException(
                    $"Missing CharacterConfig ID={deployment.CharacterId}.");
            }

            int classId = deployment.ClassIdOverride.HasValue && deployment.ClassIdOverride.Value > 0
                ? deployment.ClassIdOverride.Value
                : ch.InitClassId;
            if (!FE.Core.Config.Config.Class.TryGet(classId, out ClassConfig clsCfg))
            {
                throw new InvalidOperationException(
                    $"Character '{ch.Name}' references missing ClassConfig ID={classId}.");
            }

            int level = deployment.LevelOverride.HasValue && deployment.LevelOverride.Value > 0
                ? deployment.LevelOverride.Value
                : ch.InitLevel;

            UnitClassProfile classProfile = CreateClassProfile(clsCfg, deployment.WeaponProficiencies);

            IReadOnlyList<int> weaponIds = deployment.WeaponIdsOverride ?? ch.InitWeaponIds;
            var inventory = new List<InventoryItemEntry>();
            WeaponProfile primaryWeapon = null;

            if (weaponIds != null)
            {
                for (int i = 0; i < weaponIds.Count; i++)
                {
                    if (!FE.Core.Config.Config.Weapon.TryGet(weaponIds[i], out WeaponConfig wCfg))
                    {
                        continue;
                    }

                    WeaponProfile w = CreateWeaponProfile(wCfg);
                    // Loot may be carried by a class unable to wield it.
                    if (classProfile.CanEquip(w.Category) &&
                        (!w.IsPersonal || wCfg.ExclusiveCharacterIds.Contains(ch.Id))) primaryWeapon ??= w;
                    inventory.Add(InventoryItemEntry.FromWeapon(w));
                }
            }

            if (primaryWeapon == null)
            {
                throw new InvalidOperationException(
                    $"Character '{ch.Name}' has no valid weapon to equip.");
            }

            if (deployment.ConsumableEntries != null)
            {
                for (int i = 0; i < deployment.ConsumableEntries.Count; i++)
                {
                    ConsumableBackpackEntry entry = deployment.ConsumableEntries[i];
                    if (entry.RemainingUses <= 0)
                    {
                        continue;
                    }

                    if (FE.Core.Config.Config.Item.TryGet(entry.ItemId, out ItemConfig itemCfg))
                    {
                        int clampedUses = Math.Min(entry.RemainingUses, Math.Max(1, itemCfg.MaxUses));
                        inventory.Add(InventoryItemEntry.FromConsumable(CreateConsumableProfile(itemCfg), clampedUses));
                    }
                }
            }
            else
            {
                IReadOnlyList<int> itemIds = deployment.ItemIdsOverride ?? ch.InitItemIds;
                if (itemIds != null)
                {
                    for (int i = 0; i < itemIds.Count; i++)
                    {
                        if (FE.Core.Config.Config.Item.TryGet(itemIds[i], out ItemConfig itemCfg) && itemCfg.UsableInBattle && itemCfg.Power > 0 && itemCfg.MaxUses > 0)
                        {
                            inventory.Add(InventoryItemEntry.FromConsumable(CreateConsumableProfile(itemCfg)));
                        }
                    }
                }
            }

            StatBlock9 s = ch.BaseStats;
            UnitStats stats = deployment.StatsOverride.HasValue
                ? deployment.StatsOverride.Value
                : UnitStats.Create(
                    maxHP: Math.Max(1, s.Hp),
                    patk: Math.Max(0, s.Patk),
                    phyDef: Math.Max(0, s.Pdef),
                    matk: Math.Max(0, s.Matk),
                    magicDef: Math.Max(0, s.Mdef),
                    speed: Math.Max(0, s.Spd),
                    dexterity: Math.Max(0, s.Dex),
                    luck: Math.Max(0, s.Lck),
                    build: Math.Max(0, s.Build));

            var personalPassives = new List<int>();
            if (ch.PersonalPassives != null)
            {
                for (int i = 0; i < ch.PersonalPassives.Count; i++)
                {
                    LevelPassiveUnlock unlock = ch.PersonalPassives[i];
                    if (unlock.Level <= level && unlock.PassiveId > 0)
                    {
                        personalPassives.Add(unlock.PassiveId);
                    }
                }
            }

            var unit = new BattleUnit(
                id,
                faction,
                ch.Name,
                level,
                classProfile,
                primaryWeapon,
                stats,
                deployment.Grid,
                deployment.IsBoss,
                inventory,
                deployment.IsCommander,
                personalPassives,
                deployment.EquippedPassiveIds,
                new EnemyAiProfile(
                    ToCoreActionPolicy(enemySpawn?.AiActionPolicy ?? EnemyAiActionPolicyCfg.Attack),
                    (EnemyAiMovePolicy)(enemySpawn?.AiMovePolicy ?? EnemyAiMovePolicyCfg.Aggressive),
                    enemySpawn?.AiGroupId ?? 0,
                    enemySpawn?.AiActivateTurn ?? 0,
                    enemySpawn?.RecoveryThresholdPercent ?? 0,
                    enemySpawn?.AllowRetreatToHeal ?? false,
                    ch.HealAllyRange,
                    ch.HealAllyPower));

            unit.CharacterConfigId = ch.Id;
            unit.ClassConfigId = clsCfg.Id;
            if (faction == Faction.Player)
            {
                StatBlock9Runtime initAcc = deployment.GrowthAccumulators.HasValue
                    ? deployment.GrowthAccumulators.Value
                    : StatBlock9Runtime.FromConfig(ch.GrowthRates);
                unit.InitializeBattleProgression(
                    ch.Id,
                    clsCfg.Id,
                    deployment.CurrentExp,
                    initAcc,
                    deployment.ClassMasteryExp,
                    deployment.ClassMastered);
            }

            if (deployment.HasTrauma) ApplyTrauma(unit);
            return unit;
        }

        internal static void ApplyTrauma(BattleUnit unit)
        {
            unit.AddStatus(new UnitStatusInstance(
                UnitStatusType.AllStatsDelta,
                -2,
                remainingTurns: 0,
                scope: StatusScope.Permanent,
                stackMode: StatusStackMode.Additive,
                sourceId: "trauma"));
        }

        public static CommanderProfile CreateCommanderProfile(
            CommanderConfig commanderCfg,
            int deployedCount,
            int campaignXpCap)
        {
            if (commanderCfg == null)
            {
                throw new ArgumentNullException(nameof(commanderCfg));
            }

            string displayName = FE.Core.Config.Config.Character.TryGet(commanderCfg.Id, out CharacterConfig ch)
                ? ch.Name
                : $"Commander#{commanderCfg.Id}";

            var allowances = new List<ColorXpAllowance>();
            if (commanderCfg.Allowances != null)
            {
                for (int i = 0; i < commanderCfg.Allowances.Count; i++)
                {
                    allowances.Add(new ColorXpAllowance(
                        ToCoreCardColor(commanderCfg.Allowances[i].Color),
                        commanderCfg.Allowances[i].MaxXpLevel));
                }
            }

            if (!FE.Core.Config.Config.Card.TryGet(commanderCfg.SignatureCardId, out CardConfig sigCfg) ||
                !FE.Core.Config.Config.Card.TryGet(commanderCfg.WeaknessCardId, out CardConfig weakCfg))
            {
                throw new InvalidOperationException(
                    $"Commander {commanderCfg.Id} is missing signature or weakness card config.");
            }

            return new CommanderProfile(
                commanderCfg.Id.ToString(),
                displayName,
                allowances,
                LubanDeckbuilderService.GetRequiredCustomCount(deployedCount),
                campaignXpCap,
                CreateCardProfile(sigCfg),
                CreateCardProfile(weakCfg),
                CreateCommanderPassiveRule(commanderCfg));
        }

        public static IBattleRuleModifier CreateCommanderPassiveRule(CommanderConfig commanderCfg)
        {
            if (commanderCfg == null)
            {
                return null;
            }

            switch (commanderCfg.Id)
            {
                case 1002:
                    return new ArcherTrapRangePassive();
                case 1003:
                    return new MageFirstPurpleDiscountPassive();
                default:
                    return null;
            }
        }

        public static BattleCardRules CreateBattleCardRules()
        {
            GlobalConst g = FE.Core.Config.Config.GlobalConst;
            if (g == null)
            {
                return BattleCardRules.MoraleDefault;
            }

            return new BattleCardRules(
                openingHandSize: g.OpeningHandSize,
                turnStartDrawCount: g.TurnStartDrawCount,
                maxHandSize: g.MaxHandSize,
                discardHandAtTurnEnd: false,
                moraleBonusDrawCount: g.MoraleBonusDrawCount);
        }

        private static EnemyAiActionPolicy ToCoreActionPolicy(EnemyAiActionPolicyCfg policy) => policy switch
        {
            EnemyAiActionPolicyCfg.Attack => EnemyAiActionPolicy.Attack,
            EnemyAiActionPolicyCfg.AttackStationary => EnemyAiActionPolicy.AttackStationary,
            EnemyAiActionPolicyCfg.HealAndSupport => EnemyAiActionPolicy.HealAndSupport,
            EnemyAiActionPolicyCfg.MoveOnly => EnemyAiActionPolicy.MoveOnly,
            EnemyAiActionPolicyCfg.LootAndEscape => EnemyAiActionPolicy.LootAndEscape,
            EnemyAiActionPolicyCfg.RazeVillage => EnemyAiActionPolicy.RazeVillage,
            EnemyAiActionPolicyCfg.RushDefendPoint => EnemyAiActionPolicy.RushDefendPoint,
            _ => throw new ArgumentOutOfRangeException(nameof(policy))
        };

        public static IBattleObjective CreateObjective(StageConfig stage)
        {
            if (stage == null)
            {
                throw new ArgumentNullException(nameof(stage));
            }

            switch (stage.ObjectiveType)
            {
                case StageObjectiveTypeCfg.Seize:
                    return new SeizeBattleObjective(stage.SeizeGrids.ConvertAll(g => new GridCoord(g.X, g.Y)));
                case StageObjectiveTypeCfg.Defend:
                    return new DefendBattleObjective(stage.ObjectiveParam,
                        stage.DefendGrids.ConvertAll(g => new GridCoord(g.X, g.Y)));
                case StageObjectiveTypeCfg.Escape:
                    return new EscapeBattleObjective(stage.EscapeRuleMode,
                        stage.EscapeGrids.ConvertAll(g => new GridCoord(g.X, g.Y)));
                case StageObjectiveTypeCfg.DefeatBoss:
                    return new DefeatBossBattleObjective();
                case StageObjectiveTypeCfg.Rout:
                default:
                    return new RoutBattleObjective();
            }
        }

        public static List<LubanUnitDeployment> BuildDefaultPlayerDeployments(StageConfig stage)
        {
            var result = new List<LubanUnitDeployment>();
            if (stage == null)
            {
                return result;
            }

            int maxDeploy = Math.Min(stage.MaxDeployCount, stage.PlayerSpawnGrids.Count);
            if (maxDeploy <= 0)
            {
                return result;
            }

            var selectedIds = new List<int>();
            if (stage.DefaultCommanderId > 0)
            {
                selectedIds.Add(stage.DefaultCommanderId);
            }

            for (int i = 0; i < stage.RosterCharacterIds.Count && selectedIds.Count < maxDeploy; i++)
            {
                int charId = stage.RosterCharacterIds[i];
                if (!selectedIds.Contains(charId))
                {
                    selectedIds.Add(charId);
                }
            }

            for (int i = 0; i < selectedIds.Count && i < stage.PlayerSpawnGrids.Count; i++)
            {
                GridCoordCfg g = stage.PlayerSpawnGrids[i];
                int charId = selectedIds[i];
                result.Add(new LubanUnitDeployment(
                    charId,
                    new GridCoord(g.X, g.Y),
                    isCommander: charId == stage.DefaultCommanderId));
            }

            return result;
        }

        public static EnemyAiDifficultyRules CreateEnemyAiRules(int difficultyId)
        {
            DifficultyConfig difficulty = FE.Core.Config.Config.Difficulty.Get(difficultyId);
            return new EnemyAiDifficultyRules(
                difficulty.AiDynamicActionOrder,
                difficulty.AiCoordinatedLethal,
                difficulty.AiIgnoreZeroDamageTargets,
                difficulty.Id);
        }

        public static BattleContext CreateBattleContextFromStage(
            StageConfig stage,
            BattleMap map,
            int randomSeed,
            int commanderId,
            IReadOnlyList<LubanUnitDeployment> playerDeployments,
            IReadOnlyList<int> customCardIds,
            int? campaignXpCapOverride = null,
            IReadOnlyList<int> extraWeaknessCardIds = null,
            bool enableOpeningMulligan = false,
            int difficultyOverrideId = 0,
            IReadOnlyCollection<int> unlockedCardIds = null)
        {
            if (stage == null)
            {
                throw new ArgumentNullException(nameof(stage));
            }

            if (map == null)
            {
                throw new ArgumentNullException(nameof(map));
            }

            if (playerDeployments == null || playerDeployments.Count == 0)
            {
                throw new InvalidOperationException("At least one player deployment is required.");
            }

            int xpCap = campaignXpCapOverride ?? stage.CampaignXpCap;
            var deployedIds = new List<int>(playerDeployments.Count);
            for (int i = 0; i < playerDeployments.Count; i++)
            {
                deployedIds.Add(playerDeployments[i].CharacterId);
            }

            LubanDeckValidationResult validation = LubanDeckbuilderService.ValidateDeck(
                commanderId,
                deployedIds,
                customCardIds,
                xpCap,
                extraWeaknessCardIds,
                unlockedCardIds: unlockedCardIds);
            if (!validation.IsValid)
            {
                string summary = validation.Issues.Count > 0 ? validation.Issues[0].Message : "Deck validation failed.";
                throw new InvalidOperationException($"Invalid deck for stage {stage.Id}: {summary}");
            }

            var controller = new BattleUnitController();
            int nextUnitId = 0;

            for (int i = 0; i < playerDeployments.Count; i++)
            {
                LubanUnitDeployment dep = playerDeployments[i];
                bool isCmd = dep.CharacterId == commanderId;
                var normalizedDep = new LubanUnitDeployment(
                    dep.CharacterId,
                    dep.Grid,
                    dep.ClassIdOverride,
                    dep.LevelOverride,
                    isBoss: false,
                    isCommander: isCmd,
                    dep.WeaponIdsOverride,
                    dep.ItemIdsOverride,
                    dep.EquippedPassiveIds,
                    dep.StatsOverride,
                    dep.HasTrauma,
                    dep.CurrentExp,
                    dep.GrowthAccumulators,
                    dep.ClassMasteryExp,
                    dep.ClassMastered,
                    dep.ConsumableEntries,
                    dep.WeaponProficiencies);

                BattleUnit unit = CreateBattleUnit(new UnitId(nextUnitId++), Faction.Player, normalizedDep);
                if (controller.AddUnit(unit, map) == null)
                {
                    throw new InvalidOperationException(
                        $"Player unit {unit.DisplayName} could not be added at {normalizedDep.Grid}.");
                }
            }

            for (int i = 0; i < stage.EnemySpawns.Count; i++)
            {
                StageEnemySpawn spawn = stage.EnemySpawns[i];
                var enemyDep = new LubanUnitDeployment(
                    spawn.CharacterId,
                    new GridCoord(spawn.X, spawn.Y),
                    spawn.ClassId > 0 ? spawn.ClassId : (int?)null,
                    spawn.Level > 0 ? spawn.Level : (int?)null,
                    spawn.IsBoss,
                    isCommander: false);

                BattleUnit unit = CreateBattleUnit(new UnitId(nextUnitId++), Faction.Enemy, enemyDep, spawn);
                if (controller.AddUnit(unit, map) == null)
                {
                    throw new InvalidOperationException(
                        $"Enemy unit {unit.DisplayName} could not be added at {enemyDep.Grid}.");
                }
            }

            var deckProfiles = new List<CardProfile>(validation.FinalDeckCardIds.Count);
            for (int i = 0; i < validation.FinalDeckCardIds.Count; i++)
            {
                if (!FE.Core.Config.Config.Card.TryGet(validation.FinalDeckCardIds[i], out CardConfig cardCfg))
                {
                    throw new InvalidOperationException(
                        $"Final deck references missing CardConfig ID={validation.FinalDeckCardIds[i]}.");
                }
                deckProfiles.Add(CreateCardProfile(cardCfg));
            }

            FE.Core.Config.Config.Commander.TryGet(commanderId, out CommanderConfig commanderCfg);
            BattleRulePipeline rules = new BattleRulePipeline();
            IBattleRuleModifier cmdRule = CreateCommanderPassiveRule(commanderCfg);
            if (cmdRule != null)
            {
                rules.Register(cmdRule);
            }

            var turns = new BattleTurnController(controller);
            var energy = new BattleEnergyState();
            var cards = new BattleCardController(CreateBattleCardRules(), deckProfiles, enableOpeningMulligan);
            IBattleObjective objective = CreateObjective(stage);

            return new BattleContext(
                map,
                controller,
                new SeededBattleRandom(randomSeed),
                turns,
                objective,
                energy,
                cards,
                rules,
                enemyAiRules: CreateEnemyAiRules(difficultyOverrideId > 0 ? difficultyOverrideId : stage.DifficultyId),
                stage: stage);
        }
    }
}
