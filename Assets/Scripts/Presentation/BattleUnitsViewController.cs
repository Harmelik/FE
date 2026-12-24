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

        public void Init(
            BattleContext context,
            GridGeometry gg,
            GridMapView gridMapView,
            BattleUnitHudOverlayController hudOverlay = null)
        {
            ClearAllUnits(hudOverlay);
            unitViews = new Dictionary<UnitId, BattleUnitView>();
            foreach (var unit in context.Units.AllUnits)
            {
                var newUnitView = GameObject.Instantiate(unitView, this.transform);
                newUnitView.Init(unit, gg, gridMapView);
                newUnitView.name = $"Unit_{unit.Id}_{unit.DisplayName}";
                hudOverlay?.RegisterUnit(newUnitView, unit);
                unitViews.Add(unit.Id, newUnitView);
            }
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

                view.gameObject.SetActive(!unit.IsDead);
                view.ClearHealthPreview();
                view.SetCombatHealthBarHidden(false);

                if (!unit.IsDead)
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
                if (unit.IsDead ||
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

