using System;
using System.Linq;
using System.Collections.Generic;

namespace FE.Core
{
    public static class BattleSnapshotService
    {
        public static BattleSnapshot Capture(BattleContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            IReadOnlyList<BattleUnit> units = context.Units.AllUnits;
            var unitStates = new BattleUnitState[units.Count];

            for (int i = 0; i < units.Count; i++)
            {
                BattleUnit unit = units[i];
                unitStates[i] = new BattleUnitState(
                    unit.Id,
                    unit.CurHP,
                    unit.CurGrid,
                    unit.HasActed,
                    unit.EquippedWeapon,
                    unit.Shield,
                    unit.TurnMovementBonus,
                    unit.PermanentShield,
                    unit.CaptureTemporaryShields(),
                    unit.PermanentMovementBonus,
                    unit.CaptureTemporaryMovementBonuses(),
                    unit.CaptureInventory(),
                    unit.EquippedWeaponIndex,
                    unit.CaptureStatuses(),
                    unit.CaptureProgressionSnapshot(),
                    unit.AiProfile,
                    unit.IsAiAggroActivated,
                    unit.IsInRecoveryMode,
                    unit.IsEscaped,
                    unit.WasAbandonedOnEscape,
                    unit.HasCommittedMovement,
                    unit.StolenChestId);
            }

            return new BattleSnapshot(
                context.Map.Width,
                context.Map.Height,
                context.Turns.TurnNumber,
                context.Turns.CurrentPhase,
                context.Turns.CurrentOutcome,
                context.BattleRandom.CaptureState(),
                unitStates,
                context.Map.CaptureTerrainTypes(),
                context.Energy.CaptureState(),
                context.Cards.CaptureState(),
                context.Map.CaptureTemporaryTerrains(),
                context.Map.CaptureOverlays(),
                context.Counters.CaptureState(),
                context.EnemyAiRules,
                new BattleMapEventState(context.MapEvents),
                context.CaptureProgressionEvents());
        }

        public static void Restore(
            BattleContext context,
            BattleSnapshot snapshot)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            var roster = Validate(context, snapshot);

            context.Map.RestoreTerrainTypes(
                snapshot.CaptureTerrainTypes(),
                snapshot.CaptureTemporaryTerrains(),
                snapshot.CaptureTileOverlays());

            foreach (BattleUnitState unitState in snapshot.UnitStates)
            {
                BattleUnit unit = roster[unitState.UnitId];
                unit.IsEscaped = unitState.IsEscaped;
                unit.SetStolenChest(context, unitState.StolenChestId);
                unit.HasCommittedMovement = unitState.HasCommittedMovement;
                unit.WasAbandonedOnEscape = unitState.WasAbandonedOnEscape;
                unit.RestoreState(
                    unitState.CurrentHP,
                    unitState.Grid,
                    unitState.HasActed,
                    unitState.EquippedWeapon,
                    unitState.PermanentShield,
                    unitState.TemporaryShields,
                    unitState.PermanentMovementBonus,
                    unitState.TemporaryMovementBonuses,
                    unitState.InventoryItems,
                    unitState.EquippedWeaponIndex,
                    unitState.Statuses,
                    unitState.Progression,
                    unitState.AiProfile,
                    unitState.IsAiAggroActivated,
                    unitState.IsInRecoveryMode);
            }

            context.Units.RestoreRoster(snapshot.UnitStates.Select(s => roster[s.UnitId]));
            context.MapEvents = new BattleMapEventState(snapshot.MapEvents);
            context.RestoreProgressionEvents(snapshot.ProgressionEvents);
            context.SetEnemyAiRules(snapshot.EnemyAiRules);
            context.Turns.RestoreState(
                snapshot.TurnNumber,
                snapshot.Phase,
                snapshot.Outcome);
            context.BattleRandom.RestoreState(
                snapshot.RandomState);
            context.Energy.RestoreState(
                snapshot.EnergyState);
            context.Cards.RestoreState(
                snapshot.CardState);
            context.Counters.RestoreState(
                snapshot.CounterState);
        }

        private static Dictionary<UnitId, BattleUnit> Validate(
            BattleContext context,
            BattleSnapshot snapshot)
        {
            if (context.Map.Width != snapshot.MapWidth ||
                context.Map.Height != snapshot.MapHeight)
            {
                throw new InvalidOperationException(
                    "Snapshot map dimensions do not match the battle.");
            }

            // Static units retain identity. Dynamic IDs may represent different waves on
            // another timeline, so rebuild them from the snapshot's own birth records.
            var spawned = context.MapEvents.Reinforcements.Where(r => r.SpawnedUnitId.HasValue)
                .ToDictionary(r => r.SpawnedUnitId.Value);
            var roster = context.Units.AllUnits.Where(u => !spawned.ContainsKey(u.Id)).ToDictionary(u => u.Id);
            foreach (var r in snapshot.MapEvents.Reinforcements)
            {
                if (!(r.SpawnedUnitId is UnitId id)) continue;
                var existing = spawned.TryGetValue(id, out var live) && live.Config == r.Config
                    ? context.Units.GetUnitById(id) : null;
                roster.Add(id, existing ?? BattleReinforcementService.CreateUnit(id, r.Config.Spawn, r.SpawnGrid));
            }
            if (roster.Count != snapshot.UnitStates.Count)
            {
                throw new InvalidOperationException(
                    "Snapshot unit count does not match the battle.");
            }

            var knownIds = new HashSet<UnitId>();
            var occupiedGrids = new HashSet<GridCoord>();

            foreach (BattleUnitState unitState in snapshot.UnitStates)
            {
                if (!knownIds.Add(unitState.UnitId))
                {
                    throw new InvalidOperationException(
                        $"Snapshot contains duplicate unit " +
                        $"{unitState.UnitId}.");
                }

                if (!roster.TryGetValue(unitState.UnitId, out BattleUnit unit))
                {
                    throw new InvalidOperationException(
                        $"Snapshot unit {unitState.UnitId} is missing.");
                }

                int maxAllowedHp = unitState.Progression.HasValue
                    ? unitState.Progression.Value.BaseStats.MaxHP
                    : unit.BaseStats.MaxHP;
                if (unitState.CurrentHP > maxAllowedHp)
                {
                    throw new InvalidOperationException(
                        $"Snapshot HP for {unitState.UnitId} is too high.");
                }

                if (!unit.UnitClass.CanEquip(
                        unitState.EquippedWeapon.Category))
                {
                    throw new InvalidOperationException(
                        $"Snapshot weapon for {unitState.UnitId} " +
                        "is invalid for its class.");
                }

                if (unitState.InventoryItems != null &&
                    unitState.InventoryItems.Length > 0)
                {
                    if (unitState.InventoryItems.Length > BattleUnit.MaxInventoryCapacity)
                    {
                        throw new InvalidOperationException(
                            $"Snapshot inventory for {unitState.UnitId} exceeds capacity.");
                    }

                    if (unitState.EquippedWeaponIndex >= 0)
                    {
                        if (unitState.EquippedWeaponIndex >= unitState.InventoryItems.Length ||
                            unitState.InventoryItems[unitState.EquippedWeaponIndex].Kind != BattleItemKind.Weapon ||
                            unitState.InventoryItems[unitState.EquippedWeaponIndex].Weapon == null ||
                            !unit.UnitClass.CanEquip(
                                unitState.InventoryItems[unitState.EquippedWeaponIndex].Weapon.Category))
                        {
                            throw new InvalidOperationException(
                                $"Snapshot equipped weapon slot for {unitState.UnitId} is invalid.");
                        }
                    }
                }

                if (!context.Map.IsInside(unitState.Grid))
                {
                    throw new InvalidOperationException(
                        $"Snapshot grid for {unitState.UnitId} is outside the map.");
                }

                if (unitState.CurrentHP > 0 && !unitState.IsEscaped &&
                    !occupiedGrids.Add(unitState.Grid))
                {
                    throw new InvalidOperationException(
                        $"Snapshot has multiple living units on " +
                        $"{unitState.Grid}.");
                }
            }

            bool outcomeMatchesPhase =
                snapshot.Phase == BattlePhase.BattleEnded
                    ? snapshot.Outcome.IsBattleEnded
                    : !snapshot.Outcome.IsBattleEnded;

            if (!outcomeMatchesPhase)
            {
                throw new InvalidOperationException(
                    "Snapshot phase and battle outcome are inconsistent.");
            }
            return roster;
        }
    }
}
