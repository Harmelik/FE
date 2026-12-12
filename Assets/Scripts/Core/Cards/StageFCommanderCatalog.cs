using System.Collections.Generic;

namespace FE.Core
{
    public enum BattleCommanderPreset
    {
        DefaultEncounterDeck,
        Archer,
        Mage
    }

    /// <summary>
    /// Archer commander passive: Trap-tagged cards gain +1 max range.
    /// </summary>
    public sealed class ArcherTrapRangePassive : BattleRuleModifierBase
    {
        public override int ModifyCardMaxRange(
            BattleContext context,
            CardProfile card,
            int currentMaxRange)
        {
            if (card != null && (card.Tags & CardTags.Trap) != 0)
            {
                return currentMaxRange + 1;
            }

            return currentMaxRange;
        }
    }

    /// <summary>
    /// Mage commander passive: First Purple UnitSkill played each player turn costs 1 less Energy.
    /// </summary>
    public sealed class MageFirstPurpleDiscountPassive : BattleRuleModifierBase
    {
        public override int ModifyCardCost(
            BattleContext context,
            CardProfile card,
            int currentCost)
        {
            if (card != null &&
                card.Color == CardColor.Purple &&
                card.CastMode == CardCastMode.UnitSkill &&
                context?.Cards != null &&
                context.Cards.PurpleUnitSkillsPlayedThisTurn == 0)
            {
                return currentCost - 1;
            }

            return currentCost;
        }
    }

    /// <summary>
    /// Stage F2a built-in commander profiles, signature cards, weaknesses, and showcase decks.
    /// </summary>
    public static class StageFCommanderCatalog
    {
        public static CardProfile CreateVolley1x3Card()
        {
            return CardProfile.CreateComposable(
                "volley_1x3",
                "一齐射击",
                "专属单位技（弓装备）：向正前方隔1格的 1×3 横排倾泻箭雨（物攻+4，对飞行单位3倍特攻）。",
                energyCost: 2,
                CardCastMode.UnitSkill,
                CardTargetKind.Direction,
                CardColor.Green,
                new[] { CardEffectAtom.PhysicalDamage(4, MovementType.Flying, effectivenessMultiplier: 3) },
                CardAreaShape.Volley1x3(),
                role: CardRole.Signature,
                tags: CardTags.AoE | CardTags.Projectile,
                xpLevel: 0,
                maxCopies: 1,
                casterRequirement: CasterWeaponRequirement.Bow);
        }

        public static CardProfile CreateSnareTrapCard()
        {
            return CardProfile.CreateComposable(
                "snare_trap",
                "捕兽陷阱",
                "在 1-5 格内无人可行走地格埋设暗置陷阱；敌军经过或停留即停步并禁足 2 回合、每回合扣 20% 最大生命。",
                energyCost: 1,
                CardCastMode.CommanderTactic,
                CardTargetKind.Tile,
                CardColor.Green,
                new[] { CardEffectAtom.PlaceOverlay(TileOverlayType.Trap, durationTurns: 0, power: 2, secondaryPower: 20) },
                CardAreaShape.UnoccupiedTile(),
                role: CardRole.Normal,
                tags: CardTags.Trap | CardTags.Terrain,
                xpLevel: 0,
                maxCopies: 2,
                minRange: 1,
                maxRange: 5);
        }

        public static CardProfile CreateBoggedDownWeaknessCard()
        {
            return CardProfile.CreateComposable(
                "bogged_down",
                "陷入泥潭",
                "专属弱点（揭示）：抽到时自动触发并进弃牌堆，本回合全体友军移动力 -1。",
                energyCost: 0,
                CardCastMode.CommanderTactic,
                CardTargetKind.Self,
                CardColor.Neutral,
                new[]
                {
                    CardEffectAtom.ApplyStatus(
                        UnitStatusType.MovementDelta,
                        -1,
                        durationTurns: 1,
                        scope: StatusScope.FullTurn,
                        stackMode: StatusStackMode.Additive,
                        targetAllAllies: true)
                },
                CardAreaShape.Single(),
                role: CardRole.Weakness,
                tags: CardTags.Revelation | CardTags.Debuff,
                triggerOnDraw: true);
        }

        public static CardProfile CreateArcaneStormCard()
        {
            return CardProfile.CreateComposable(
                "arcane_storm",
                "奥术风暴",
                "专属单位技（魔导书装备）：以自身为中心对周围 13 格菱形范围内全体敌人造成魔法伤害（魔攻+5）。",
                energyCost: 2,
                CardCastMode.UnitSkill,
                CardTargetKind.Self,
                CardColor.Purple,
                new[] { CardEffectAtom.MagicalDamage(5) },
                CardAreaShape.SelfDiamond(2),
                role: CardRole.Signature,
                tags: CardTags.AoE,
                xpLevel: 0,
                maxCopies: 1,
                casterRequirement: CasterWeaponRequirement.Tome);
        }

        public static CardProfile CreateManaShortageWeaknessCard()
        {
            return CardProfile.CreateComposable(
                "mana_shortage",
                "法力短缺",
                "专属弱点：处于手牌时封锁所有紫色单位技；花费 2 点能量打出即可解除。",
                energyCost: 2,
                CardCastMode.CommanderTactic,
                CardTargetKind.Self,
                CardColor.Neutral,
                new[] { CardEffectAtom.ClearSelf() },
                CardAreaShape.Single(),
                role: CardRole.Weakness,
                tags: CardTags.Debuff,
                blocksHandColor: CardColor.Purple,
                blocksHandCastMode: CardCastMode.UnitSkill);
        }

        public static CardProfile CreateMistVeilCard()
        {
            return CardProfile.CreateComposable(
                "mist_veil",
                "迷雾",
                "在目标可行走地块覆写 1 回合迷雾（物理闪避 +30%，对魔法无效）。",
                energyCost: 1,
                CardCastMode.CommanderTactic,
                CardTargetKind.Tile,
                CardColor.Yellow,
                new[] { CardEffectAtom.PlaceOverlay(TileOverlayType.Mist, durationTurns: 1) },
                CardAreaShape.Single(),
                role: CardRole.Normal,
                tags: CardTags.Terrain,
                xpLevel: 0,
                maxCopies: 2);
        }

        public static CardProfile CreatePurpleArcaneBoltCard()
        {
            return CardProfile.CreateComposable(
                "arcane_bolt",
                "奥术飞弹",
                "单位技（魔导书装备，射程 1-3）：造成（魔攻+3）的魔法伤害且不受反击。",
                energyCost: 2,
                CardCastMode.UnitSkill,
                CardTargetKind.EnemyUnit,
                CardColor.Purple,
                new[] { CardEffectAtom.MagicalDamage(3) },
                CardAreaShape.Single(),
                role: CardRole.Normal,
                tags: CardTags.Projectile,
                xpLevel: 0,
                maxCopies: 2,
                casterRequirement: CasterWeaponRequirement.Tome,
                minRange: 1,
                maxRange: 3);
        }

        public static CardProfile CreateColoredSwiftOrderCard()
        {
            return CardProfile.CreateComposable(
                "swift_order",
                "疾行号令",
                "使一名友方单位本回合移动力 +2。",
                energyCost: 1,
                CardCastMode.CommanderTactic,
                CardTargetKind.AllyUnit,
                CardColor.Green,
                new[] { CardEffectAtom.ApplyStatus(UnitStatusType.MovementDelta, 2, durationTurns: 1) },
                CardAreaShape.Single(),
                role: CardRole.Normal,
                tags: CardTags.Buff,
                xpLevel: 0,
                maxCopies: 2);
        }

        public static CardProfile CreateColoredIronShieldCard()
        {
            return CardProfile.CreateComposable(
                "iron_shield",
                "铁壁护盾",
                "为一名友方单位附加 5 点护盾（持续 1 回合）。",
                energyCost: 1,
                CardCastMode.CommanderTactic,
                CardTargetKind.AllyUnit,
                CardColor.Blue,
                new[] { CardEffectAtom.ApplyStatus(UnitStatusType.Shield, 5, durationTurns: 1) },
                CardAreaShape.Single(),
                role: CardRole.Normal,
                tags: CardTags.Buff,
                xpLevel: 0,
                maxCopies: 2);
        }

        public static CardProfile CreateColoredEmpowermentArrayCard()
        {
            return CardProfile.CreateComposable(
                "empowerment_array",
                "强化阵",
                "将目标可行走地块覆写为强化阵（+3攻击 / +20闪避，持续 1 回合）。",
                energyCost: 1,
                CardCastMode.CommanderTactic,
                CardTargetKind.Tile,
                CardColor.Yellow,
                new[] { CardEffectAtom.PlaceOverlay(TileOverlayType.EmpowermentArray, durationTurns: 1) },
                CardAreaShape.Single(),
                role: CardRole.Normal,
                tags: CardTags.Terrain,
                xpLevel: 0,
                maxCopies: 2);
        }

        public static CommanderProfile CreateArcherCommanderProfile()
        {
            return new CommanderProfile(
                "commander_archer",
                "猎手指挥官",
                new[]
                {
                    new ColorXpAllowance(CardColor.Green, 5),
                    new ColorXpAllowance(CardColor.Red, 2)
                },
                customCardCount: 8,
                xpBudget: 6,
                CreateVolley1x3Card(),
                CreateBoggedDownWeaknessCard(),
                new ArcherTrapRangePassive());
        }

        public static CommanderProfile CreateMageCommanderProfile()
        {
            return new CommanderProfile(
                "commander_mage",
                "法师指挥官",
                new[]
                {
                    new ColorXpAllowance(CardColor.Purple, 5),
                    new ColorXpAllowance(CardColor.Yellow, 2)
                },
                customCardCount: 8,
                xpBudget: 6,
                CreateArcaneStormCard(),
                CreateManaShortageWeaknessCard(),
                new MageFirstPurpleDiscountPassive());
        }

        public static BattleLaunchData CreatePresetLaunchData(BattleCommanderPreset preset)
        {
            switch (preset)
            {
                case BattleCommanderPreset.Archer:
                {
                    CommanderProfile commander = CreateArcherCommanderProfile();
                    var deck = new List<CardProfile>
                    {
                        CreateSnareTrapCard(),
                        CreateSnareTrapCard(),
                        CreateColoredSwiftOrderCard(),
                        CreateColoredSwiftOrderCard(),
                        CreateColoredIronShieldCard(),
                        CreateColoredIronShieldCard(),
                        CreateColoredEmpowermentArrayCard(),
                        CreateColoredEmpowermentArrayCard(),
                        commander.SignatureCard,
                        commander.WeaknessCard
                    };
                    return new BattleLaunchData(commander, deck, BattleCardRules.MoraleDefault);
                }

                case BattleCommanderPreset.Mage:
                {
                    CommanderProfile commander = CreateMageCommanderProfile();
                    var deck = new List<CardProfile>
                    {
                        CreateMistVeilCard(),
                        CreateMistVeilCard(),
                        CreatePurpleArcaneBoltCard(),
                        CreatePurpleArcaneBoltCard(),
                        CreateColoredEmpowermentArrayCard(),
                        CreateColoredEmpowermentArrayCard(),
                        CreateColoredIronShieldCard(),
                        CreateColoredIronShieldCard(),
                        commander.SignatureCard,
                        commander.WeaknessCard
                    };
                    return new BattleLaunchData(commander, deck, BattleCardRules.MoraleDefault);
                }

                default:
                    return null;
            }
        }
    }
}
