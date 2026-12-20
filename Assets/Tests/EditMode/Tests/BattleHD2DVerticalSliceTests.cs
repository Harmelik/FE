using FE.Core;
using FE.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace FE.Tests
{
    public class BattleHD2DVerticalSliceTests
    {
        [Test]
        public void BillboardLogic_ResolvesFrontBackAndFlip_AcrossAllFourCameraYaws()
        {
            // Unit facing North (+Z)
            Vector3 unitNorth = Vector3.forward;

            // Camera looking North (+Z): sees unit's back
            HD2DUnitBillboardLogic.ResolveSpriteOrientation(unitNorth, Vector3.forward, false, out bool back0, out bool flip0);
            Assert.That(back0, Is.True);
            Assert.That(flip0, Is.False);

            // Camera looking South (-Z): sees unit's front
            HD2DUnitBillboardLogic.ResolveSpriteOrientation(unitNorth, Vector3.back, false, out bool back180, out bool flip180);
            Assert.That(back180, Is.False);
            Assert.That(flip180, Is.False);

            // Camera looking East (+X): camera right is -Z, so North (+Z) points screen-left => flipX = true
            HD2DUnitBillboardLogic.ResolveSpriteOrientation(unitNorth, Vector3.right, false, out bool back90, out bool flip90);
            Assert.That(back90, Is.False);
            Assert.That(flip90, Is.True);

            // Camera looking West (-X): camera right is +Z, so North (+Z) points screen-right => flipX = false
            HD2DUnitBillboardLogic.ResolveSpriteOrientation(unitNorth, Vector3.left, true, out bool back270, out bool flip270);
            Assert.That(back270, Is.False);
            Assert.That(flip270, Is.False);
        }

        [Test]
        public void PixelArtCatalog_GeneratesCrispPointTextures_ForAllTerrainsAndUnitArchetypes()
        {
            var terrains = new[]
            {
                TerrainType.Plain,
                TerrainType.Forest,
                TerrainType.Mountain,
                TerrainType.Wall,
                TerrainType.EmpowermentArray
            };

            foreach (TerrainType terrain in terrains)
            {
                HD2DPixelArtCatalog.GetTerrainTextures(terrain, out Texture2D albedo, out Texture2D normal);
                Assert.That(albedo, Is.Not.Null, $"Missing albedo for {terrain}");
                Assert.That(normal, Is.Not.Null, $"Missing normal for {terrain}");
                Assert.That(albedo.width, Is.EqualTo(32));
                Assert.That(albedo.height, Is.EqualTo(32));
                Assert.That(albedo.filterMode, Is.EqualTo(FilterMode.Point));
                Assert.That(normal.filterMode, Is.EqualTo(FilterMode.Point));
            }

            HD2DPixelArtCatalog.GetTreeCanopyTextures(out Texture2D canopy, out Texture2D canopyNormal);
            Assert.That(canopy.filterMode, Is.EqualTo(FilterMode.Point));
            Assert.That(canopyNormal.filterMode, Is.EqualTo(FilterMode.Point));

            HD2DPixelArtCatalog.GetTreeTrunkTextures(out Texture2D trunk, out Texture2D trunkNormal);
            Assert.That(trunk.filterMode, Is.EqualTo(FilterMode.Point));
            Assert.That(trunkNormal.filterMode, Is.EqualTo(FilterMode.Point));

            HD2DPixelArtCatalog.GetStrongholdTextures(out Texture2D stronghold, out Texture2D strongholdNormal);
            Assert.That(stronghold.width, Is.EqualTo(32));
            Assert.That(stronghold.filterMode, Is.EqualTo(FilterMode.Point));
            Assert.That(strongholdNormal.filterMode, Is.EqualTo(FilterMode.Point));

            HD2DUnitSpriteFrames frames = HD2DPixelArtCatalog.GetProceduralUnitSpriteFrames(
                Faction.Player,
                WeaponCategory.Sword,
                isLeader: true);
            Assert.That(frames.FrontIdle.Length, Is.EqualTo(4));
            Assert.That(frames.FrontWalk.Length, Is.EqualTo(4));
            Assert.That(frames.BackIdle.Length, Is.EqualTo(4));
            Assert.That(frames.BackWalk.Length, Is.EqualTo(4));
            Assert.That(frames.FrontIdle[0].filterMode, Is.EqualTo(FilterMode.Point));
            Assert.That(frames.BackIdle[0].filterMode, Is.EqualTo(FilterMode.Point));
        }

        [Test]
        public void UnitSpritePresenter_BindsToBattleUnit_AndHandlesGrayedAndFacingWithoutCamera()
        {
            var go = new GameObject("HD2DSpriteTest");
            try
            {
                var presenter = go.AddComponent<HD2DUnitSpritePresenter>();
                var swordClass = new UnitClassProfile("剑士", WeaponCategory.Sword, 5);
                var ironSword = new WeaponProfile("铁剑", WeaponCategory.Sword, DamageType.Physical, 5, 90, 0, 1, 1);
                var unit = new BattleUnit(
                    new UnitId(7),
                    Faction.Player,
                    "测试剑士",
                    1,
                    swordClass,
                    ironSword,
                    new UnitStats(25, 10, 5, 2, 4, 90, 12),
                    new GridCoord(1, 1),
                    isBoss: false,
                    isCommander: true);

                presenter.Bind(unit, footOffsetY: 0.58f);
                Assert.That(presenter.SpriteRenderer, Is.Not.Null);
                Assert.That(presenter.SpriteRenderer.shadowCastingMode, Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.On));
                Assert.That(presenter.transform.localPosition.y, Is.EqualTo(-0.57f).Within(0.001f));

                presenter.SetLogicalFacing(Vector3.right);
                Assert.That(presenter.LogicalFacingWorld.x, Is.GreaterThan(0.9f));

                presenter.SetMoving(true);
                Assert.That(presenter.IsMoving, Is.True);

                presenter.SetGrayed(true);
                Assert.That(presenter.IsGrayed, Is.True);

                presenter.RefreshWeaponVisual(WeaponCategory.Bow);
                presenter.TriggerHitFlash(0.2f);
                presenter.ResetScale();
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
