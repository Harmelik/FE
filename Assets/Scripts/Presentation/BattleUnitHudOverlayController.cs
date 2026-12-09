using System.Collections.Generic;
using FE.Core;
using UnityEngine;

namespace FE.Presentation
{
    /// <summary>
    /// Projects unit health bars & StS-style shield badges into Screen-Space Overlay
    /// so terrain height never hides or blurs unit HP/shield readability.
    /// </summary>
    public sealed class BattleUnitHudOverlayController : MonoBehaviour
    {
        [SerializeField] private BattleUnitHealthBarView healthBarPrefab;
        [SerializeField] private RectTransform barsContainer;

        private Camera battleCamera;
        private readonly List<TrackedEntry> entries = new();

        private struct TrackedEntry
        {
            public BattleUnitView UnitView;
            public BattleUnitHealthBarView BarView;
            public RectTransform BarRect;
        }

        public void Init(Camera targetCamera)
        {
            battleCamera = targetCamera != null ? targetCamera : Camera.main;
            barsContainer ??= transform as RectTransform;
        }

        public BattleUnitHealthBarView RegisterUnit(
            BattleUnitView unitView,
            BattleUnit unit)
        {
            if (unitView == null ||
                unit == null ||
                healthBarPrefab == null ||
                barsContainer == null)
            {
                return null;
            }

            BattleUnitHealthBarView bar = Instantiate(
                healthBarPrefab,
                barsContainer,
                false);
            bar.name = $"HealthBar_{unit.Id}_{unit.DisplayName}";
            bar.Init(unit.Fac);

            var entry = new TrackedEntry
            {
                UnitView = unitView,
                BarView = bar,
                BarRect = bar.transform as RectTransform
            };
            entries.Add(entry);

            unitView.BindOverlayHealthBar(bar);
            UpdateEntryPosition(entry);
            return bar;
        }

        private void LateUpdate()
        {
            if (battleCamera == null)
            {
                battleCamera = Camera.main;
                if (battleCamera == null)
                {
                    return;
                }
            }

            for (int i = 0; i < entries.Count; i++)
            {
                UpdateEntryPosition(entries[i]);
            }
        }

        private void UpdateEntryPosition(TrackedEntry entry)
        {
            if (entry.BarView == null)
            {
                return;
            }

            if (entry.UnitView == null ||
                !entry.UnitView.gameObject.activeInHierarchy)
            {
                if (entry.BarView.gameObject.activeSelf)
                {
                    entry.BarView.gameObject.SetActive(false);
                }

                return;
            }

            Vector3 screenPos = battleCamera.WorldToScreenPoint(
                entry.UnitView.HealthBarAnchorWorldPosition);
            bool visible = screenPos.z > 0f;

            if (entry.BarView.gameObject.activeSelf != visible)
            {
                entry.BarView.gameObject.SetActive(visible);
            }

            if (!visible || entry.BarRect == null)
            {
                return;
            }

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    barsContainer,
                    screenPos,
                    null,
                    out Vector2 localPos))
            {
                entry.BarRect.anchoredPosition = localPos;
            }
        }
    }
}
