using System.Collections.Generic;
using FE.Core;
using TMPro;
using UnityEngine;

namespace FE.Presentation
{
    /// <summary>
    /// Procedural, cached sprite & font utility for Engage-style map badges
    /// and Fortune's Weave-style ink-wash tactical panels.
    /// Zero external texture dependencies; every sprite is cached once per key.
    /// </summary>
    public static class BattleHudIconCatalog
    {
        private struct DiamondKey
        {
            public WeaponCategory Category;
            public WeaponTriangleColor Color;
            public bool IsReaver;
        }

        private static readonly Dictionary<DiamondKey, Sprite> WeaponDiamondCache = new();
        private static readonly Dictionary<MovementType, Sprite> MovementSpriteCache = new();

        private static Sprite breakSlashSprite;
        private static Sprite buffArrowSprite;
        private static Sprite debuffArrowSprite;
        private static Sprite poisonIconSprite;
        private static Sprite rootedIconSprite;
        private static Sprite playerCrownSprite;
        private static Sprite enemyCrownSprite;
        private static Sprite inkWashPanelSprite;
        private static Sprite horizontalDividerSprite;
        private static Sprite factionHeaderSprite;
        private static Sprite hpBarFrameSprite;
        private static Sprite portraitFrameSprite;
        private static Sprite solidWhiteSprite;
        private static Sprite starRingSprite;

        public static TMP_FontAsset ResolveSafeFont(TMP_FontAsset preferred = null)
        {
            if (IsFontUsable(preferred))
            {
                return preferred;
            }

            TMP_FontAsset defaultFont = TMP_Settings.defaultFontAsset;
            return IsFontUsable(defaultFont) ? defaultFont : null;
        }

        public static bool IsFontUsable(TMP_FontAsset font)
        {
            return font != null &&
                   font.atlasTextures != null &&
                   font.atlasTextures.Length > 0 &&
                   font.atlasTextures[0] != null;
        }

        public static void ResolveWeaponDisplayInfo(
            WeaponProfile weapon,
            out WeaponTriangleColor displayColor,
            out bool isReaver)
        {
            if (weapon == null || weapon.Category == WeaponCategory.None)
            {
                displayColor = WeaponTriangleColor.None;
                isReaver = false;
                return;
            }

            WeaponTriangleColor baseColor = WeaponTriangleResolver.GetColor(weapon.Category);
            isReaver = weapon.ReversesWeaponTriangle;
            if (!isReaver)
            {
                displayColor = baseColor;
                return;
            }

            // Reaver reverses triangle:
            // - Base Red (beats Green) becomes anti-Blue -> shift display to Green (beats Blue)
            // - Base Green (beats Blue) becomes anti-Red -> shift display to Blue (beats Red)
            // - Base Blue (beats Red) becomes anti-Green -> shift display to Red (beats Green)
            displayColor = baseColor switch
            {
                WeaponTriangleColor.Red => WeaponTriangleColor.Green,
                WeaponTriangleColor.Green => WeaponTriangleColor.Blue,
                WeaponTriangleColor.Blue => WeaponTriangleColor.Red,
                _ => baseColor
            };
        }

        public static Color GetTriangleDisplayColor(WeaponTriangleColor color)
        {
            return color switch
            {
                WeaponTriangleColor.Red => new Color(0.92f, 0.28f, 0.30f, 1f),
                WeaponTriangleColor.Green => new Color(0.24f, 0.80f, 0.44f, 1f),
                WeaponTriangleColor.Blue => new Color(0.30f, 0.64f, 0.98f, 1f),
                _ => new Color(0.62f, 0.67f, 0.74f, 1f)
            };
        }

        public static Sprite GetWeaponDiamondSprite(WeaponProfile weapon)
        {
            if (weapon == null)
            {
                return GetWeaponDiamondSprite(WeaponCategory.None, WeaponTriangleColor.None, false);
            }

            ResolveWeaponDisplayInfo(weapon, out WeaponTriangleColor color, out bool isReaver);
            return GetWeaponDiamondSprite(weapon.Category, color, isReaver);
        }

        public static Sprite GetWeaponDiamondSprite(
            WeaponCategory category,
            WeaponTriangleColor displayColor,
            bool isReaver)
        {
            var key = new DiamondKey
            {
                Category = category,
                Color = displayColor,
                IsReaver = isReaver
            };

            if (WeaponDiamondCache.TryGetValue(key, out Sprite cached) && cached != null)
            {
                return cached;
            }

            const int size = 64;
            var tex = CreateTexture("WeaponDiamond_" + category + "_" + displayColor + (isReaver ? "_Rev" : ""), size, size);
            var pixels = new Color[size * size];

            Color fillColor = displayColor switch
            {
                WeaponTriangleColor.Red => new Color(0.80f, 0.17f, 0.22f, 1f),
                WeaponTriangleColor.Green => new Color(0.15f, 0.56f, 0.29f, 1f),
                WeaponTriangleColor.Blue => new Color(0.15f, 0.40f, 0.78f, 1f),
                _ => new Color(0.24f, 0.28f, 0.34f, 1f)
            };

            Color darkEdge = new Color(0.06f, 0.08f, 0.11f, 1f);
            Color silverRim = new Color(0.94f, 0.96f, 0.98f, 1f);
            Color goldRim = new Color(0.98f, 0.80f, 0.28f, 1f);
            Color goldInner = new Color(0.54f, 0.38f, 0.10f, 1f);

            float half = (size - 1) * 0.5f;
            float outerRadius = size * 0.485f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float manhattan = (Mathf.Abs(x - half) + Mathf.Abs(y - half));
                    float outerAlpha = Mathf.Clamp01((outerRadius - manhattan) / 1.3f);
                    if (outerAlpha <= 0f)
                    {
                        pixels[y * size + x] = Color.clear;
                        continue;
                    }

                    // Subtle top-down sheen on the diamond fill
                    float sheen = Mathf.Lerp(0.84f, 1.12f, Mathf.Clamp01(dy * 0.5f + 0.5f));
                    Color baseCol = new Color(
                        Mathf.Clamp01(fillColor.r * sheen),
                        Mathf.Clamp01(fillColor.g * sheen),
                        Mathf.Clamp01(fillColor.b * sheen),
                        1f);

                    float inset = outerRadius - manhattan;
                    if (inset < 1.8f)
                    {
                        baseCol = darkEdge;
                    }
                    else if (isReaver)
                    {
                        if (inset < 5.6f)
                        {
                            baseCol = goldRim;
                        }
                        else if (inset < 7.2f)
                        {
                            baseCol = goldInner;
                        }
                        else if (inset < 8.8f)
                        {
                            baseCol = goldRim;
                        }
                    }
                    else if (inset < 4.1f)
                    {
                        baseCol = silverRim;
                    }

                    // Reaver top & bottom golden diamond tips for extra readability
                    if (isReaver && Mathf.Abs(dx) < 0.24f && Mathf.Abs(dy) > 0.62f && inset >= 1.5f)
                    {
                        baseCol = goldRim;
                    }

                    // Weapon glyph in normalized [-1, 1] centered space (scaled generously inside the diamond)
                    float gx = (x - half) / (size * 0.31f);
                    float gy = (y - half) / (size * 0.31f);
                    float glyphSdf = EvaluateWeaponGlyphSdf(category, gx, gy);

                    if (glyphSdf <= 0.11f)
                    {
                        if (glyphSdf <= 0f)
                        {
                            float fillFactor = Mathf.Clamp01(-glyphSdf / 0.06f);
                            Color glyphFill = isReaver
                                ? new Color(1f, 0.97f, 0.88f, 1f)
                                : Color.white;
                            baseCol = Color.Lerp(darkEdge, glyphFill, fillFactor);
                        }
                        else
                        {
                            float outlineFactor = Mathf.Clamp01((0.11f - glyphSdf) / 0.09f);
                            baseCol = Color.Lerp(baseCol, darkEdge, outlineFactor);
                        }
                    }

                    baseCol.a *= outerAlpha;
                    pixels[y * size + x] = baseCol;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            Sprite sprite = CreateSprite(tex, 64f);
            WeaponDiamondCache[key] = sprite;
            return sprite;
        }

        public static Sprite GetBreakSlashSprite()
        {
            if (breakSlashSprite != null)
            {
                return breakSlashSprite;
            }

            const int size = 64;
            var tex = CreateTexture("IconBreakSlash", size, size);
            var pixels = new Color[size * size];

            float half = (size - 1) * 0.5f;
            float ringRadius = size * 0.42f;
            Color red = new Color(0.96f, 0.15f, 0.16f, 1f);
            Color darkHalo = new Color(0.08f, 0.03f, 0.04f, 0.92f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = x - half;
                    float py = y - half;
                    float dist = Mathf.Sqrt(px * px + py * py);
                    float ringDist = Mathf.Abs(dist - ringRadius) - 3.6f;

                    // Diagonal slash from top-left (-1, +1) to bottom-right (+1, -1): px + py = 0
                    float slashLineDist = DistanceToSegment(
                        new Vector2(px, py),
                        new Vector2(-ringRadius * 0.86f, ringRadius * 0.86f),
                        new Vector2(ringRadius * 0.86f, -ringRadius * 0.86f)) - 3.5f;

                    float sdf = Mathf.Min(ringDist, slashLineDist);
                    if (sdf > 1.8f)
                    {
                        pixels[y * size + x] = Color.clear;
                        continue;
                    }

                    if (sdf <= 0f)
                    {
                        float t = Mathf.Clamp01(-sdf / 1.2f);
                        pixels[y * size + x] = Color.Lerp(darkHalo, red, t);
                    }
                    else
                    {
                        float a = Mathf.Clamp01((1.8f - sdf) / 1.8f);
                        pixels[y * size + x] = new Color(darkHalo.r, darkHalo.g, darkHalo.b, darkHalo.a * a);
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            breakSlashSprite = CreateSprite(tex, 64f);
            return breakSlashSprite;
        }

        public static Sprite GetBuffArrowSprite()
        {
            if (buffArrowSprite != null)
            {
                return buffArrowSprite;
            }

            buffArrowSprite = CreateArrowSprite("IconBuffArrow", pointingUp: true, new Color(0.24f, 0.86f, 1f, 1f));
            return buffArrowSprite;
        }

        public static Sprite GetDebuffArrowSprite()
        {
            if (debuffArrowSprite != null)
            {
                return debuffArrowSprite;
            }

            debuffArrowSprite = CreateArrowSprite("IconDebuffArrow", pointingUp: false, new Color(1f, 0.30f, 0.36f, 1f));
            return debuffArrowSprite;
        }

        public static Sprite GetPoisonIconSprite()
        {
            if (poisonIconSprite != null)
            {
                return poisonIconSprite;
            }

            const int size = 32;
            var tex = CreateTexture("IconPoisonBadge", size, size);
            var pixels = new Color[size * size];

            float half = (size - 1) * 0.5f;
            float outerR = size * 0.46f;
            Color bg = new Color(0.16f, 0.08f, 0.22f, 0.96f);
            Color rim = new Color(0.76f, 0.36f, 0.96f, 1f);
            Color drop = new Color(0.72f, 0.28f, 0.94f, 1f);
            Color dropHighlight = new Color(0.95f, 0.78f, 1f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float edge = Mathf.Clamp01((outerR - r) / 1.3f);
                    if (edge <= 0f)
                    {
                        pixels[y * size + x] = Color.clear;
                        continue;
                    }

                    Color c = (outerR - r < 2.2f) ? rim : bg;

                    // Toxic droplet silhouette in normalized coords
                    float nx = dx / (size * 0.28f);
                    float ny = dy / (size * 0.28f);
                    float dropBall = new Vector2(nx, ny + 0.28f).magnitude - 0.62f;
                    float dropTip = DistanceToTriangle(
                        new Vector2(nx, ny),
                        new Vector2(0f, 0.92f),
                        new Vector2(-0.56f, -0.10f),
                        new Vector2(0.56f, -0.10f));
                    float dropSdf = Mathf.Min(dropBall, dropTip);
                    if (dropSdf <= 0f)
                    {
                        float spec = new Vector2(nx + 0.18f, ny + 0.12f).magnitude;
                        c = spec < 0.22f ? dropHighlight : drop;
                    }

                    c.a *= edge;
                    pixels[y * size + x] = c;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            poisonIconSprite = CreateSprite(tex, 32f);
            return poisonIconSprite;
        }

        public static Sprite GetRootedIconSprite()
        {
            if (rootedIconSprite != null)
            {
                return rootedIconSprite;
            }

            const int size = 32;
            var tex = CreateTexture("IconRootedBadge", size, size);
            var pixels = new Color[size * size];

            float half = (size - 1) * 0.5f;
            float outerR = size * 0.46f;
            Color bg = new Color(0.22f, 0.11f, 0.08f, 0.96f);
            Color rim = new Color(0.96f, 0.52f, 0.22f, 1f);
            Color glyph = new Color(1f, 0.86f, 0.66f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float edge = Mathf.Clamp01((outerR - r) / 1.3f);
                    if (edge <= 0f)
                    {
                        pixels[y * size + x] = Color.clear;
                        continue;
                    }

                    Color c = (outerR - r < 2.2f) ? rim : bg;

                    // Padlock / shackle glyph
                    float nx = dx / (size * 0.26f);
                    float ny = dy / (size * 0.26f);
                    float lockBody = SdfBox(new Vector2(nx, ny + 0.28f), new Vector2(0.62f, 0.48f));
                    float archDist = Mathf.Abs(new Vector2(nx, ny - 0.18f).magnitude - 0.42f) - 0.13f;
                    float shackle = ny >= -0.05f ? archDist : 1f;
                    if (Mathf.Min(lockBody, shackle) <= 0f)
                    {
                        c = glyph;
                    }

                    c.a *= edge;
                    pixels[y * size + x] = c;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            rootedIconSprite = CreateSprite(tex, 32f);
            return rootedIconSprite;
        }

        public static Sprite GetCommanderCrownSprite(bool isEnemy)
        {
            if (isEnemy && enemyCrownSprite != null)
            {
                return enemyCrownSprite;
            }

            if (!isEnemy && playerCrownSprite != null)
            {
                return playerCrownSprite;
            }

            const int size = 32;
            var tex = CreateTexture(isEnemy ? "IconEnemyCrown" : "IconPlayerCrown", size, size);
            var pixels = new Color[size * size];

            Color fill = isEnemy
                ? new Color(1f, 0.50f, 0.28f, 1f)
                : new Color(0.99f, 0.83f, 0.30f, 1f);
            Color outline = new Color(0.08f, 0.08f, 0.10f, 1f);
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / (size * 0.42f);
                    float ny = (y - half) / (size * 0.42f);

                    float baseBand = SdfBox(new Vector2(nx, ny + 0.45f), new Vector2(0.84f, 0.22f));
                    float leftProng = DistanceToTriangle(
                        new Vector2(nx, ny),
                        new Vector2(-0.82f, 0.52f),
                        new Vector2(-0.82f, -0.30f),
                        new Vector2(-0.22f, -0.30f));
                    float midProng = DistanceToTriangle(
                        new Vector2(nx, ny),
                        new Vector2(0f, 0.78f),
                        new Vector2(-0.36f, -0.30f),
                        new Vector2(0.36f, -0.30f));
                    float rightProng = DistanceToTriangle(
                        new Vector2(nx, ny),
                        new Vector2(0.82f, 0.52f),
                        new Vector2(0.22f, -0.30f),
                        new Vector2(0.82f, -0.30f));

                    float sdf = Mathf.Min(Mathf.Min(baseBand, midProng), Mathf.Min(leftProng, rightProng));
                    if (sdf > 0.18f)
                    {
                        pixels[y * size + x] = Color.clear;
                    }
                    else if (sdf <= 0f)
                    {
                        float t = Mathf.Clamp01(-sdf / 0.10f);
                        pixels[y * size + x] = Color.Lerp(outline, fill, t);
                    }
                    else
                    {
                        float a = Mathf.Clamp01((0.18f - sdf) / 0.18f);
                        pixels[y * size + x] = new Color(outline.r, outline.g, outline.b, a);
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            Sprite sprite = CreateSprite(tex, 32f);
            if (isEnemy)
            {
                enemyCrownSprite = sprite;
            }
            else
            {
                playerCrownSprite = sprite;
            }

            return sprite;
        }

        public static Sprite GetMovementTypeSprite(MovementType moveType)
        {
            if (MovementSpriteCache.TryGetValue(moveType, out Sprite cached) && cached != null)
            {
                return cached;
            }

            const int size = 32;
            var tex = CreateTexture("IconMoveType_" + moveType, size, size);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            Color fill = new Color(0.92f, 0.90f, 0.84f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / (size * 0.36f);
                    float ny = (y - half) / (size * 0.36f);

                    float sdf;
                    if (moveType == MovementType.Flying)
                    {
                        // Stylized swept wing silhouette
                        float wing1 = DistanceToTriangle(
                            new Vector2(nx, ny),
                            new Vector2(-0.85f, 0.72f),
                            new Vector2(-0.35f, -0.58f),
                            new Vector2(0.86f, 0.14f));
                        float feather2 = DistanceToTriangle(
                            new Vector2(nx, ny),
                            new Vector2(-0.72f, 0.18f),
                            new Vector2(-0.18f, -0.68f),
                            new Vector2(0.66f, -0.22f));
                        sdf = Mathf.Min(wing1, feather2);
                    }
                    else
                    {
                        // Stylized marching boot silhouette
                        float shaft = SdfBox(new Vector2(nx + 0.18f, ny - 0.15f), new Vector2(0.28f, 0.55f));
                        float foot = SdfBox(new Vector2(nx - 0.12f, ny + 0.48f), new Vector2(0.58f, 0.24f));
                        sdf = Mathf.Min(shaft, foot);
                    }

                    float a = Mathf.Clamp01((-sdf + 0.08f) / 0.14f);
                    pixels[y * size + x] = new Color(fill.r, fill.g, fill.b, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            Sprite sprite = CreateSprite(tex, 32f);
            MovementSpriteCache[moveType] = sprite;
            return sprite;
        }

        public static Sprite GetInkWashPanelSprite()
        {
            if (inkWashPanelSprite != null)
            {
                return inkWashPanelSprite;
            }

            const int width = 256;
            const int height = 160;
            var tex = CreateTexture("FortuneWeaveInkPanel", width, height);
            var pixels = new Color[width * height];

            for (int y = 0; y < height; y++)
            {
                // y=0 bottom, y=height-1 top
                float ny = (y + 0.5f) / height;
                for (int x = 0; x < width; x++)
                {
                    float nx = (x + 0.5f) / width;

                    // Top-left anchored ink card: crisp top & left edges, soft feathered right & bottom brush fade
                    float leftFade = Mathf.Clamp01(nx / 0.03f);
                    float topFade = Mathf.Clamp01((1f - ny) / 0.04f);
                    float wave = Mathf.Sin(x * 0.11f + y * 0.07f) * 0.025f + Mathf.Cos(y * 0.19f) * 0.015f;
                    float rightFade = Mathf.Clamp01((1f - nx + wave) / 0.18f);
                    float bottomFade = Mathf.Clamp01((ny + wave) / 0.14f);

                    float alpha = Mathf.SmoothStep(0f, 1f, leftFade)
                                * Mathf.SmoothStep(0f, 1f, topFade)
                                * Mathf.SmoothStep(0f, 1f, rightFade)
                                * Mathf.SmoothStep(0f, 1f, bottomFade);
                    float grain = 0.94f + 0.06f * Mathf.Sin(x * 0.41f + y * 0.63f);

                    // Deep slate-teal ink tone matching Fortune's Weave panels
                    pixels[y * width + x] = new Color(
                        0.055f * grain,
                        0.098f * grain,
                        0.125f * grain,
                        Mathf.Clamp01(alpha * 0.92f));
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            inkWashPanelSprite = CreateSprite(tex, 100f);
            return inkWashPanelSprite;
        }

        public static Sprite GetHorizontalDividerSprite()
        {
            if (horizontalDividerSprite != null)
            {
                return horizontalDividerSprite;
            }

            const int width = 128;
            const int height = 2;
            var tex = CreateTexture("FortuneWeaveGoldLine", width, height);
            var pixels = new Color[width * height];

            for (int x = 0; x < width; x++)
            {
                float t = (x + 0.5f) / width;
                float fadeLeft = Mathf.Clamp01(t / 0.08f);
                float fadeRight = Mathf.Clamp01((1f - t) / 0.20f);
                var c = new Color(1f, 1f, 1f, Mathf.Min(fadeLeft, fadeRight));
                pixels[x] = c;
                pixels[width + x] = c;
            }

            tex.SetPixels(pixels);
            tex.Apply();
            horizontalDividerSprite = CreateSprite(tex, 100f);
            return horizontalDividerSprite;
        }

        public static Sprite GetFactionHeaderSprite()
        {
            if (factionHeaderSprite != null)
            {
                return factionHeaderSprite;
            }

            const int width = 128;
            const int height = 4;
            var tex = CreateTexture("FortuneWeaveFactionHeader", width, height);
            var pixels = new Color[width * height];

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float t = (x + 0.5f) / width;
                    float alpha = Mathf.Clamp01((1f - t) / 0.28f);
                    pixels[y * width + x] = new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, alpha));
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            factionHeaderSprite = CreateSprite(tex, 100f);
            return factionHeaderSprite;
        }

        public static Sprite GetHpBarFrameSprite()
        {
            if (hpBarFrameSprite != null)
            {
                return hpBarFrameSprite;
            }

            const int width = 64;
            const int height = 12;
            var tex = CreateTexture("HpBarFrameSprite", width, height);
            var pixels = new Color[width * height];

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    bool outerRim = x == 0 || x == width - 1 || y == 0 || y == height - 1;
                    bool innerRim = x == 1 || x == width - 2 || y == 1 || y == height - 2;
                    pixels[y * width + x] = outerRim
                        ? new Color(0.05f, 0.06f, 0.08f, 0.96f)
                        : innerRim
                            ? new Color(0.45f, 0.42f, 0.34f, 0.85f)
                            : new Color(0.09f, 0.12f, 0.16f, 0.95f);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            hpBarFrameSprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, width, height),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(3f, 3f, 3f, 3f));
            return hpBarFrameSprite;
        }

        public static Sprite GetPortraitFrameSprite()
        {
            if (portraitFrameSprite != null)
            {
                return portraitFrameSprite;
            }

            const int size = 64;
            var tex = CreateTexture("PortraitMedallionFrame", size, size);
            var pixels = new Color[size * size];

            float half = (size - 1) * 0.5f;
            float outerR = size * 0.48f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float edge = Mathf.Clamp01((outerR - r) / 1.5f);
                    if (edge <= 0f)
                    {
                        pixels[y * size + x] = Color.clear;
                        continue;
                    }

                    float inset = outerR - r;
                    Color c = inset < 2.6f
                        ? new Color(0.95f, 0.95f, 0.95f, 1f)
                        : new Color(0.11f, 0.16f, 0.21f, 0.95f);
                    c.a *= edge;
                    pixels[y * size + x] = c;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            portraitFrameSprite = CreateSprite(tex, 64f);
            return portraitFrameSprite;
        }

        public static Sprite GetSolidWhiteSprite()
        {
            if (solidWhiteSprite != null)
            {
                return solidWhiteSprite;
            }

            const int size = 2;
            var tex = CreateTexture("SolidWhite2x2", size, size);
            var pixels = new Color[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = Color.white;
            }

            tex.SetPixels(pixels);
            tex.Apply();
            solidWhiteSprite = CreateSprite(tex, 2f);
            return solidWhiteSprite;
        }

        public static Sprite GetStarRingSprite()
        {
            if (starRingSprite != null)
            {
                return starRingSprite;
            }

            const int size = 32;
            var tex = CreateTexture("StarRing32x32", size, size);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float ringRadius = size * 0.41f;
            const float halfThickness = 1.35f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float d = Mathf.Abs(dist - ringRadius) - halfThickness;
                    float alpha = Mathf.Clamp01(1f - d / 1.25f);
                    pixels[y * size + x] = alpha > 0f
                        ? new Color(1f, 1f, 1f, alpha)
                        : Color.clear;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            starRingSprite = CreateSprite(tex, 32f);
            return starRingSprite;
        }

        private static Sprite CreateArrowSprite(string name, bool pointingUp, Color fill)
        {
            const int size = 32;
            var tex = CreateTexture(name, size, size);
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            Color outline = new Color(0.06f, 0.08f, 0.12f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / (size * 0.42f);
                    float ny = (y - half) / (size * 0.42f);
                    if (!pointingUp)
                    {
                        ny = -ny;
                    }

                    float head = DistanceToTriangle(
                        new Vector2(nx, ny),
                        new Vector2(0f, 0.88f),
                        new Vector2(-0.74f, 0.02f),
                        new Vector2(0.74f, 0.02f));
                    float shaft = SdfBox(new Vector2(nx, ny + 0.36f), new Vector2(0.28f, 0.48f));
                    float sdf = Mathf.Min(head, shaft);

                    if (sdf > 0.22f)
                    {
                        pixels[y * size + x] = Color.clear;
                    }
                    else if (sdf <= 0f)
                    {
                        float t = Mathf.Clamp01(-sdf / 0.10f);
                        pixels[y * size + x] = Color.Lerp(outline, fill, t);
                    }
                    else
                    {
                        float a = Mathf.Clamp01((0.22f - sdf) / 0.22f);
                        pixels[y * size + x] = new Color(outline.r, outline.g, outline.b, a);
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return CreateSprite(tex, 32f);
        }

        private static float EvaluateWeaponGlyphSdf(WeaponCategory category, float x, float y)
        {
            Vector2 p = new Vector2(x, y);
            switch (category)
            {
                case WeaponCategory.Sword:
                {
                    float blade = DistanceToSegment(p, new Vector2(-0.34f, -0.34f), new Vector2(0.82f, 0.82f)) - 0.19f;
                    float guard = DistanceToSegment(p, new Vector2(-0.62f, 0.08f), new Vector2(0.08f, -0.62f)) - 0.13f;
                    float hilt = DistanceToSegment(p, new Vector2(-0.78f, -0.78f), new Vector2(-0.34f, -0.34f)) - 0.13f;
                    return Mathf.Min(blade, Mathf.Min(guard, hilt));
                }
                case WeaponCategory.Lance:
                {
                    float shaft = DistanceToSegment(p, new Vector2(-0.80f, -0.80f), new Vector2(0.32f, 0.32f)) - 0.12f;
                    float spearHead = DistanceToTriangle(
                        p,
                        new Vector2(0.88f, 0.88f),
                        new Vector2(0.06f, 0.48f),
                        new Vector2(0.48f, 0.06f));
                    return Mathf.Min(shaft, spearHead);
                }
                case WeaponCategory.Axe:
                {
                    float handle = DistanceToSegment(p, new Vector2(-0.76f, -0.80f), new Vector2(0.48f, 0.58f)) - 0.13f;
                    float crescent = Mathf.Max(
                        new Vector2(x - 0.14f, y - 0.24f).magnitude - 0.72f,
                        -(new Vector2(x + 0.08f, y - 0.20f).magnitude - 0.34f));
                    float mask = x > -0.04f && y > -0.28f ? crescent : 1f;
                    return Mathf.Min(handle, mask);
                }
                case WeaponCategory.Bow:
                {
                    float c = 0.7071f;
                    Vector2 rp = new Vector2((x + y) * c, (-x + y) * c);
                    float bowOuter = Mathf.Abs(new Vector2(rp.x + 0.26f, rp.y).magnitude - 0.68f) - 0.13f;
                    float bowKeep = rp.x >= -0.05f ? bowOuter : 1f;
                    float strLine = DistanceToSegment(rp, new Vector2(-0.02f, -0.64f), new Vector2(-0.02f, 0.64f)) - 0.07f;
                    float arrowShaft = DistanceToSegment(rp, new Vector2(-0.50f, 0f), new Vector2(0.76f, 0f)) - 0.11f;
                    float arrowTip = DistanceToTriangle(
                        rp,
                        new Vector2(0.94f, 0f),
                        new Vector2(0.48f, 0.28f),
                        new Vector2(0.48f, -0.28f));
                    return Mathf.Min(Mathf.Min(bowKeep, strLine), Mathf.Min(arrowShaft, arrowTip));
                }
                case WeaponCategory.Tome:
                {
                    float cover = SdfBox(p, new Vector2(0.68f, 0.76f)) - 0.06f;
                    float spineCut = SdfBox(new Vector2(x + 0.36f, y), new Vector2(0.07f, 0.64f));
                    float emblem = new Vector2(x - 0.16f, y).magnitude - 0.26f;
                    float pageEdge = SdfBox(new Vector2(x - 0.54f, y), new Vector2(0.09f, 0.62f));
                    if (spineCut < 0f || pageEdge < 0f || (emblem < 0f && emblem > -0.10f))
                    {
                        return 0.09f;
                    }
                    return cover;
                }
                case WeaponCategory.Crossbow:
                {
                    Vector2 rp = new Vector2(x * 0.70710678f + y * 0.70710678f, -x * 0.70710678f + y * 0.70710678f);
                    float stock = DistanceToSegment(rp, new Vector2(-0.76f, 0f), new Vector2(0.56f, 0f)) - 0.11f;
                    float limbUp = DistanceToSegment(rp, new Vector2(0.18f, 0f), new Vector2(0.40f, 0.72f)) - 0.10f;
                    float limbDn = DistanceToSegment(rp, new Vector2(0.18f, 0f), new Vector2(0.40f, -0.72f)) - 0.10f;
                    float stringUp = DistanceToSegment(rp, new Vector2(-0.22f, 0f), new Vector2(0.40f, 0.68f)) - 0.055f;
                    float stringDn = DistanceToSegment(rp, new Vector2(-0.22f, 0f), new Vector2(0.40f, -0.68f)) - 0.055f;
                    float boltTip = DistanceToTriangle(
                        rp,
                        new Vector2(0.92f, 0f),
                        new Vector2(0.48f, 0.24f),
                        new Vector2(0.48f, -0.24f));
                    return Mathf.Min(
                        Mathf.Min(stock, boltTip),
                        Mathf.Min(Mathf.Min(limbUp, limbDn), Mathf.Min(stringUp, stringDn)));
                }
                default:
                    return new Vector2(x, y).magnitude - 0.32f;
            }
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float denom = Vector2.Dot(ba, ba);
            float h = denom > 1e-6f ? Mathf.Clamp01(Vector2.Dot(pa, ba) / denom) : 0f;
            return (pa - ba * h).magnitude;
        }

        private static float SdfBox(Vector2 p, Vector2 halfSize)
        {
            Vector2 d = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - halfSize;
            return new Vector2(Mathf.Max(d.x, 0f), Mathf.Max(d.y, 0f)).magnitude +
                   Mathf.Min(Mathf.Max(d.x, d.y), 0f);
        }

        private static float DistanceToTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            Vector2 ab = b - a;
            Vector2 bc = c - b;
            Vector2 ca = a - c;
            Vector2 ap = p - a;
            Vector2 bp = p - b;
            Vector2 cp = p - c;

            float d1 = DistanceToSegment(p, a, b);
            float d2 = DistanceToSegment(p, b, c);
            float d3 = DistanceToSegment(p, c, a);
            float minDist = Mathf.Min(d1, Mathf.Min(d2, d3));

            float c1 = ab.x * ap.y - ab.y * ap.x;
            float c2 = bc.x * bp.y - bc.y * bp.x;
            float c3 = ca.x * cp.y - ca.y * cp.x;
            bool inside = (c1 >= 0f && c2 >= 0f && c3 >= 0f) || (c1 <= 0f && c2 <= 0f && c3 <= 0f);
            return inside ? -minDist : minDist;
        }

        private static Texture2D CreateTexture(string name, int width, int height)
        {
            return new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
        }

        private static Sprite CreateSprite(Texture2D tex, float pixelsPerUnit)
        {
            return Sprite.Create(
                tex,
                new Rect(0f, 0f, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                pixelsPerUnit);
        }
    }
}
