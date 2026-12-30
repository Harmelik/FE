namespace FE.Core
{
    /// <summary>
    /// Built-in tactical map layouts for chapters referenced by Luban StageConfig.MapAssetKey
    /// so Stage 2+ can launch immediately without modifying open Unity scene files.
    /// </summary>
    public static class ChapterMapCatalog
    {
        public static bool TryCreateBuiltInMap(string mapAssetKey, out BattleMap map)
        {
            map = null;
            if (string.IsNullOrWhiteSpace(mapAssetKey))
            {
                return false;
            }

            if (string.Equals(mapAssetKey, "Chapter02Map", System.StringComparison.OrdinalIgnoreCase))
            {
                map = CreateChapter02VillageMap();
                return true;
            }

            map = mapAssetKey.ToLowerInvariant() switch
            {
                "chapter03fortressmap" => CreateChapter03FortressMap(),
                "chapter04bridgedefendmap" => CreateChapter04BridgeDefendMap(),
                "chapter05escapemap" => CreateChapter05EscapeMap(),
                _ => null
            };
            return map != null;
        }

        // Rows start at y=0. Walls form gates, river banks and cliff faces.
        public static BattleMap CreateChapter03FortressMap() => FromRows(
            "..ff..########",
            "...f..#......#",
            ".f....#..#...#",
            ".........#....",
            "....+.#.......",
            "......#....+..",
            "..f......##..#",
            "...f..#......#",
            "..ff..#......#",
            "......########");

        public static BattleMap CreateChapter04BridgeDefendMap() => FromRows(
            "ff...##....ff",
            "...f.##..f...",
            ".f...##..f...",
            "....f##.f....",
            "...+.........",
            "........+....",
            ".....##.f....",
            ".ff..##....f.",
            ".....##..ff..",
            "..ff.##......");

        public static BattleMap CreateChapter05EscapeMap() => FromRows(
            "##############",
            "##..f..####..#",
            "#..f...##..f.#",
            ".....#...f...#",
            ".....##.......",
            "..f....+.#....",
            "....#....##..#",
            "#...##..f....#",
            "##..###...ff##",
            "##############");

        private static BattleMap FromRows(params string[] rows)
        {
            var map = new BattleMap(rows[0].Length, rows.Length);
            for (int y = 0; y < map.Height; y++)
            {
                if (rows[y].Length != map.Width) throw new System.FormatException("Inconsistent map width.");
                for (int x = 0; x < map.Width; x++)
                {
                    var terrain = rows[y][x] switch
                    {
                        '#' => TerrainType.Wall,
                        'f' => TerrainType.Forest,
                        '+' => TerrainType.EmpowermentArray,
                        '.' => TerrainType.Plain,
                        _ => throw new System.FormatException("Unknown chapter terrain.")
                    };
                    map.SetTerrain(new GridCoord(x, y), terrain);
                }
            }
            return map;
        }

        /// <summary>
        /// 12x10 border village layout with north/south ambush lanes, central village walls,
        /// forest flanks, and two empowerment arrays. All Stage 2 spawn coordinates are guaranteed walkable.
        /// Player spawns: (1,1), (1,3), (1,5), (2,2), (2,4)
        /// Enemy spawns:  (7,2), (7,6), (8,4), (9,1), (9,7), (9,5), (10,4)
        /// </summary>
        public static BattleMap CreateChapter02VillageMap()
        {
            var map = new BattleMap(12, 10);

            // Central village houses/barricades splitting the battlefield into north & south lanes
            GridCoord[] walls =
            {
                new GridCoord(5, 0),
                new GridCoord(5, 1),
                new GridCoord(5, 4),
                new GridCoord(5, 5),
                new GridCoord(5, 8),
                new GridCoord(5, 9)
            };
            for (int i = 0; i < walls.Length; i++)
            {
                map.SetTerrain(walls[i], TerrainType.Wall);
            }

            // Woodland cover flanking the roads
            GridCoord[] forests =
            {
                new GridCoord(3, 0),
                new GridCoord(3, 1),
                new GridCoord(3, 7),
                new GridCoord(3, 8),
                new GridCoord(6, 2),
                new GridCoord(6, 6),
                new GridCoord(8, 1),
                new GridCoord(8, 7),
                new GridCoord(9, 3),
                new GridCoord(9, 5)
            };
            for (int i = 0; i < forests.Length; i++)
            {
                map.SetTerrain(forests[i], TerrainType.Forest);
            }

            // Tactical empowerment arrays near each side's road choke
            map.SetTerrain(new GridCoord(4, 3), TerrainType.EmpowermentArray);
            map.SetTerrain(new GridCoord(8, 5), TerrainType.EmpowermentArray);

            return map;
        }
    }
}
