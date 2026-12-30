using System.Collections.Generic;
using System.Linq;
using FE.Core;
using FE.Core.Config;
using UnityEngine;

namespace FE.Presentation
{
    public sealed class BattleMapMarkerView : MonoBehaviour
    {
        internal static readonly Color EnemyExitColor = new(.96f, .36f, .79f);
        private static readonly Color LostColor = new(.84f, .33f, .32f);
        private static readonly Color DestroyedColor = new(.74f, .45f, .40f);
        private readonly Dictionary<int, (LineRenderer ring, TMPro.TMP_Text label)> points = new();
        private readonly List<(Transform root, Vector3 center, float offset)> captions = new();
        private Quaternion lastFacing;
        private Transform cameraTransform;
        private Material material;

        internal static BattleMapMarkerView Create(BattleContext battle, GridMapView map, float cellSize)
        {
            var view = new GameObject("MapEvents").AddComponent<BattleMapMarkerView>();
            view.transform.SetParent(map.transform, false);
            if (battle.Objective is SeizeBattleObjective seize)
                foreach (var grid in seize.SeizeGrids) Draw(grid, "Seize", PrepUiTheme.GoldBorder);
            if (battle.Objective is DefendBattleObjective defend)
                foreach (var grid in defend.DefendGrids) Draw(grid, "Defend", new Color(1, .12f, .21f));
            if (battle.Objective is EscapeBattleObjective escape)
                foreach (var grid in escape.EscapeGrids) Draw(grid, "Escape", new Color(.12f, .87f, 1));
            var camera = Camera.main;
            view.cameraTransform = camera != null ? camera.transform : null;
            foreach (var grid in battle.EnemyEscapeGrids)
            {
                var exit = Draw(grid, "EnemyEscape", EnemyExitColor);
                var label = Caption(exit, -.34f);
                label.text = "← 敌逃";
                label.color = EnemyExitColor;
            }
            foreach (var point in battle.MapEvents.Interactables)
            {
                bool chest = point.Config.Kind == StageInteractableKindCfg.Chest;
                var ring = Draw(point.Grid, chest ? "Chest" : "Village", PrepUiTheme.GoldBright, true);
                view.points[point.Id] = (ring, Caption(ring, battle.EnemyEscapeGrids.Contains(point.Grid) ? .16f : -.34f));
            }
            view.Refresh(battle);
            return view;

            TMPro.TMP_Text Caption(LineRenderer ring, float offset)
            {
                var canvas = new GameObject("Caption", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = camera;
                var root = (RectTransform)canvas.transform;
                root.SetParent(ring.transform, false);
                root.sizeDelta = new Vector2(116, 32);
                root.localScale = Vector3.one * (cellSize / 136f);
                root.pivot = new Vector2(.5f, 0f);
                view.captions.Add((root, ring.transform.position, offset * cellSize));
                var panel = PrepUiTheme.CreatePanel("Ink", root, PrepUiTheme.InkBgDark, PrepUiTheme.GoldDim);
                panel.raycastTarget = false;
                PrepUiTheme.Stretch(panel.rectTransform);
                var text = BattleDialogueOverlayView.Label(panel.transform, "", 23, Color.white, 0, 0, 112, 30);
                text.raycastTarget = false;
                return text;
            }

            LineRenderer Draw(GridCoord grid, string label, Color color, bool diamond = false)
            {
                if (view.material == null) view.material = new Material(Shader.Find("Sprites/Default"));
                var go = new GameObject(label);
                go.transform.SetParent(view.transform, false);
                go.transform.position = map.GetWorldPosition(grid, .075f * cellSize);
                go.transform.rotation = Quaternion.Euler(90, 0, diamond ? 45 : 0);
                var line = go.AddComponent<LineRenderer>();
                line.sharedMaterial = view.material;
                line.useWorldSpace = false;
                line.alignment = LineAlignment.TransformZ;
                line.loop = true;
                line.numCornerVertices = 3;
                line.startColor = line.endColor = color;
                line.widthMultiplier = .065f * cellSize;
                float r = (diamond ? .285f : .43f) * cellSize;
                line.positionCount = 4;
                line.SetPositions(new[] { new Vector3(-r, -r), new Vector3(-r, r),
                    new Vector3(r, r), new Vector3(r, -r) });
                return line;
            }
        }

        private void LateUpdate()
        {
            if (cameraTransform == null) return;
            Quaternion facing = cameraTransform.rotation;
            if (facing == lastFacing) return;
            lastFacing = facing;
            // Keep the lower edge above the tile even when the camera pitches down.
            Vector3 forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
            for (int i = 0; i < captions.Count; i++)
            {
                var (root, center, offset) = captions[i];
                root.SetPositionAndRotation(center + forward * offset, facing);
            }
        }

        internal void Refresh(BattleContext battle)
        {
            foreach (var point in battle.MapEvents.Interactables)
            {
                var (ring, label) = points[point.Id];
                bool chest = point.Config.Kind == StageInteractableKindCfg.Chest;
                var (title, color) = point.Status switch
                {
                    MapInteractableStatus.Stolen => ("◇ 已被盗", new Color(.79f, .61f, .27f)),
                    MapInteractableStatus.Lost => ("◇ 已失窃", LostColor),
                    MapInteractableStatus.Destroyed => (chest ? "◇ 已毁" : "× 废墟", DestroyedColor),
                    MapInteractableStatus.Claimed => (chest ? "◇ 已领" : "⌂ 已访", new Color(.58f, .66f, .65f, .8f)),
                    _ => chest ? ("◆ 宝箱", PrepUiTheme.GoldBright) : ("⌂ 村庄", new Color(.26f, .95f, .60f))
                };
                label.text = title;
                label.color = ring.startColor = ring.endColor = color;
            }
        }

        internal static string Describe(BattleContext battle, GridCoord grid)
        {
            string label = battle.Objective switch
            {
                SeizeBattleObjective s when s.SeizeGrids.Contains(grid) => "⚑ 压制点（仅指挥官）",
                DefendBattleObjective d when d.DefendGrids.Contains(grid) => "⛨ 防线据点（敌踩即败）",
                EscapeBattleObjective e when e.EscapeGrids.Contains(grid) => "➜ 撤离点",
                _ => null
            };
            foreach (var point in battle.MapEvents.Interactables)
            {
                if (point.Grid != grid) continue;
                bool chest = point.Config.Kind == StageInteractableKindCfg.Chest;
                string item = point.Status switch
                {
                    MapInteractableStatus.Stolen => "◇ 宝箱已被盗\n击杀携赃盗贼可夺回奖励，逃离后永久丢失。",
                    MapInteractableStatus.Lost => TerrainInfoView.MarkerTitle("◇ 宝箱已失窃", LostColor) +
                        "\n盗贼已携赃逃离，宝箱奖励永久丢失。",
                    MapInteractableStatus.Destroyed => chest ? TerrainInfoView.MarkerTitle("◇ 宝箱已毁", DestroyedColor)
                        : TerrainInfoView.MarkerTitle("× 村庄废墟", DestroyedColor) + "\n村庄已被摧毁，无法访问，奖励永久作废。",
                    MapInteractableStatus.Claimed => chest ? "◇ 宝箱（奖励已领取）" : "⌂ 村庄（已访问）",
                    _ => chest ? "◆ 宝箱（未开启）" : "⌂ 村庄（未访问）"
                };
                label = label == null ? item : label + " · " + item;
            }
            if (battle.EnemyEscapeGrids.Contains(grid))
                label = (label == null ? "" : label + "\n") + TerrainInfoView.EnemyEscapeDescription;
            return label;
        }

        private void OnDestroy()
        {
            if (material != null) Destroy(material);
        }
    }
}
