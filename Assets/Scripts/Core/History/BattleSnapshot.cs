using System;
using System.Collections.ObjectModel;

namespace FE.Core
{
    public readonly struct BattleUnitState
    {
        public UnitId UnitId { get; }
        public int CurrentHP { get; }
        public int Shield { get; }
        public int TurnMovementBonus { get; }
        public GridCoord Grid { get; }
        public bool HasActed { get; }
        public WeaponProfile EquippedWeapon { get; }

        public BattleUnitState(
            UnitId unitId,
            int currentHP,
            GridCoord grid,
            bool hasActed,
            WeaponProfile equippedWeapon,
            int shield = 0,
            int turnMovementBonus = 0)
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

            if (turnMovementBonus < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(turnMovementBonus),
                    turnMovementBonus,
                    "Turn movement bonus cannot be negative.");
            }

            UnitId = unitId;
            CurrentHP = currentHP;
            Shield = shield;
            TurnMovementBonus = turnMovementBonus;
            Grid = grid;
            HasActed = hasActed;
            EquippedWeapon = equippedWeapon ??
                throw new ArgumentNullException(nameof(equippedWeapon));
        }
    }

    public sealed class BattleSnapshot
    {
        private readonly BattleUnitState[] unitStates;
        private readonly TerrainType[,] terrainTypes;

        public int MapWidth { get; }
        public int MapHeight { get; }
        public int TurnNumber { get; }
        public BattlePhase Phase { get; }
        public BattleOutcomeResult Outcome { get; }
        public BattleRandomState RandomState { get; }
        public BattleEnergySnapshot EnergyState { get; }
        public BattleCardSnapshot CardState { get; }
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
            BattleCardSnapshot cardState)
        {
            MapWidth = mapWidth;
            MapHeight = mapHeight;
            TurnNumber = turnNumber;
            Phase = phase;
            Outcome = outcome;
            RandomState = randomState;
            EnergyState = energyState;
            CardState = cardState ??
                throw new ArgumentNullException(nameof(cardState));
            this.unitStates = unitStates ??
                throw new ArgumentNullException(nameof(unitStates));
            this.terrainTypes = terrainTypes ??
                throw new ArgumentNullException(nameof(terrainTypes));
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
    }
}
