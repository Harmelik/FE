using System;
using System.Collections.ObjectModel;

namespace FE.Core
{
    public readonly struct BattleUnitState
    {
        public UnitId UnitId { get; }
        public int CurrentHP { get; }
        public int Shield { get; }
        public int PermanentShield { get; }
        public TimedValue[] TemporaryShields { get; }
        public int TurnMovementBonus { get; }
        public int PermanentMovementBonus { get; }
        public TimedValue[] TemporaryMovementBonuses { get; }
        public GridCoord Grid { get; }
        public bool IsEscaped { get; }
        public int? StolenChestId { get; }
        public bool WasAbandonedOnEscape { get; }
        public bool HasActed { get; }
        public bool HasCommittedMovement { get; }
        public WeaponProfile EquippedWeapon { get; }
        public InventoryItemEntry[] InventoryItems { get; }
        public int EquippedWeaponIndex { get; }
        public UnitStatusInstance[] Statuses { get; }
        public BattleUnitProgressionSnapshot? Progression { get; }
        public EnemyAiProfile AiProfile { get; }
        public bool IsAiAggroActivated { get; }
        public bool IsInRecoveryMode { get; }

        public BattleUnitState(
            UnitId unitId,
            int currentHP,
            GridCoord grid,
            bool hasActed,
            WeaponProfile equippedWeapon,
            int shield = 0,
            int turnMovementBonus = 0,
            int permanentShield = 0,
            TimedValue[] temporaryShields = null,
            int permanentMovementBonus = 0,
            TimedValue[] temporaryMovementBonuses = null,
            InventoryItemEntry[] inventoryItems = null,
            int equippedWeaponIndex = -1,
            UnitStatusInstance[] statuses = null,
            BattleUnitProgressionSnapshot? progression = null,
            EnemyAiProfile aiProfile = null,
            bool isAiAggroActivated = false,
            bool isInRecoveryMode = false,
            bool isEscaped = false,
            bool wasAbandonedOnEscape = false,
            bool hasCommittedMovement = false,
            int? stolenChestId = null)
        {
            if (currentHP < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(currentHP),
                    currentHP,
                    "HP cannot be negative.");
            }

            if (shield < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(shield),
                    shield,
                    "Shield cannot be negative.");
            }

            UnitId = unitId;
            CurrentHP = currentHP;
            Shield = shield;
            PermanentShield = permanentShield;
            TemporaryShields = temporaryShields ??
                (shield > 0 && permanentShield == 0
                    ? new[] { new TimedValue(shield, 1) }
                    : Array.Empty<TimedValue>());
            TurnMovementBonus = turnMovementBonus;
            PermanentMovementBonus = permanentMovementBonus;
            TemporaryMovementBonuses = temporaryMovementBonuses ??
                (turnMovementBonus > 0 && permanentMovementBonus == 0
                    ? new[] { new TimedValue(turnMovementBonus, 1) }
                    : Array.Empty<TimedValue>());
            Grid = grid;
            HasActed = hasActed;
            HasCommittedMovement = hasCommittedMovement;
            IsEscaped = isEscaped;
            StolenChestId = stolenChestId;
            WasAbandonedOnEscape = wasAbandonedOnEscape;
            EquippedWeapon = equippedWeapon ??
                throw new ArgumentNullException(nameof(equippedWeapon));
            InventoryItems = inventoryItems != null && inventoryItems.Length > 0
                ? (InventoryItemEntry[])inventoryItems.Clone()
                : Array.Empty<InventoryItemEntry>();
            EquippedWeaponIndex = equippedWeaponIndex;
            Statuses = statuses != null && statuses.Length > 0
                ? (UnitStatusInstance[])statuses.Clone()
                : Array.Empty<UnitStatusInstance>();
            Progression = progression;
            AiProfile = aiProfile ?? EnemyAiProfile.Default;
            IsAiAggroActivated = isAiAggroActivated;
            IsInRecoveryMode = isInRecoveryMode;
        }
    }

    public sealed class BattleSnapshot
    {
        private readonly BattleUnitState[] unitStates;
        private readonly TerrainType[,] terrainTypes;
        private readonly TemporaryTerrainOverride[] temporaryTerrains;
        private readonly TileOverlayInstance[] tileOverlays;

        internal BattleMapEventState MapEvents { get; }
        internal BattleProgressionGainEvent[] ProgressionEvents { get; }
        public int MapWidth { get; }
        public int MapHeight { get; }
        public int TurnNumber { get; }
        public BattlePhase Phase { get; }
        public BattleOutcomeResult Outcome { get; }
        public BattleRandomState RandomState { get; }
        public BattleEnergySnapshot EnergyState { get; }
        public BattleCardSnapshot CardState { get; }
        public BattleCounterSnapshot CounterState { get; }
        public EnemyAiDifficultyRules EnemyAiRules { get; }
        public ReadOnlyCollection<BattleUnitState> UnitStates { get; }

        internal BattleSnapshot(
            int mapWidth,
            int mapHeight,
            int turnNumber,
            BattlePhase phase,
            BattleOutcomeResult outcome,
            BattleRandomState randomState,
            BattleUnitState[] unitStates,
            TerrainType[,] terrainTypes,
            BattleEnergySnapshot energyState,
            BattleCardSnapshot cardState,
            TemporaryTerrainOverride[] temporaryTerrains = null,
            TileOverlayInstance[] tileOverlays = null,
            BattleCounterSnapshot counterState = null,
            EnemyAiDifficultyRules enemyAiRules = null,
            BattleMapEventState mapEvents = null,
            BattleProgressionGainEvent[] progressionEvents = null)
        {
            MapEvents = mapEvents;
            ProgressionEvents = progressionEvents ?? Array.Empty<BattleProgressionGainEvent>();
            MapWidth = mapWidth;
            MapHeight = mapHeight;
            TurnNumber = turnNumber;
            Phase = phase;
            Outcome = outcome;
            RandomState = randomState;
            EnergyState = energyState;
            CardState = cardState ??
                throw new ArgumentNullException(nameof(cardState));
            CounterState = counterState ?? BattleCounterSnapshot.Empty;
            EnemyAiRules = enemyAiRules ?? EnemyAiDifficultyRules.Hard;
            this.unitStates = unitStates ??
                throw new ArgumentNullException(nameof(unitStates));
            this.terrainTypes = terrainTypes ??
                throw new ArgumentNullException(nameof(terrainTypes));
            this.temporaryTerrains = temporaryTerrains ??
                Array.Empty<TemporaryTerrainOverride>();
            this.tileOverlays = tileOverlays ??
                Array.Empty<TileOverlayInstance>();
            UnitStates = Array.AsReadOnly(this.unitStates);
        }

        public TerrainType GetTerrainType(int x, int y)
        {
            if (x < 0 || y < 0 ||
                x >= MapWidth || y >= MapHeight)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(x),
                    "Terrain coordinate is outside the snapshot.");
            }

            return terrainTypes[x, y];
        }

        internal TerrainType[,] CaptureTerrainTypes()
        {
            return (TerrainType[,])terrainTypes.Clone();
        }

        internal TemporaryTerrainOverride[] CaptureTemporaryTerrains()
        {
            return temporaryTerrains.Length == 0
                ? Array.Empty<TemporaryTerrainOverride>()
                : (TemporaryTerrainOverride[])temporaryTerrains.Clone();
        }

        internal TileOverlayInstance[] CaptureTileOverlays()
        {
            return tileOverlays.Length == 0
                ? Array.Empty<TileOverlayInstance>()
                : (TileOverlayInstance[])tileOverlays.Clone();
        }
    }
}
