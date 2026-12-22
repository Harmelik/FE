using System;
using System.Collections.Generic;
using FE.Core;
using UnityEngine;

namespace FE.Presentation
{
    public readonly struct HD2DUnitSpriteFrames
    {
        public readonly Texture2D[] FrontIdle;
        public readonly Texture2D[] FrontWalk;
        public readonly Texture2D[] BackIdle;
        public readonly Texture2D[] BackWalk;

        public HD2DUnitSpriteFrames(
            Texture2D[] frontIdle,
            Texture2D[] frontWalk,
            Texture2D[] backIdle,
            Texture2D[] backWalk)
        {
            FrontIdle = frontIdle;
            FrontWalk = frontWalk;
            BackIdle = backIdle;
            BackWalk = backWalk;
        }
    }

    /// <summary>
    /// Cached procedural 32x32 Point-filtered pixel art generator for the HD-2D vertical slice.
    /// Zero external API cost; every texture uses FilterMode.Point and no mipmaps so pixel
    /// edges stay razor sharp under URP MSAA and tilt-shift DoF.
    /// </summary>
    public static class HD2DPixelArtCatalog
    {
        public const int TileResolution = 32;
        public const int UnitResolution = 32;

        private readonly struct UnitKey : IEquatable<UnitKey>
        {
            public readonly Faction Faction;
            public readonly WeaponCategory Weapon;
            public readonly bool IsLeader;

            public UnitKey(Faction faction, WeaponCategory weapon, bool isLeader)
            {
                Faction = faction;
                Weapon = weapon;
                IsLeader = isLeader;
            }

            public bool Equals(UnitKey other) =>
                Faction == other.Faction &&
                Weapon == other.Weapon &&
                IsLeader == other.IsLeader;

            public override bool Equals(object obj) => obj is UnitKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = (int)Faction * 397;
                    h ^= (int)Weapon * 31;
                    h ^= IsLeader ? 7 : 0;
                    return h;
                }
            }
        }

        private static readonly Dictionary<TerrainType, (Texture2D albedo, Texture2D normal)> terrainCache = new();
        private static readonly Dictionary<UnitKey, HD2DUnitSpriteFrames> unitCache = new();
        private static (Texture2D albedo, Texture2D normal)? treeCanopyCache;
        private static (Texture2D albedo, Texture2D normal)? treeTrunkCache;
        private static (Texture2D albedo, Texture2D normal)? strongholdCache;

        public static void GetTerrainTextures(
            TerrainType type,
            out Texture2D albedo,
            out Texture2D normalMap)
        {
            if (terrainCache.TryGetValue(type, out var cached) &&
                cached.albedo != null &&
                cached.normal != null)
            {
                albedo = cached.albedo;
                normalMap = cached.normal;
                return;
            }

            float[,] height = new float[TileResolution, TileResolution];
            Color32[] pixels = new Color32[TileResolution * TileResolution];

            switch (type)
            {
                case TerrainType.Forest:
                    BuildForestFloorTile(pixels, height);
                    break;
                case TerrainType.Mountain:
                    BuildMountainRockTile(pixels, height);
                    break;
                case TerrainType.Wall:
                    BuildWallMasonryTile(pixels, height);
                    break;
                case TerrainType.EmpowermentArray:
                    BuildEmpowermentTile(pixels, height);
                    break;
                case TerrainType.Plain:
                default:
                    BuildPlainGrassTile(pixels, height);
                    break;
            }

            albedo = CreatePointTexture($"HD2D_Terrain_{type}_Albedo", TileResolution, pixels, isLinear: false, wrap: TextureWrapMode.Repeat);
            normalMap = CreateNormalMapFromHeight($"HD2D_Terrain_{type}_Normal", TileResolution, height, strength: type == TerrainType.Wall ? 2.6f : 1.8f);
            terrainCache[type] = (albedo, normalMap);
        }

        public static void GetTreeCanopyTextures(out Texture2D albedo, out Texture2D normalMap)
        {
            if (treeCanopyCache.HasValue && treeCanopyCache.Value.albedo != null && treeCanopyCache.Value.normal != null)
            {
                albedo = treeCanopyCache.Value.albedo;
                normalMap = treeCanopyCache.Value.normal;
                return;
            }

            float[,] height = new float[TileResolution, TileResolution];
            Color32[] pixels = new Color32[TileResolution * TileResolution];
            BuildTreeCanopyTile(pixels, height);

            albedo = CreatePointTexture("HD2D_TreeCanopy_Albedo", TileResolution, pixels, isLinear: false, wrap: TextureWrapMode.Repeat);
            normalMap = CreateNormalMapFromHeight("HD2D_TreeCanopy_Normal", TileResolution, height, strength: 2.2f);
            treeCanopyCache = (albedo, normalMap);
        }

        public static void GetTreeTrunkTextures(out Texture2D albedo, out Texture2D normalMap)
        {
            if (treeTrunkCache.HasValue && treeTrunkCache.Value.albedo != null && treeTrunkCache.Value.normal != null)
            {
                albedo = treeTrunkCache.Value.albedo;
                normalMap = treeTrunkCache.Value.normal;
                return;
            }

            float[,] height = new float[TileResolution, TileResolution];
            Color32[] pixels = new Color32[TileResolution * TileResolution];
            BuildTreeTrunkTile(pixels, height);

            albedo = CreatePointTexture("HD2D_TreeTrunk_Albedo", TileResolution, pixels, isLinear: false, wrap: TextureWrapMode.Repeat);
            normalMap = CreateNormalMapFromHeight("HD2D_TreeTrunk_Normal", TileResolution, height, strength: 2.0f);
            treeTrunkCache = (albedo, normalMap);
        }

        public static void GetStrongholdTextures(out Texture2D albedo, out Texture2D normalMap)
        {
            if (strongholdCache.HasValue && strongholdCache.Value.albedo != null && strongholdCache.Value.normal != null)
            {
                albedo = strongholdCache.Value.albedo;
                normalMap = strongholdCache.Value.normal;
                return;
            }

            float[,] height = new float[TileResolution, TileResolution];
            Color32[] pixels = new Color32[TileResolution * TileResolution];
            BuildStrongholdTile(pixels, height);

            albedo = CreatePointTexture("HD2D_Terrain_Stronghold_Albedo", TileResolution, pixels, isLinear: false, wrap: TextureWrapMode.Repeat);
            normalMap = CreateNormalMapFromHeight("HD2D_Terrain_Stronghold_Normal", TileResolution, height, strength: 1.8f);
            strongholdCache = (albedo, normalMap);
        }

        public static HD2DUnitSpriteFrames GetProceduralUnitSpriteFrames(
            Faction faction,
            WeaponCategory weapon,
            bool isLeader)
        {
            var key = new UnitKey(faction, weapon, isLeader);
            if (unitCache.TryGetValue(key, out HD2DUnitSpriteFrames cached) &&
                cached.FrontIdle != null && cached.FrontIdle.Length > 0 && cached.FrontIdle[0] != null)
            {
                return cached;
            }

            Texture2D[] frontIdle = new Texture2D[4];
            Texture2D[] frontWalk = new Texture2D[4];
            Texture2D[] backIdle = new Texture2D[4];
            Texture2D[] backWalk = new Texture2D[4];

            string prefix = $"HD2D_Unit_{faction}_{weapon}_{(isLeader ? "Lead" : "Std")}";
            for (int f = 0; f < 4; f++)
            {
                frontIdle[f] = BuildUnitFrame($"{prefix}_FI_{f}", faction, weapon, isLeader, isBack: false, isWalk: false, frameIndex: f);
                frontWalk[f] = BuildUnitFrame($"{prefix}_FW_{f}", faction, weapon, isLeader, isBack: false, isWalk: true, frameIndex: f);
                backIdle[f] = BuildUnitFrame($"{prefix}_BI_{f}", faction, weapon, isLeader, isBack: true, isWalk: false, frameIndex: f);
                backWalk[f] = BuildUnitFrame($"{prefix}_BW_{f}", faction, weapon, isLeader, isBack: true, isWalk: true, frameIndex: f);
            }

            var frames = new HD2DUnitSpriteFrames(frontIdle, frontWalk, backIdle, backWalk);
            unitCache[key] = frames;
            return frames;
        }

        #region Terrain Builders

        private static void BuildPlainGrassTile(Color32[] pixels, float[,] height)
        {
            Color32 g0 = Hex(0x557E43);
            Color32 g1 = Hex(0x63904B);
            Color32 g2 = Hex(0x73A357);
            Color32 g3 = Hex(0x84B361);
            Color32 soil = Hex(0x7B6C4D);
            Color32 flowerA = Hex(0xF6E4A1);
            Color32 flowerB = Hex(0xFFFFFF);

            for (int y = 0; y < TileResolution; y++)
            {
                for (int x = 0; x < TileResolution; x++)
                {
                    int h = Hash(x, y, 11);
                    Color32 c = (h % 7 == 0) ? g2 : (h % 3 == 0) ? g0 : g1;
                    float z = 0.50f + ((h & 15) / 15f) * 0.14f;

                    // Subtle grass blade tufts
                    if ((h % 19 == 0) && y + 1 < TileResolution)
                    {
                        c = g3;
                        z = 0.72f;
                    }
                    else if (h % 37 == 0)
                    {
                        c = soil;
                        z = 0.36f;
                    }
                    else if (h % 83 == 0 && x > 3 && x < 28 && y > 3 && y < 28)
                    {
                        c = (h % 2 == 0) ? flowerA : flowerB;
                        z = 0.80f;
                    }

                    // Delicate single-sided tactical grid hairline so adjacent tiles never double-thicken.
                    if (x == 0 || y == 0)
                    {
                        c = Darken(c, 0.91f);
                        z = 0.48f;
                    }

                    SetTilePixel(pixels, height, x, y, c, z);
                }
            }
        }

        private static void BuildForestFloorTile(Color32[] pixels, float[,] height)
        {
            Color32 moss0 = Hex(0x2F5230);
            Color32 moss1 = Hex(0x3B6437);
            Color32 moss2 = Hex(0x497641);
            Color32 dirt = Hex(0x52402C);
            Color32 leaf = Hex(0x7B5E34);

            for (int y = 0; y < TileResolution; y++)
            {
                for (int x = 0; x < TileResolution; x++)
                {
                    int h = Hash(x, y, 29);
                    Color32 c = (h % 5 == 0) ? moss0 : (h % 4 == 0) ? moss2 : moss1;
                    float z = 0.45f + ((h & 7) / 7f) * 0.18f;

                    if (h % 13 == 0)
                    {
                        c = dirt;
                        z = 0.30f;
                    }
                    else if (h % 29 == 0)
                    {
                        c = leaf;
                        z = 0.66f;
                    }

                    if (x == 0 || y == 0)
                    {
                        c = Darken(c, 0.90f);
                        z = 0.42f;
                    }

                    SetTilePixel(pixels, height, x, y, c, z);
                }
            }
        }

        private static void BuildMountainRockTile(Color32[] pixels, float[,] height)
        {
            Color32 r0 = Hex(0x4A443E);
            Color32 r1 = Hex(0x635B52);
            Color32 r2 = Hex(0x7C7368);
            Color32 r3 = Hex(0x9A9083);

            for (int y = 0; y < TileResolution; y++)
            {
                for (int x = 0; x < TileResolution; x++)
                {
                    int strata = (y + ((Hash(x / 3, 1, 53) & 3) - 1)) % 8;
                    int h = Hash(x, y, 47);
                    Color32 c;
                    float z;

                    if (strata == 0)
                    {
                        c = r0;
                        z = 0.20f;
                    }
                    else if (strata == 6 || strata == 7)
                    {
                        c = (h % 3 == 0) ? r3 : r2;
                        z = 0.85f;
                    }
                    else
                    {
                        c = (h % 4 == 0) ? r2 : r1;
                        z = 0.56f + ((h & 3) * 0.05f);
                    }

                    if ((x + y * 2) % 15 == 0 && h % 2 == 0)
                    {
                        c = r0;
                        z = 0.16f;
                    }

                    SetTilePixel(pixels, height, x, y, c, z);
                }
            }
        }

        private static void BuildWallMasonryTile(Color32[] pixels, float[,] height)
        {
            Color32 mortar = Hex(0x2F2F34);
            Color32 s0 = Hex(0x5B5A5F);
            Color32 s1 = Hex(0x717076);
            Color32 s2 = Hex(0x88868D);
            Color32 moss = Hex(0x4B6242);

            for (int y = 0; y < TileResolution; y++)
            {
                int row = y / 8;
                int localY = y % 8;
                int xOffset = (row % 2 == 0) ? 0 : 8;

                for (int x = 0; x < TileResolution; x++)
                {
                    int shiftedX = (x + xOffset) % TileResolution;
                    int localX = shiftedX % 16;
                    int brickHash = Hash(shiftedX / 16, row, 71);
                    int n = Hash(x, y, 73);

                    if (localY == 0 || localX == 0)
                    {
                        SetTilePixel(pixels, height, x, y, mortar, 0.12f);
                        continue;
                    }

                    Color32 baseCol = (brickHash % 3 == 0) ? s0 : (brickHash % 3 == 1) ? s1 : s2;
                    if (localY == 7 || localX == 1)
                    {
                        baseCol = Brighten(baseCol, 1.15f);
                        SetTilePixel(pixels, height, x, y, baseCol, 0.90f);
                    }
                    else if (localY == 1 || localX == 15)
                    {
                        baseCol = Darken(baseCol, 0.80f);
                        SetTilePixel(pixels, height, x, y, baseCol, 0.42f);
                    }
                    else
                    {
                        if (n % 17 == 0) baseCol = Darken(baseCol, 0.90f);
                        if (y < 5 && n % 7 == 0) baseCol = moss;
                        SetTilePixel(pixels, height, x, y, baseCol, 0.68f + ((n & 3) * 0.04f));
                    }
                }
            }
        }

        private static void BuildStrongholdTile(Color32[] pixels, float[,] height)
        {
            Color32 stone0 = Hex(0x8D744E);
            Color32 stone1 = Hex(0xA6895E);
            Color32 stone2 = Hex(0xBD9E6F);
            Color32 gold = Hex(0xDFBC65);
            Color32 groove = Hex(0x52422B);

            for (int y = 0; y < TileResolution; y++)
            {
                for (int x = 0; x < TileResolution; x++)
                {
                    int h = Hash(x, y, 89);
                    int edge = Mathf.Min(Mathf.Min(x, TileResolution - 1 - x), Mathf.Min(y, TileResolution - 1 - y));
                    int distCenter = Mathf.Abs(x - 15) + Mathf.Abs(y - 15);

                    Color32 c = (h % 5 == 0) ? stone0 : (h % 4 == 0) ? stone2 : stone1;
                    float z = 0.60f;

                    if (edge == 0 || edge == 3)
                    {
                        c = groove;
                        z = 0.22f;
                    }
                    else if (edge == 1 || edge == 2)
                    {
                        c = stone2;
                        z = 0.88f;
                    }
                    else if (edge == 4)
                    {
                        c = gold;
                        z = 0.92f;
                    }
                    else if (distCenter == 6 || distCenter == 7)
                    {
                        c = gold;
                        z = 0.95f;
                    }
                    else if (distCenter < 6)
                    {
                        c = Hex(0x7C6542);
                        z = 0.48f;
                    }

                    SetTilePixel(pixels, height, x, y, c, z);
                }
            }
        }

        private static void BuildEmpowermentTile(Color32[] pixels, float[,] height)
        {
            Color32 slate0 = Hex(0x28364A);
            Color32 slate1 = Hex(0x364962);
            Color32 runeCyan = Hex(0x6CEEFF);
            Color32 runeGold = Hex(0xF5D275);

            for (int y = 0; y < TileResolution; y++)
            {
                for (int x = 0; x < TileResolution; x++)
                {
                    int h = Hash(x, y, 97);
                    float dx = x - 15.5f;
                    float dy = y - 15.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    int manh = Mathf.Abs(x - 15) + Mathf.Abs(y - 15);

                    Color32 c = (h % 4 == 0) ? slate0 : slate1;
                    float z = 0.55f;

                    if (Mathf.Abs(r - 11f) < 1.1f || Mathf.Abs(r - 6f) < 0.9f)
                    {
                        c = runeCyan;
                        z = 0.92f;
                    }
                    else if (manh <= 3 || ((Mathf.Abs(dx) < 1.0f || Mathf.Abs(dy) < 1.0f) && r < 11f))
                    {
                        c = runeGold;
                        z = 0.95f;
                    }
                    else if (x == 0 || y == 0 || x == 31 || y == 31)
                    {
                        c = Hex(0x1B2533);
                        z = 0.25f;
                    }

                    SetTilePixel(pixels, height, x, y, c, z);
                }
            }
        }

        private static void BuildTreeCanopyTile(Color32[] pixels, float[,] height)
        {
            Color32 c0 = Hex(0x1E4226);
            Color32 c1 = Hex(0x2D5E33);
            Color32 c2 = Hex(0x3F7A40);
            Color32 c3 = Hex(0x5B9B4E);

            for (int y = 0; y < TileResolution; y++)
            {
                for (int x = 0; x < TileResolution; x++)
                {
                    int cluster = Hash(x / 2, y / 2, 131);
                    int fine = Hash(x, y, 137);
                    int pick = (cluster + (fine & 1)) % 4;
                    Color32 c = pick == 0 ? c0 : pick == 1 ? c1 : pick == 2 ? c2 : c3;
                    float z = pick == 0 ? 0.25f : pick == 1 ? 0.50f : pick == 2 ? 0.72f : 0.92f;
                    SetTilePixel(pixels, height, x, y, c, z);
                }
            }
        }

        private static void BuildTreeTrunkTile(Color32[] pixels, float[,] height)
        {
            Color32 b0 = Hex(0x3E281B);
            Color32 b1 = Hex(0x573A26);
            Color32 b2 = Hex(0x6E4B31);

            for (int y = 0; y < TileResolution; y++)
            {
                for (int x = 0; x < TileResolution; x++)
                {
                    int stripe = (x + (Hash(x, y / 3, 149) & 1)) % 4;
                    Color32 c = stripe == 0 ? b0 : stripe == 3 ? b2 : b1;
                    float z = stripe == 0 ? 0.25f : stripe == 3 ? 0.80f : 0.55f;
                    SetTilePixel(pixels, height, x, y, c, z);
                }
            }
        }

        private static void SetTilePixel(Color32[] pixels, float[,] height, int x, int y, Color32 color, float h)
        {
            pixels[y * TileResolution + x] = color;
            height[x, y] = h;
        }

        #endregion

        #region Unit Pixel Sprite Builder

        private static Texture2D BuildUnitFrame(
            string name,
            Faction faction,
            WeaponCategory weapon,
            bool isLeader,
            bool isBack,
            bool isWalk,
            int frameIndex)
        {
            Color32[] buf = new Color32[UnitResolution * UnitResolution];
            Color32 outline = Hex(0x16141C);
            Color32 skin = Hex(0xF0C7A0);
            Color32 skinShade = Hex(0xD39E76);
            Color32 eye = Hex(0x1B1F2E);
            Color32 boot = Hex(0x3E2C22);

            bool isPlayer = faction == Faction.Player;
            Color32 hair = isPlayer ? Hex(0x3D2E4A) : Hex(0x2E2424);
            Color32 hairHi = isPlayer ? Hex(0x644E78) : Hex(0x524141);
            Color32 tunic = isPlayer ? Hex(0x2F66B8) : Hex(0xA82E3A);
            Color32 tunicDark = isPlayer ? Hex(0x1D407A) : Hex(0x6E1B24);
            Color32 armor = isPlayer ? Hex(0xCFD8E3) : Hex(0x47454D);
            Color32 trim = isPlayer ? Hex(0xE8BE5E) : Hex(0xC98D4B);
            Color32 cape = isPlayer ? Hex(0x1B7B8C) : Hex(0x5A1C2A);
            Color32 capeShade = isPlayer ? Hex(0x115260) : Hex(0x3B101A);
            Color32 wood = Hex(0x754D2B);
            Color32 steel = Hex(0xDDE6F0);
            Color32 steelDark = Hex(0x8FA0B5);
            Color32 arcane = Hex(0x66EEFF);

            int bobY = isWalk ? ((frameIndex == 1 || frameIndex == 3) ? 1 : 0) : ((frameIndex >= 2) ? 1 : 0);
            int leftLegY = 0;
            int rightLegY = 0;
            int leftLegX = 0;
            int rightLegX = 0;
            int capeSway = 0;
            if (isWalk)
            {
                switch (frameIndex)
                {
                    case 0: leftLegY = 1; leftLegX = -1; rightLegY = 0; capeSway = -1; break;
                    case 1: leftLegY = 0; rightLegY = 0; capeSway = 0; break;
                    case 2: leftLegY = 0; rightLegY = 1; rightLegX = 1; capeSway = 1; break;
                    case 3: leftLegY = 0; rightLegY = 0; capeSway = 0; break;
                }
            }
            else
            {
                capeSway = frameIndex == 1 ? 1 : (frameIndex == 3 ? -1 : 0);
            }

            // Ground soft contact anchor drawn transparent (real shadow comes from ShadowCaster!).
            // Boots & legs (y = 2..7)
            FillRect(buf, 11 + leftLegX, 2 + leftLegY, 14 + leftLegX, 4 + leftLegY, boot);
            FillRect(buf, 17 + rightLegX, 2 + rightLegY, 20 + rightLegX, 4 + rightLegY, boot);
            FillRect(buf, 12 + leftLegX, 5 + leftLegY, 14 + leftLegX, 7 + bobY, tunicDark);
            FillRect(buf, 17 + rightLegX, 5 + rightLegY, 19 + rightLegX, 7 + bobY, tunicDark);

            // Cape behind body on front view
            if (!isBack)
            {
                FillRect(buf, 9 + capeSway, 5 + bobY, 11, 14 + bobY, capeShade);
                FillRect(buf, 20, 5 + bobY, 22 + capeSway, 14 + bobY, capeShade);
            }

            // Torso / tunic (y = 7..15)
            FillRect(buf, 10, 7 + bobY, 21, 15 + bobY, tunic);
            FillRect(buf, 10, 7 + bobY, 21, 8 + bobY, trim);
            FillRect(buf, 10, 13 + bobY, 21, 15 + bobY, armor);
            FillRect(buf, 14, 7 + bobY, 17, 13 + bobY, tunicDark);
            // Chest crest / belt buckle
            SetPx(buf, 15, 8 + bobY, trim);
            SetPx(buf, 16, 8 + bobY, trim);
            if (!isBack)
            {
                SetPx(buf, 15, 11 + bobY, trim);
                SetPx(buf, 16, 12 + bobY, trim);
                SetPx(buf, 15, 12 + bobY, trim);
                SetPx(buf, 16, 11 + bobY, trim);
            }

            // Back view full flowing cape
            if (isBack)
            {
                FillRect(buf, 9, 5 + bobY, 22, 15 + bobY, cape);
                FillRect(buf, 10, 5 + bobY, 12, 14 + bobY, capeShade);
                FillRect(buf, 19, 5 + bobY, 21, 14 + bobY, capeShade);
                FillRect(buf, 10 + capeSway, 4 + bobY, 21 + capeSway, 5 + bobY, trim);
                // Shoulder clasp
                FillRect(buf, 10, 14 + bobY, 21, 15 + bobY, trim);
            }

            // Shoulders / arms
            FillRect(buf, 8, 10 + bobY, 10, 14 + bobY, armor);
            FillRect(buf, 21, 10 + bobY, 23, 14 + bobY, armor);
            FillRect(buf, 8, 9 + bobY, 9, 10 + bobY, skin);
            FillRect(buf, 22, 9 + bobY, 23, 10 + bobY, skin);

            // Head (y = 16..24) — 2.5-head chibi silhouette
            FillRect(buf, 10, 16 + bobY, 21, 23 + bobY, isBack ? hair : skin);
            if (!isBack)
            {
                FillRect(buf, 10, 16 + bobY, 21, 17 + bobY, skinShade);
                // Eyes
                SetPx(buf, 13, 19 + bobY, eye);
                SetPx(buf, 13, 20 + bobY, eye);
                SetPx(buf, 18, 19 + bobY, eye);
                SetPx(buf, 18, 20 + bobY, eye);
                // Soft blush
                SetPx(buf, 12, 18 + bobY, Hex(0xE89B8B));
                SetPx(buf, 19, 18 + bobY, Hex(0xE89B8B));
                // Hair cap & sidebangs
                FillRect(buf, 9, 22 + bobY, 22, 25 + bobY, hair);
                FillRect(buf, 10, 25 + bobY, 21, 26 + bobY, hairHi);
                FillRect(buf, 9, 19 + bobY, 10, 22 + bobY, hair);
                FillRect(buf, 21, 19 + bobY, 22, 22 + bobY, hair);
                FillRect(buf, 13, 22 + bobY, 18, 22 + bobY, hairHi);
            }
            else
            {
                FillRect(buf, 9, 16 + bobY, 22, 25 + bobY, hair);
                FillRect(buf, 10, 25 + bobY, 21, 26 + bobY, hairHi);
                FillRect(buf, 11, 17 + bobY, 20, 20 + bobY, Darken(hair, 0.85f));
                FillRect(buf, 12, 22 + bobY, 19, 23 + bobY, hairHi);
            }

            // Commander / Boss golden crown
            if (isLeader)
            {
                FillRect(buf, 11, 26 + bobY, 20, 27 + bobY, trim);
                SetPx(buf, 11, 28 + bobY, trim);
                SetPx(buf, 12, 28 + bobY, trim);
                SetPx(buf, 15, 28 + bobY, Hex(0xFFF1A8));
                SetPx(buf, 16, 28 + bobY, Hex(0xFFF1A8));
                SetPx(buf, 15, 29 + bobY, Hex(0xFFF1A8));
                SetPx(buf, 19, 28 + bobY, trim);
                SetPx(buf, 20, 28 + bobY, trim);
                SetPx(buf, 15, 26 + bobY, isPlayer ? Hex(0x52E2FF) : Hex(0xFF5263));
            }

            // Weapon silhouette (drawn on right side so horizontal flip aligns cleanly)
            DrawUnitWeapon(buf, weapon, bobY, wood, steel, steelDark, trim, arcane);

            // Clean 1px outer silhouette outline
            ApplyOutline(buf, outline);

            return CreatePointTexture(name, UnitResolution, buf, isLinear: false, wrap: TextureWrapMode.Clamp);
        }

        private static void DrawUnitWeapon(
            Color32[] buf,
            WeaponCategory weapon,
            int bobY,
            Color32 wood,
            Color32 steel,
            Color32 steelDark,
            Color32 trim,
            Color32 arcane)
        {
            switch (weapon)
            {
                case WeaponCategory.Sword:
                    FillRect(buf, 23, 10 + bobY, 27, 10 + bobY, trim); // crossguard
                    SetPx(buf, 25, 8 + bobY, wood);
                    SetPx(buf, 25, 9 + bobY, wood);
                    for (int i = 0; i < 10; i++)
                    {
                        SetPx(buf, 25 + (i / 3), 11 + i + bobY, steel);
                        SetPx(buf, 26 + (i / 3), 11 + i + bobY, steelDark);
                    }
                    break;

                case WeaponCategory.Lance:
                    for (int y = 4; y <= 23; y++)
                    {
                        SetPx(buf, 25, y + bobY, wood);
                    }
                    FillRect(buf, 24, 24 + bobY, 26, 26 + bobY, steel);
                    SetPx(buf, 25, 27 + bobY, steel);
                    SetPx(buf, 25, 28 + bobY, steel);
                    SetPx(buf, 25, 23 + bobY, trim);
                    break;

                case WeaponCategory.Axe:
                    for (int y = 5; y <= 20; y++)
                    {
                        SetPx(buf, 25, y + bobY, wood);
                    }
                    FillRect(buf, 26, 17 + bobY, 29, 22 + bobY, steelDark);
                    FillRect(buf, 28, 16 + bobY, 29, 23 + bobY, steel);
                    SetPx(buf, 25, 21 + bobY, steelDark);
                    break;

                case WeaponCategory.Bow:
                    SetPx(buf, 24, 18 + bobY, wood);
                    SetPx(buf, 25, 17 + bobY, wood);
                    SetPx(buf, 26, 15 + bobY, wood);
                    SetPx(buf, 26, 16 + bobY, wood);
                    SetPx(buf, 26, 13 + bobY, wood);
                    SetPx(buf, 26, 14 + bobY, wood);
                    SetPx(buf, 25, 11 + bobY, wood);
                    SetPx(buf, 26, 12 + bobY, wood);
                    SetPx(buf, 24, 10 + bobY, wood);
                    // String
                    for (int y = 11; y <= 17; y++) SetPx(buf, 23, y + bobY, steel);
                    // Arrow tip
                    SetPx(buf, 27, 14 + bobY, steel);
                    SetPx(buf, 28, 14 + bobY, steel);
                    break;

                case WeaponCategory.Tome:
                    FillRect(buf, 23, 11 + bobY, 28, 16 + bobY, Hex(0x52345E));
                    FillRect(buf, 24, 12 + bobY, 27, 15 + bobY, Hex(0xEFE3C8));
                    SetPx(buf, 25, 13 + bobY, arcane);
                    SetPx(buf, 26, 14 + bobY, arcane);
                    SetPx(buf, 26, 18 + bobY, arcane);
                    SetPx(buf, 27, 19 + bobY, Hex(0xFFFFFF));
                    break;

                case WeaponCategory.Crossbow:
                    // Wooden stock + horizontal steel prod + bolt tip
                    FillRect(buf, 20, 11 + bobY, 26, 12 + bobY, wood);
                    FillRect(buf, 25, 10 + bobY, 26, 14 + bobY, steelDark);
                    SetPx(buf, 26, 9 + bobY, steel);
                    SetPx(buf, 26, 15 + bobY, steel);
                    SetPx(buf, 27, 12 + bobY, steel);
                    SetPx(buf, 28, 12 + bobY, trim);
                    break;
            }
        }

        private static void FillRect(Color32[] buf, int x0, int y0, int x1, int y1, Color32 color)
        {
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    SetPx(buf, x, y, color);
                }
            }
        }

        private static void SetPx(Color32[] buf, int x, int y, Color32 color)
        {
            if ((uint)x >= UnitResolution || (uint)y >= UnitResolution)
            {
                return;
            }

            buf[y * UnitResolution + x] = color;
        }

        private static void ApplyOutline(Color32[] buf, Color32 outline)
        {
            bool[] toOutline = new bool[UnitResolution * UnitResolution];
            for (int y = 0; y < UnitResolution; y++)
            {
                for (int x = 0; x < UnitResolution; x++)
                {
                    int idx = y * UnitResolution + x;
                    if (buf[idx].a > 128)
                    {
                        continue;
                    }

                    bool hasNeighbor =
                        (x > 0 && buf[idx - 1].a > 128) ||
                        (x < UnitResolution - 1 && buf[idx + 1].a > 128) ||
                        (y > 0 && buf[idx - UnitResolution].a > 128) ||
                        (y < UnitResolution - 1 && buf[idx + UnitResolution].a > 128);
                    if (hasNeighbor)
                    {
                        toOutline[idx] = true;
                    }
                }
            }

            for (int i = 0; i < toOutline.Length; i++)
            {
                if (toOutline[i])
                {
                    buf[i] = outline;
                }
            }
        }

        #endregion

        #region Texture Helpers

        private static Texture2D CreatePointTexture(
            string name,
            int size,
            Color32[] pixels,
            bool isLinear,
            TextureWrapMode wrap)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false, linear: isLinear)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = wrap,
                anisoLevel = 0
            };
            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            return tex;
        }

        private static Texture2D CreateNormalMapFromHeight(
            string name,
            int size,
            float[,] height,
            float strength)
        {
            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                int yDown = Mathf.Max(0, y - 1);
                int yUp = Mathf.Min(size - 1, y + 1);
                for (int x = 0; x < size; x++)
                {
                    int xLeft = Mathf.Max(0, x - 1);
                    int xRight = Mathf.Min(size - 1, x + 1);

                    float dx = (height[xRight, y] - height[xLeft, y]) * strength;
                    float dy = (height[x, yUp] - height[x, yDown]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;

                    pixels[y * size + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f), 0, 255),
                        255);
                }
            }

            return CreatePointTexture(name, size, pixels, isLinear: true, wrap: TextureWrapMode.Repeat);
        }

        private static int Hash(int x, int y, int seed)
        {
            unchecked
            {
                int n = x * 374761393 + y * 668265263 + seed * 1442695041;
                n = (n ^ (n >> 13)) * 1274126177;
                return Math.Abs(n ^ (n >> 16));
            }
        }

        private static Color32 Hex(int rgb)
        {
            return new Color32(
                (byte)((rgb >> 16) & 0xFF),
                (byte)((rgb >> 8) & 0xFF),
                (byte)(rgb & 0xFF),
                255);
        }

        private static Color32 Darken(Color32 c, float factor)
        {
            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * factor), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * factor), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * factor), 0, 255),
                c.a);
        }

        private static Color32 Brighten(Color32 c, float factor)
        {
            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * factor), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * factor), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * factor), 0, 255),
                c.a);
        }

        #endregion
    }
}
