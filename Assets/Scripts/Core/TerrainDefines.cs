using System;

namespace FE.Core
{
    public enum MovementType
    {
        Foot,
        Flying
    }

    public enum TerrainType
    {
        Plain,
        EmpowermentArray,
        Forest,
        Mountain,
        Wall
    }

    public enum TileOverlayType
    {
        None,
        EmpowermentArray,
        Mist,
        Trap,
        Burning
    }

    /// <summary>
    /// Immutable tactical overlay rules layered on top of base terrain.
    /// </summary>
    public sealed class TileOverlayProfile
    {
        public TileOverlayType Type { get; }
        public string DisplayName { get; }
        public int PAtkBonus { get; }
        public int MAtkBonus { get; }
        public int PhyDefBonus { get; }
        public int MagicDefBonus { get; }
        public int PhysicalAvoidBonus { get; }
        public int MagicalAvoidBonus { get; }
        public bool IsHiddenToOpponents { get; }

        public TileOverlayProfile(
            TileOverlayType type,
            string displayName,
            int pAtkBonus = 0,
            int mAtkBonus = 0,
            int phyDefBonus = 0,
            int magicDefBonus = 0,
            int physicalAvoidBonus = 0,
            int magicalAvoidBonus = 0,
            bool isHiddenToOpponents = false)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                throw new ArgumentException(
                    "Tile overlay display name cannot be empty.",
                    nameof(displayName));
            }

            Type = type;
            DisplayName = displayName;
            PAtkBonus = pAtkBonus;
            MAtkBonus = mAtkBonus;
            PhyDefBonus = phyDefBonus;
            MagicDefBonus = magicDefBonus;
            PhysicalAvoidBonus = physicalAvoidBonus;
            MagicalAvoidBonus = magicalAvoidBonus;
            IsHiddenToOpponents = isHiddenToOpponents;
        }
    }

    public readonly struct TileOverlayInstance
    {
        public GridCoord Grid { get; }
        public TileOverlayType Type { get; }
        public Faction OwnerFaction { get; }
        /// <summary>
        /// Duration in player turns; values &lt;= 0 indicate permanent overlays.
        /// </summary>
        public int RemainingTurns { get; }
        public int Power { get; }
        public int SecondaryPower { get; }
        public bool IsPermanent => RemainingTurns <= 0;

        public TileOverlayInstance(
            GridCoord grid,
            TileOverlayType type,
            Faction ownerFaction = Faction.Player,
            int remainingTurns = 1,
            int power = 0,
            int secondaryPower = 0)
        {
            Grid = grid;
            Type = type;
            OwnerFaction = ownerFaction;
            RemainingTurns = remainingTurns;
            Power = power;
            SecondaryPower = secondaryPower;
        }

        public TileOverlayInstance WithRemainingTurns(int nextRemainingTurns)
        {
            return new TileOverlayInstance(
                Grid,
                Type,
                OwnerFaction,
                nextRemainingTurns,
                Power,
                SecondaryPower);
        }
    }

    public static class TileOverlayCatalog
    {
        private static readonly TileOverlayProfile None =
            new TileOverlayProfile(TileOverlayType.None, "无");

        private static readonly TileOverlayProfile EmpowermentArray =
            new TileOverlayProfile(
                TileOverlayType.EmpowermentArray,
                "强化阵",
                pAtkBonus: 3,
                mAtkBonus: 3,
                physicalAvoidBonus: 20,
                magicalAvoidBonus: 20);

        private static readonly TileOverlayProfile Mist =
            new TileOverlayProfile(
                TileOverlayType.Mist,
                "迷雾",
                physicalAvoidBonus: 30,
                magicalAvoidBonus: 0);

        private static readonly TileOverlayProfile Trap =
            new TileOverlayProfile(
                TileOverlayType.Trap,
                "陷阱",
                isHiddenToOpponents: true);

        private static readonly TileOverlayProfile Burning =
            new TileOverlayProfile(
                TileOverlayType.Burning,
                "燃烧");

        public static TileOverlayProfile Get(TileOverlayType type)
        {
            return type switch
            {
                TileOverlayType.None => None,
                TileOverlayType.EmpowermentArray => EmpowermentArray,
                TileOverlayType.Mist => Mist,
                TileOverlayType.Trap => Trap,
                TileOverlayType.Burning => Burning,
                _ => throw new ArgumentOutOfRangeException(
                    nameof(type),
                    type,
                    "Unknown tile overlay type.")
            };
        }
    }

    /// <summary>
    /// Immutable terrain rules used by movement and combat queries.
    /// </summary>
    public sealed class TerrainProfile
    {
        public TerrainType Type { get; }
        public string DisplayName { get; }
        public int MovementCost { get; }
        public bool WalkableByFoot { get; }
        public bool WalkableByFlying { get; }
        public int PAtkBonus { get; }
        public int MAtkBonus { get; }
        public int PhyDefBonus { get; }
        public int MagicDefBonus { get; }
        public int PhysicalAvoidBonus { get; }
        public int MagicalAvoidBonus { get; }
        public int AvoidBonus => PhysicalAvoidBonus;

        public TerrainProfile(
            TerrainType type,
            string displayName,
            int movementCost,
            bool walkableByFoot,
            bool walkableByFlying,
            int pAtkBonus = 0,
            int mAtkBonus = 0,
            int phyDefBonus = 0,
            int magicDefBonus = 0,
            int avoidBonus = 0,
            int? magicalAvoidBonus = null)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                throw new ArgumentException(
                    "Terrain display name cannot be empty.",
                    nameof(displayName));
            }

            if (movementCost <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(movementCost),
                    movementCost,
                    "Terrain movement cost must be greater than zero.");
            }

            int resolvedMagicAvoid = magicalAvoidBonus ?? avoidBonus;
            if (pAtkBonus < 0 ||
                mAtkBonus < 0 ||
                phyDefBonus < 0 ||
                magicDefBonus < 0 ||
                avoidBonus < 0 ||
                resolvedMagicAvoid < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(pAtkBonus),
                    "Terrain stat bonuses cannot be negative.");
            }

            Type = type;
            DisplayName = displayName;
            MovementCost = movementCost;
            WalkableByFoot = walkableByFoot;
            WalkableByFlying = walkableByFlying;
            PAtkBonus = pAtkBonus;
            MAtkBonus = mAtkBonus;
            PhyDefBonus = phyDefBonus;
            MagicDefBonus = magicDefBonus;
            PhysicalAvoidBonus = avoidBonus;
            MagicalAvoidBonus = resolvedMagicAvoid;
        }

        public bool CanEnter(MovementType movementType)
        {
            return movementType == MovementType.Flying
                ? WalkableByFlying
                : WalkableByFoot;
        }

        public int GetAttackBonus(DamageType damageType)
        {
            return damageType == DamageType.Magical
                ? MAtkBonus
                : PAtkBonus;
        }

        public int GetDefenseBonus(DamageType damageType)
        {
            return damageType == DamageType.Magical
                ? MagicDefBonus
                : PhyDefBonus;
        }

        public int GetAvoidBonus(DamageType damageType)
        {
            return damageType == DamageType.Magical
                ? MagicalAvoidBonus
                : PhysicalAvoidBonus;
        }

        public static TerrainProfile CombineWithOverlay(
            TerrainProfile baseTerrain,
            TileOverlayProfile overlay)
        {
            if (baseTerrain == null)
            {
                throw new ArgumentNullException(nameof(baseTerrain));
            }

            if (overlay == null || overlay.Type == TileOverlayType.None)
            {
                return baseTerrain;
            }

            TerrainType effectiveType =
                overlay.Type == TileOverlayType.EmpowermentArray
                    ? TerrainType.EmpowermentArray
                    : baseTerrain.Type;

            string combinedName;
            if (overlay.IsHiddenToOpponents)
            {
                combinedName = baseTerrain.DisplayName;
            }
            else if (baseTerrain.Type == TerrainType.Plain)
            {
                combinedName = overlay.DisplayName;
            }
            else
            {
                combinedName = $"{baseTerrain.DisplayName} · {overlay.DisplayName}";
            }

            return new TerrainProfile(
                effectiveType,
                combinedName,
                baseTerrain.MovementCost,
                baseTerrain.WalkableByFoot,
                baseTerrain.WalkableByFlying,
                baseTerrain.PAtkBonus + overlay.PAtkBonus,
                baseTerrain.MAtkBonus + overlay.MAtkBonus,
                baseTerrain.PhyDefBonus + overlay.PhyDefBonus,
                baseTerrain.MagicDefBonus + overlay.MagicDefBonus,
                baseTerrain.PhysicalAvoidBonus + overlay.PhysicalAvoidBonus,
                baseTerrain.MagicalAvoidBonus + overlay.MagicalAvoidBonus);
        }
    }

    public static class TerrainCatalog
    {
        private static readonly TerrainProfile Plain =
            new TerrainProfile(
                TerrainType.Plain,
                "平地",
                1,
                true,
                true);

        private static readonly TerrainProfile EmpowermentArray =
            new TerrainProfile(
                TerrainType.EmpowermentArray,
                "强化阵",
                1,
                true,
                true,
                pAtkBonus: 3,
                mAtkBonus: 3,
                avoidBonus: 20);

        private static readonly TerrainProfile Forest =
            new TerrainProfile(
                TerrainType.Forest,
                "森林",
                2,
                true,
                true,
                phyDefBonus: 1,
                magicDefBonus: 1,
                avoidBonus: 30);

        private static readonly TerrainProfile Mountain =
            new TerrainProfile(
                TerrainType.Mountain,
                "山地",
                1,
                false,
                true);

        private static readonly TerrainProfile Wall =
            new TerrainProfile(
                TerrainType.Wall,
                "墙壁",
                1,
                false,
                false);

        public static TerrainProfile Get(TerrainType type)
        {
            return type switch
            {
                TerrainType.Plain => Plain,
                TerrainType.EmpowermentArray => EmpowermentArray,
                TerrainType.Forest => Forest,
                TerrainType.Mountain => Mountain,
                TerrainType.Wall => Wall,
                _ => throw new ArgumentOutOfRangeException(
                    nameof(type),
                    type,
                    "Unknown terrain type.")
            };
        }
    }
}
