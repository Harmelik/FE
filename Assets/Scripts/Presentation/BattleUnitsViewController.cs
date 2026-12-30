using System;
using System.Collections.Generic;
using FE.Battle;
using FE.Core;
using UnityEngine;

namespace FE.Presentation
{
    /// <summary>
    /// 
    /// </summary>
    public class BattleUnitsViewController : MonoBehaviour
    {
        [SerializeField] private BattleUnitView unitView;
        private Dictionary<UnitId, BattleUnitView> unitViews;

        private GridGeometry geometry;
        private GridMapView map;
        private BattleUnitHudOverlayController overlay;
        private readonly List<UnitId> stale = new();

        public void Init(
            BattleContext context,
            GridGeometry gg,
            GridMapView gridMapView,
            BattleUnitHudOverlayController hudOverlay = null)
        {
            ClearAllUnits(hudOverlay);
            unitViews = new Dictionary<UnitId, BattleUnitView>();
            geometry = gg;
            map = gridMapView;
            overlay = hudOverlay;
            SyncRoster(context);
        }

        // Death animations own visibility until RefreshAfterCommand.
        public void SyncRoster(BattleContext context)
        {
            stale.Clear();
            foreach (var pair in unitViews)
            {
                var view = pair.Value;
                if (view != null && ReferenceEquals(view.BoundUnit, context.Units.GetUnitById(pair.Key))) continue;
                stale.Add(pair.Key);
                overlay?.UnregisterUnit(view);
                if (view == null) continue;
                view.gameObject.SetActive(false);
                Destroy(view.gameObject);
            }
            foreach (var id in stale) unitViews.Remove(id);
            foreach (var unit in context.Units.AllUnits)
            {
                if (!unitViews.TryGetValue(unit.Id, out var view))
                {
                    view = Instantiate(unitView, transform);
                    view.Init(unit, geometry, map);
                    view.name = $"Unit_{unit.Id}_{unit.DisplayName}";
                    overlay?.RegisterUnit(view, unit);
                    unitViews.Add(unit.Id, view);
                    view.SetGrayed(unit.HasActed);
                    view.gameObject.SetActive(unit.IsOnBoard);
                }
                if (unit.IsEscaped) view.gameObject.SetActive(false);
                else if (unit.IsOnBoard && !view.gameObject.activeSelf)
                {
                    view.gameObject.SetActive(true);
                    view.RefreshToDefaultPosition();
                    view.SetGrayed(unit.HasActed);
                    view.RefreshHealth();
                }
            }
            overlay?.RefreshLootBadges();
        }

        public void ClearAllUnits(BattleUnitHudOverlayController hudOverlay = null)
        {
            if (unitViews != null)
            {
                foreach (var kv in unitViews)
                {
                    if (kv.Value != null)
                    {
                        if (Application.isPlaying)
                        {
                            Destroy(kv.Value.gameObject);
                        }
                        else
                        {
                            DestroyImmediate(kv.Value.gameObject);
                        }
                    }
                }

                unitViews.Clear();
            }

            hudOverlay?.ClearAll();
        }

        public bool TryGetUnitViewById(UnitId id, out BattleUnitView unitView)
        {
            unitView = null;

            return unitViews != null &&
                   unitViews.TryGetValue(id, out unitView) &&
                   unitView != null;
        }

        public void RefreshAfterCommand(BattleContext context)
        {
            if (context == null || unitViews == null)
            {
                return;
            }

            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (!unitViews.TryGetValue(unit.Id, out BattleUnitView view) ||
                    view == null)
                {
                    continue;
                }

                view.gameObject.SetActive(unit.IsOnBoard);
                view.ClearHealthPreview();
                view.SetCombatHealthBarHidden(false);

                if (unit.IsOnBoard)
                {
                    view.RefreshToDefaultPosition();
                    view.SetGrayed(unit.HasActed);
                }

                view.RefreshHealth();
            }
        }

        public void RefreshActionStates(BattleContext context)
        {
            if (context == null || unitViews == null)
            {
                return;
            }

            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (!unit.IsOnBoard ||
                    !unitViews.TryGetValue(unit.Id, out BattleUnitView view) ||
                    view == null)
                {
                    continue;
                }

                view.SetGrayed(unit.HasActed);
                view.RefreshHealth();
            }
        }
    }
}

