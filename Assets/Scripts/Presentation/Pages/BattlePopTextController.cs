using UnityEngine;
using System.Collections.Generic;

namespace FE.Presentation
{
    public class BattlePopTextController : MonoBehaviour
    {
        [SerializeField] private Camera battleCamera;
        [SerializeField] private RectTransform floatingTextRoot;
        [SerializeField] private BattlePopTextView floatingTextPrefab;
        [SerializeField]
        private Color normalDamageColor =
            new Color(1f, 0.95f, 0.72f, 1f);
        [SerializeField]
        private Color counterDamageColor =
            new Color(1f, 0.42f, 0.46f, 1f);
        [SerializeField]
        private Color critDamageColor =
            new Color(1f, 0.82f, 0.24f, 1f);
        [SerializeField]
        private Color missColor =
            new Color(0.9f, 0.9f, 0.9f, 1f);
        [SerializeField, Min(0f)] private float horizontalJitter = 14f;

        private readonly HashSet<BattlePopTextView> active = new();

        internal void ClearActive()
        {
            foreach (var popup in active)
            {
                if (popup == null) continue;
                popup.Stop();
                popup.gameObject.SetActive(false);
                Destroy(popup.gameObject);
            }
            active.Clear();
        }

        private void OnDisable() => ClearActive();

        public void ShowDamage(
            Vector3 worldPosition,
            int damage,
            bool isCounterattack = false)
        {
            Color color = isCounterattack
                ? counterDamageColor
                : normalDamageColor;

            Show(
                worldPosition,
                Mathf.Max(0, damage).ToString(),
                color,
                scaleMultiplier: 1.12f);
        }

        public void ShowCritDamage(
            Vector3 worldPosition,
            int damage,
            bool isCounterattack = false)
        {
            Show(
                worldPosition,
                $"暴击 {Mathf.Max(0, damage)}!",
                critDamageColor,
                scaleMultiplier: 1.35f);
        }

        public void ShowMiss(
            Vector3 worldPosition,
            bool isCounterattack = false)
        {
            Show(
                worldPosition,
                "MISS",
                missColor,
                scaleMultiplier: 1.05f);
        }

        public void ShowStatus(
            Vector3 worldPosition,
            string label,
            Color color)
        {
            if (string.IsNullOrEmpty(label))
            {
                return;
            }

            Show(worldPosition, label, color, scaleMultiplier: 1.05f);
        }

        private void Show(
            Vector3 worldPosition,
            string value,
            Color color,
            float scaleMultiplier = 1f)
        {
            if (battleCamera == null ||
                floatingTextRoot == null ||
                floatingTextPrefab == null)
            {
                Debug.LogError(
                    "BattleFloatingTextController has missing scene references.",
                    this);
                return;
            }

            Vector3 screenPoint =
                battleCamera.WorldToScreenPoint(worldPosition);

            if (screenPoint.z < 0f)
            {
                return;
            }

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    floatingTextRoot,
                    screenPoint,
                    null,
                    out Vector2 localPoint))
            {
                return;
            }

            BattlePopTextView popup = Instantiate(
                floatingTextPrefab,
                floatingTextRoot,
                false);

            float jitter = horizontalJitter > 0f
                ? Random.Range(-horizontalJitter, horizontalJitter)
                : 0f;

            popup.RectTransform.anchoredPosition =
                localPoint + new Vector2(jitter, 0f);

            active.Add(popup);
            popup.Play(value, color, () =>
            {
                active.Remove(popup);
                if (popup != null)
                {
                    Destroy(popup.gameObject);
                }
            }, scaleMultiplier);
        }
    }
}