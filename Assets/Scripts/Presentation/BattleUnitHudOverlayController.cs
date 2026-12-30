using System.Collections.Generic;
using FE.Core;
using UnityEngine;

namespace FE.Presentation
{
    /// <summary>
    /// Projects unit health bars & StS-style shield badges into Screen-Space Overlay
    /// so terrain height never hides or blurs unit HP/shield readability,
    /// while scaling cleanly with camera zoom and remaining centered under feet on any camera yaw.
    /// </summary>
    public sealed class BattleUnitHudOverlayController : MonoBehaviour
    {
        [SerializeField] private BattleUnitHealthBarView healthBarPrefab;
        [SerializeField] private RectTransform barsContainer;

        [Header("Distance Scaling & Proportions")]
        [SerializeField, Min(1f)] private float referenceDistance = 12.5f;
        [SerializeField, Min(0.1f)] private float minBarScale = 0.42f;
        [SerializeField, Min(0.2f)] private float maxBarScale = 1.05f;
        [SerializeField, Min(0f)] private float screenFootOffsetY = 14f;
        [SerializeField] private Vector2 barSize = new Vector2(84f, 11f);
        [SerializeField, Min(0.1f)] private float referenceOrthoSize = 3.2f;

        private Camera battleCamera;
        private readonly List<TrackedEntry> entries = new();
        private readonly List<int> depthSortOrder = new();

        private System.Comparison<int> compareDepth;

        private int CompareDepth(int left, int right) =>
            entries[right].ScreenDepth.CompareTo(entries[left].ScreenDepth);

        private struct TrackedEntry
        {
            public BattleUnitView UnitView;
            public BattleUnitHealthBarView BarView;
            public RectTransform BarRect;
            public GameObject LootBadge;
            public float ScreenDepth;
            public bool IsVisible;
        }

        public static float CalculateScaleForDistance(
            float distanceToCamera,
            float refDistance,
            float minScale,
            float maxScale)
        {
            float ratio = Mathf.Max(1f, refDistance) / Mathf.Max(1f, distanceToCamera);
            return Mathf.Clamp(ratio, minScale, maxScale);
        }

        public void Init(Camera targetCamera)
        {
            compareDepth ??= CompareDepth;
            battleCamera = targetCamera != null ? targetCamera : Camera.main;
            barsContainer ??= transform as RectTransform;
        }

        public void ClearAll()
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].BarView != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(entries[i].BarView.gameObject);
                    }
                    else
                    {
                        DestroyImmediate(entries[i].BarView.gameObject);
                    }
                }
            }

            entries.Clear();
            depthSortOrder.Clear();
        }

        public void UnregisterUnit(BattleUnitView view)
        {
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                if (entries[i].UnitView != view) continue;
                var bar = entries[i].BarView;
                if (bar != null)
                {
                    bar.gameObject.SetActive(false);
                    Destroy(bar.gameObject);
                }
                entries.RemoveAt(i);
            }
            depthSortOrder.Clear();
            for (int i = 0; i < entries.Count; i++) depthSortOrder.Add(i);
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
            bar.SetUnitIdentity(
                unit.EquippedWeapon,
                unit.IsCommander || unit.IsBoss,
                unit.Fac);

            RectTransform barRect = bar.transform as RectTransform;
            if (barRect != null && barSize.x > 0f && barSize.y > 0f)
            {
                barRect.sizeDelta = barSize;
            }

            var entry = new TrackedEntry
            {
                UnitView = unitView,
                BarView = bar,
                LootBadge = unit.Fac == Faction.Enemy ? CreateLootBadge(barRect) : null,
                BarRect = barRect
            };
            entries.Add(entry);
            depthSortOrder.Add(entries.Count - 1);

            unitView.BindOverlayHealthBar(bar);
            RefreshLootBadge(entry);
            UpdateEntryPosition(entries.Count - 1);
            return bar;
        }

        private static GameObject CreateLootBadge(RectTransform bar)
        {
            var badge = PrepUiTheme.CreatePanel("StolenChest", bar,
                PrepUiTheme.GoldBorder, PrepUiTheme.GoldBright);
            badge.raycastTarget = false;
            // Leave the status icon row at the bar's midline unobstructed.
            BattleDialogueOverlayView.Place(badge.transform, 25, -24, 42, 21, 1, .5f);
            var text = BattleDialogueOverlayView.Label(badge.transform, "◆赃", 17,
                PrepUiTheme.InkBgDark, 0, 0, 40, 21);
            text.fontStyle = TMPro.FontStyles.Bold;
            text.raycastTarget = false;
            badge.gameObject.SetActive(false);
            return badge.gameObject;
        }

        internal void RefreshLootBadges()
        {
            for (int i = 0; i < entries.Count; i++) RefreshLootBadge(entries[i]);
        }

        private static void RefreshLootBadge(TrackedEntry entry)
        {
            if (entry.LootBadge == null || entry.UnitView == null) return;
            var unit = entry.UnitView.BoundUnit;
            bool carrying = unit != null && unit.IsOnBoard && unit.StolenChestIds.Count > 0;
            if (entry.LootBadge.activeSelf != carrying) entry.LootBadge.SetActive(carrying);
            if (unit != null && unit.IsEscaped) entry.BarView.gameObject.SetActive(false);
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
                UpdateEntryPosition(i);
            }

            SortDepthOrder();
        }

        private void UpdateEntryPosition(int index)
        {
            TrackedEntry entry = entries[index];
            if (entry.BarView == null)
            {
                return;
            }

            if (entry.UnitView == null ||
                !entry.UnitView.gameObject.activeInHierarchy ||
                entry.UnitView.IsHealthBarHiddenForCombat)
            {
                if (entry.BarView.gameObject.activeSelf)
                {
                    entry.BarView.gameObject.SetActive(false);
                }

                entry.IsVisible = false;
                entries[index] = entry;
                return;
            }

            Vector3 anchorWorld = entry.UnitView.HealthBarAnchorWorldPosition;
            Vector3 screenPos = battleCamera.WorldToScreenPoint(anchorWorld);
            bool visible = screenPos.z > 0f;

            if (entry.BarView.gameObject.activeSelf != visible)
            {
                entry.BarView.gameObject.SetActive(visible);
            }

            entry.IsVisible = visible;
            entry.ScreenDepth = screenPos.z;
            entries[index] = entry;

            if (!visible || entry.BarRect == null)
            {
                return;
            }

            float scale;
            if (battleCamera.orthographic)
            {
                float ratio = Mathf.Max(0.2f, referenceOrthoSize) / Mathf.Max(0.2f, battleCamera.orthographicSize);
                scale = Mathf.Clamp(ratio, minBarScale, maxBarScale);
            }
            else
            {
                float distance = Vector3.Distance(battleCamera.transform.position, anchorWorld);
                scale = CalculateScaleForDistance(
                    distance,
                    referenceDistance,
                    minBarScale,
                    maxBarScale);
            }

            entry.BarRect.localScale = new Vector3(scale, scale, 1f);

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    barsContainer,
                    screenPos,
                    null,
                    out Vector2 localPos))
            {
                localPos.y -= screenFootOffsetY * scale;
                entry.BarRect.anchoredPosition = localPos;
            }
        }

        private void SortDepthOrder()
        {
            if (depthSortOrder.Count <= 1)
            {
                return;
            }

            depthSortOrder.Sort(compareDepth);

            for (int siblingIndex = 0; siblingIndex < depthSortOrder.Count; siblingIndex++)
            {
                int entryIndex = depthSortOrder[siblingIndex];
                TrackedEntry entry = entries[entryIndex];
                if (entry.IsVisible && entry.BarRect != null)
                {
                    entry.BarRect.SetSiblingIndex(siblingIndex);
                }
            }
        }
    }
}
