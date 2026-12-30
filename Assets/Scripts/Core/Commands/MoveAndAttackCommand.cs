namespace FE.Core
{
    public sealed class MoveAndAttackCommand :
        IBattleCommand,
        IBattleHistoryCommand
    {
        public UnitId AttackerId { get; }
        public UnitId DefenderId { get; }
        public GridCoord Destination { get; }
        public int? EquipWeaponSlotIndex { get; }

        public MoveAndAttackCommand(
            UnitId attackerId,
            UnitId defenderId,
            GridCoord destination,
            int? equipWeaponSlotIndex = null)
        {
            AttackerId = attackerId;
            DefenderId = defenderId;
            Destination = destination;
            EquipWeaponSlotIndex = equipWeaponSlotIndex;
        }

        public BattleCommandHistoryDescriptor GetHistoryDescriptor()
        {
            return BattleCommandHistoryDescriptor.UnitAction(
                BattleHistoryActionType.Attack,
                AttackerId,
                DefenderId,
                Destination);
        }

        public BattleCommandResult Execute(BattleContext context)
        {
            if (context == null)
            {
                return BattleCommandResult.Failure(
                    "Battle context is null.");
            }

            BattleUnit attacker = context.Units.GetUnitById(AttackerId);
            BattleUnit defender = context.Units.GetUnitById(DefenderId);

            if (attacker == null || defender == null)
            {
                return BattleCommandResult.Failure(
                    "Attacker or defender does not exist.");
            }

            if (!attacker.IsOnBoard || !defender.IsOnBoard)
            {
                return BattleCommandResult.Failure(
                    "Both combatants must be on the board.");
            }

            if (attacker.Fac == defender.Fac)
            {
                return BattleCommandResult.Failure(
                    "Friendly units cannot attack each other.");
            }

            if (attacker.HasActed)
            {
                return BattleCommandResult.Failure(
                    $"Unit {AttackerId} has already acted.");
            }

            if (!context.Turns.CanFactionAct(attacker.Fac))
            {
                return BattleCommandResult.Failure(
                    $"Faction {attacker.Fac} cannot act during " +
                    $"{context.Turns.CurrentPhase}.");
            }

            if (!MovementQuery.TryCalculate(
                    attacker,
                    context.Map,
                    context.Units,
                    out MovementRange range))
            {
                return BattleCommandResult.Failure(
                    $"Could not calculate movement for unit {AttackerId}.");
            }

            if (!range.CanStopAt(Destination))
            {
                return BattleCommandResult.Failure(
                    $"Unit {AttackerId} cannot stop at {Destination}.");
            }

            int previousWeaponSlot = attacker.EquippedWeaponIndex;
            bool switchedWeapon = false;
            if (EquipWeaponSlotIndex.HasValue)
            {
                if (!attacker.CanEquipInventorySlot(EquipWeaponSlotIndex.Value))
                {
                    return BattleCommandResult.Failure(
                        $"Unit {AttackerId} cannot equip inventory slot {EquipWeaponSlotIndex.Value}.");
                }

                if (EquipWeaponSlotIndex.Value != previousWeaponSlot)
                {
                    attacker.TryEquipWeaponAt(EquipWeaponSlotIndex.Value);
                    switchedWeapon = true;
                }
            }

            if (!CombatForecastQuery.TryCalculate(
                    context,
                    attacker,
                    defender,
                    Destination,
                    out CombatForecastResult forecast))
            {
                if (switchedWeapon)
                {
                    attacker.TryEquipWeaponAt(previousWeaponSlot);
                }

                return BattleCommandResult.Failure(
                    $"Unit {AttackerId} cannot attack {DefenderId} " +
                    $"from {Destination}.");
            }

            if (attacker.CurGrid != Destination)
            {
                if (!MovementPathResolver.TryMoveAlongPathWithTraps(
                        context,
                        attacker,
                        range,
                        Destination,
                        out _,
                        out MovementTrapTriggerResult? trapTrigger,
                        attackAtDestination: true))
                {
                    if (switchedWeapon)
                    {
                        attacker.TryEquipWeaponAt(previousWeaponSlot);
                    }

                    return BattleCommandResult.Failure(
                        $"Unit {AttackerId} failed to move to {Destination}.");
                }

                if (context.MapEvents.BreachedGrid.HasValue)
                {
                    attacker.MarkActed();
                    return BattleCommandResult.Success();
                }

                if (trapTrigger.HasValue)
                {
                    if (switchedWeapon)
                    {
                        attacker.TryEquipWeaponAt(previousWeaponSlot);
                    }

                    attacker.MarkActed();
                    return BattleCommandResult.Success(trapTrigger.Value);
                }
            }

            if (attacker.IsBoss || defender.IsBoss)
                context.MapEvents.Trigger(Config.StageDialogueTriggerCfg.BossFirstCombat,
                    (attacker.IsBoss ? attacker : defender).CharacterConfigId);

            CombatAttackResult attackResult =
                CombatAttackResolver.Resolve(
                    context,
                    attacker,
                    defender,
                    forecast);

            // Include follow-ups, counters and hits absorbed entirely by a shield.
            foreach (CombatStrikeResult strike in attackResult.Strikes)
            {
                if (strike.Hit)
                    EnemyAiAggro.OnHit(context, strike.TargetId == defender.Id ? defender : attacker);
            }

            if (attacker.Fac == Faction.Player ||
                defender.Fac == Faction.Player)
            {
                context.Energy.Gain(context.Energy.Rules.CombatGain);
                context.Cards.NotifyMoraleEarned();

                if ((attacker.Fac == Faction.Player &&
                     attackResult.DefenderDefeated) ||
                    (defender.Fac == Faction.Player &&
                     attackResult.AttackerDefeated))
                {
                    context.Energy.Gain(context.Energy.Rules.KillBonusGain);
                }
            }

            attacker.MarkActed();
            return BattleCommandResult.Success(attackResult);
        }
    }
}
