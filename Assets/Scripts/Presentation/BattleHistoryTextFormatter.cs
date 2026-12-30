using FE.Core;

namespace FE.Presentation
{
    public static class BattleHistoryTextFormatter
    {
        internal static bool TryDescribeMapAction(BattleHistoryEntry entry, out string action, out string location)
        {
            location = entry.Destination is GridCoord grid ? $"({grid.x}, {grid.y})" : string.Empty;
            action = entry.PrimaryActionType switch
            {
                BattleHistoryActionType.StealChest => "盗取宝箱",
                BattleHistoryActionType.RazeVillage => "摧毁村庄",
                BattleHistoryActionType.EnemyEscape => "从敌方逃跑点撤离",
                BattleHistoryActionType.Seize => "压制据点",
                BattleHistoryActionType.Escape => "撤离战场",
                BattleHistoryActionType.Interact => "探索据点",
                _ => null
            };
            if (!entry.InterruptedByTrap) return action != null;
            action ??= entry.PrimaryActionType switch
            {
                BattleHistoryActionType.PlayCard => "单位技",
                BattleHistoryActionType.Attack => "攻击",
                BattleHistoryActionType.HealAlly => "治疗",
                BattleHistoryActionType.UseItem => "使用道具",
                BattleHistoryActionType.Trade => "交换",
                _ => "移动"
            };
            action += "中断";
            location = "触发陷阱，停在" + location;
            return true;
        }

        public static string Format(
            BattleHistoryEntry entry,
            BattleContext context)
        {
            if (entry == null || context == null)
            {
                return string.Empty;
            }

            if (entry.Kind == BattleHistoryKind.PhaseTransition &&
                entry.PhaseTransition.HasValue)
            {
                BattlePhaseTransitionResult transition =
                    entry.PhaseTransition.Value;
                string phaseName =
                    transition.NewPhase == BattlePhase.EnemyPhase
                        ? "敌方阶段开始"
                        : "我方阶段开始";
                return $"第 {transition.NewTurnNumber} 回合 · {phaseName}";
            }

            if (entry.Kind == BattleHistoryKind.CardPlay &&
                entry.CardPlayResult.HasValue)
            {
                return FormatCardPlay(entry.CardPlayResult.Value, context);
            }

            string actorName = GetUnitName(
                context,
                entry.ActorUnitId);

            if (TryDescribeMapAction(entry, out string action, out string location))
                return $"{actorName} · {action}  {location}";

            switch (entry.PrimaryActionType)
            {
                case BattleHistoryActionType.Attack:
                    return FormatAttack(entry, context, actorName);

                case BattleHistoryActionType.Wait:
                    return FormatWait(entry, context, actorName);

                case BattleHistoryActionType.Equip:
                    return $"{actorName}更换装备";

                case BattleHistoryActionType.UseItem:
                    return FormatUseItem(entry, context, actorName);

                case BattleHistoryActionType.HealAlly:
                    return entry.HealAllyResult.HasValue
                        ? $"{actorName}治疗{GetUnitName(context, entry.TargetUnitId)}，回复{entry.HealAllyResult.Value.HealAmount}点生命"
                        : $"{actorName}治疗中断";

                default:
                    return $"{actorName}完成行动";
            }
        }

        private static string FormatAttack(
            BattleHistoryEntry entry,
            BattleContext context,
            string actorName)
        {
            string targetName = GetUnitName(
                context,
                entry.TargetUnitId);

            if (!entry.AttackResult.HasValue)
            {
                return $"{actorName}攻击{targetName}";
            }

            CombatAttackResult attack = entry.AttackResult.Value;
            string result;

            if (!attack.AttackerHit)
            {
                result = $"{actorName}攻击{targetName}未命中";
            }
            else
            {
                string atkTags = BuildAttackTags(attack.AttackerCritted, attack.AttackerFollowedUp);
                result =
                    $"{actorName}攻击{targetName}{atkTags}，" +
                    $"造成{attack.AttackerDamage}伤害";
            }

            if (attack.Countered)
            {
                string defTags = BuildAttackTags(attack.DefenderCritted, attack.DefenderFollowedUp);
                result += attack.DefenderHit
                    ? $"；受到{attack.DefenderDamage}伤害反击{defTags}"
                    : "；反击未命中";
            }

            if (attack.DefenderDefeated)
            {
                result += "，目标被击败";
            }
            else if (attack.AttackerDefeated)
            {
                result += "，攻击者被击败";
            }

            return result;
        }

        private static string FormatUseItem(
            BattleHistoryEntry entry,
            BattleContext context,
            string actorName)
        {
            if (!entry.ItemUseResult.HasValue)
            {
                return $"{actorName}使用道具";
            }

            UseConsumableResult item = entry.ItemUseResult.Value;
            string movePrefix = string.Empty;
            if (entry.ActorUnitId.HasValue)
            {
                foreach (BattleUnitState unitState in entry.BeforeState.UnitStates)
                {
                    if (unitState.UnitId == entry.ActorUnitId.Value)
                    {
                        if (unitState.Grid != item.Destination)
                        {
                            movePrefix = $"移动到({item.Destination.x},{item.Destination.y})后";
                        }

                        break;
                    }
                }
            }

            return $"{actorName}{movePrefix}使用【{item.ItemName}】，回复{item.HealAmount}点生命";
        }

        private static string FormatWait(
            BattleHistoryEntry entry,
            BattleContext context,
            string actorName)
        {
            if (!entry.Destination.HasValue ||
                !entry.ActorUnitId.HasValue)
            {
                return $"{actorName}待命";
            }

            BattleUnitState? beforeActor = null;
            foreach (BattleUnitState unitState in
                     entry.BeforeState.UnitStates)
            {
                if (unitState.UnitId == entry.ActorUnitId.Value)
                {
                    beforeActor = unitState;
                    break;
                }
            }

            if (beforeActor.HasValue &&
                beforeActor.Value.Grid != entry.Destination.Value)
            {
                GridCoord destination = entry.Destination.Value;
                return
                    $"{actorName}移动到({destination.x},{destination.y})后待命";
            }

            return $"{actorName}待命";
        }

        internal static string FormatCardEffects(CardPlayResult play)
        {
            int shield = 0, heal = 0, damage = 0;
            foreach (var hit in play.UnitHits)
            {
                if (hit.AppliedStatus == UnitStatusType.Shield) shield += hit.StatusAmount;
                heal += hit.HealApplied;
                damage += hit.DamageDealt;
            }
            if (play.EffectKind == CardEffectKind.GrantShield) shield = play.AppliedAmount;
            if (play.EffectKind == CardEffectKind.MagicDamageNoCounter) damage = play.AppliedAmount;
            if (play.EffectKind == CardEffectKind.GrantTurnMovement) return $"+{play.AppliedAmount} 移动";
            if (shield > 0 && heal > 0) return $"+{shield} 盾 · +{heal} HP";
            if (shield > 0) return $"+{shield} 盾";
            if (heal > 0) return $"+{heal} HP";
            return damage > 0 ? $"{damage} 伤" : string.Empty;
        }

        private static string FormatCardPlay(
            CardPlayResult play,
            BattleContext context)
        {
            string actor = play.CastMode == CardCastMode.CommanderTactic
                ? "指挥官"
                : GetUnitName(context, play.CasterUnitId);

            switch (play.EffectKind)
            {
                case CardEffectKind.SetTerrain:
                {
                    GridCoord grid = play.TargetGrid ?? default;
                    string terrainName = play.NewTerrain.HasValue
                        ? TerrainCatalog.Get(play.NewTerrain.Value).DisplayName
                        : "新地形";
                    return $"{actor}打出【{play.CardName}】，将({grid.x},{grid.y})改造为{terrainName}";
                }

                case CardEffectKind.GrantShield:
                    return $"{actor}打出【{play.CardName}】，为{GetUnitName(context, play.TargetUnitId)}附加{play.AppliedAmount}点护盾";

                case CardEffectKind.GrantTurnMovement:
                    return $"{actor}打出【{play.CardName}】，使{GetUnitName(context, play.TargetUnitId)}本回合移动+{play.AppliedAmount}";

                case CardEffectKind.MagicDamageNoCounter:
                {
                    string movePrefix = play.CasterDestination.HasValue
                        ? $"移动至({play.CasterDestination.Value.x},{play.CasterDestination.Value.y})后"
                        : string.Empty;
                    string summary =
                        $"{actor}{movePrefix}施放【{play.CardName}】，对{GetUnitName(context, play.TargetUnitId)}造成{play.AppliedAmount}伤害";
                    if (play.TargetDefeated)
                    {
                        summary += "，目标被击败";
                    }

                    return summary;
                }

                case CardEffectKind.Composable:
                {
                    string movePrefix = play.CasterDestination.HasValue
                        ? $"移动至({play.CasterDestination.Value.x},{play.CasterDestination.Value.y})后"
                        : string.Empty;
                    if (play.UnitHits != null && play.UnitHits.Count > 0)
                    {
                        string effects = FormatCardEffects(play);
                        string suffix = effects.Length > 0 ? $"（{effects}）" : string.Empty;
                        return $"{actor}{movePrefix}打出【{play.CardName}】{suffix}";
                    }

                    if (play.TargetGrid.HasValue)
                    {
                        GridCoord grid = play.TargetGrid.Value;
                        return $"{actor}{movePrefix}在({grid.x},{grid.y})打出【{play.CardName}】";
                    }

                    return $"{actor}{movePrefix}打出【{play.CardName}】";
                }

                default:
                    return $"{actor}打出【{play.CardName}】";
            }
        }

        private static string BuildAttackTags(bool critted, bool followedUp)
        {
            if (critted && followedUp) return "（暴击·追击）";
            if (critted) return "（暴击）";
            if (followedUp) return "（追击）";
            return string.Empty;
        }

        private static string GetUnitName(
            BattleContext context,
            UnitId? unitId)
        {
            if (!unitId.HasValue)
            {
                return "未知单位";
            }

            BattleUnit unit =
                context.Units.GetUnitById(unitId.Value);
            return unit != null ? unit.DisplayName : "未知单位";
        }
    }
}
