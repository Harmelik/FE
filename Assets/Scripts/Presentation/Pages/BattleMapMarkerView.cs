using System.Collections.Generic;
using System.Linq;
using FE.Core;
using FE.Core.Config;
using UnityEngine;

namespace FE.Presentation
{
    public sealed class BattleMapMarkerView : MonoBehaviour
    {
        private readonly Dictionary<int, GameObject> points = new();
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
            foreach (var point in battle.MapEvents.Interactables)
            {
                bool chest = point.Config.Kind == StageInteractableKindCfg.Chest;
                view.points[point.Id] = Draw(point.Grid, chest ? "Chest" : "Village",
                    chest ? new Color(1, .84f, .08f) : new Color(.2f, 1, .51f), true);
            }
            return view;

            GameObject Draw(GridCoord grid, string label, Color color, bool diamond = false)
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
                return go;
            }
        }

        internal void Refresh(BattleContext battle)
        {
            foreach (var point in battle.MapEvents.Interactables)
                points[point.Id].SetActive(point.Status == MapInteractableStatus.Intact);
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
                string state = point.Status == MapInteractableStatus.Destroyed ? "已毁" :
                    point.Status == MapInteractableStatus.Claimed ? (chest ? "已开启" : "已访问") :
                    (chest ? "未开启" : "未访问");
                string item = (chest ? "◆ 宝箱" : "⌂ 村庄") + $"（{state}）";
                label = label == null ? item : label + " · " + item;
            }
            return label;
        }

        private void OnDestroy()
        {
            if (material != null) Destroy(material);
        }
    }
}
