using System;
using System.Collections;
using System.Collections.Generic;
using FE.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// 
    /// </summary>
    public class BattleForecastView : MonoBehaviour
    {
        [SerializeField] private TMP_Text playerUnitName;
        [SerializeField] private TMP_Text playerWeaponName;
        [SerializeField] private TMP_Text playerLeftHP;
        [SerializeField] private TMP_Text playerAtk;
        [SerializeField] private TMP_Text playerHit;
        [SerializeField] private TMP_Text playerCrit;
        [SerializeField] private Slider playerHPSlider;
        [SerializeField] private TMP_Text enemyUnitName;
        [SerializeField] private TMP_Text enemyWeaponName;
        [SerializeField] private TMP_Text enemyLeftHP;
        [SerializeField] private TMP_Text enemyAtk;
        [SerializeField] private TMP_Text enemyHit;
        [SerializeField] private TMP_Text enemyCrit;
        [SerializeField] private Slider enemyHPSlider;
        [SerializeField] private CanvasGroup canvasGroup;

        private Button prevWeaponButton;
        private Button nextWeaponButton;
        private TMP_Text weaponSwitchHint;
        private Action onPreviousWeaponCallback;
        private Action onNextWeaponCallback;

        public bool CanSwitchWeaponVisible =>
            prevWeaponButton != null &&
            prevWeaponButton.gameObject.activeSelf &&
            nextWeaponButton != null &&
            nextWeaponButton.gameObject.activeSelf;

        private void Awake()
        {
            ResolveOptionalFields();
            SetVisible(false);
        }

        public void Hide()
        {
            onPreviousWeaponCallback = null;
            onNextWeaponCallback = null;
            SetWeaponSwitchVisible(false);
            SetVisible(false);
        }

        public void Show(
            CombatForecastResult forecast,
            BattleUnit player,
            BattleUnit enemy,
            string attackerWeaponOverride = null,
            int additionalAffectedEnemyCount = 0,
            bool canSwitchWeapon = false,
            Action onPreviousWeapon = null,
            Action onNextWeapon = null)
        {
            if (player == null || enemy == null)
            {
                Hide();
                return;
            }

            ResolveOptionalFields();
            SetVisible(true);

            onPreviousWeaponCallback = onPreviousWeapon;
            onNextWeaponCallback = onNextWeapon;
            if (canSwitchWeapon)
            {
                EnsureWeaponSwitchControls();
            }

            SetWeaponSwitchVisible(
                canSwitchWeapon &&
                string.IsNullOrEmpty(attackerWeaponOverride));

            if (playerUnitName != null)
            {
                playerUnitName.text = player.DisplayName;
            }

            if (enemyUnitName != null)
            {
                enemyUnitName.text = additionalAffectedEnemyCount > 0
                    ? $"{enemy.DisplayName} (+{additionalAffectedEnemyCount})"
                    : enemy.DisplayName;
            }

            if (playerWeaponName != null)
            {
                string basePlayerWeapon = !string.IsNullOrEmpty(attackerWeaponOverride)
                    ? attackerWeaponOverride
                    : (player.EquippedWeapon != null ? player.EquippedWeapon.DisplayName : string.Empty);
                playerWeaponName.text = basePlayerWeapon + FormatTriangleTag(
                    forecast.AttackerTriangleOutcome,
                    forecast.TriangleReversed);
            }

            if (enemyWeaponName != null)
            {
                string baseEnemyWeapon = enemy.EquippedWeapon != null
                    ? enemy.EquippedWeapon.DisplayName
                    : string.Empty;
                string breakTag = forecast.WillBreakDefender
                    ? " <color=#FFAA22>BREAK!</color>"
                    : (forecast.DefenderAlreadyBroken ? " <color=#FFAA22>破防中</color>" : string.Empty);
                enemyWeaponName.text =
                    baseEnemyWeapon +
                    FormatTriangleTag(forecast.DefenderTriangleOutcome, forecast.TriangleReversed) +
                    breakTag;
            }

            CombatSideForecast playerForecast = forecast.AttackerForecast;
            CombatSideForecast enemyForecast = forecast.DefenderForecast;

            if (playerLeftHP != null)
            {
                playerLeftHP.text = playerForecast.ProjectedHp.ToString();
            }

            if (playerHPSlider != null)
            {
                playerHPSlider.value =
                    playerForecast.ProjectedHp / (float)playerForecast.MaxHp;
            }

            if (playerAtk != null)
            {
                playerAtk.text = FormatDamageText(playerForecast);
            }

            if (playerHit != null)
            {
                playerHit.text = $"{playerForecast.HitChance}%";
            }

            if (playerCrit != null)
            {
                playerCrit.text = FormatCritText(playerForecast);
            }

            if (enemyLeftHP != null)
            {
                enemyLeftHP.text = enemyForecast.ProjectedHp.ToString();
            }

            if (enemyHPSlider != null)
            {
                enemyHPSlider.value =
                    enemyForecast.ProjectedHp / (float)enemyForecast.MaxHp;
            }

            if (enemyAtk != null)
            {
                enemyAtk.text = enemyForecast.CanAttack
                    ? FormatDamageText(enemyForecast)
                    : "--";
            }

            if (enemyHit != null)
            {
                enemyHit.text = enemyForecast.CanAttack
                    ? $"{enemyForecast.HitChance}%"
                    : "--";
            }

            if (enemyCrit != null)
            {
                enemyCrit.text = enemyForecast.CanAttack
                    ? FormatCritText(enemyForecast)
                    : "--";
            }
        }

        private static string FormatTriangleTag(WeaponTriangleOutcome outcome, bool reversed)
        {
            switch (outcome)
            {
                case WeaponTriangleOutcome.Advantage:
                    return reversed ? " <color=#4CE87A>▲▲</color>" : " <color=#4CE87A>▲</color>";
                case WeaponTriangleOutcome.Disadvantage:
                    return reversed ? " <color=#FF6B6B>▼▼</color>" : " <color=#FF6B6B>▼</color>";
                default:
                    return string.Empty;
            }
        }

        private static string FormatDamageText(CombatSideForecast side)
        {
            if (side.FirstStrikeDamage != side.Damage)
            {
                if (side.CanFollowUp)
                {
                    return side.AttackCount == 2
                        ? $"<color=#6BF29B>{side.FirstStrikeDamage}</color><color=#FFD966>+{side.Damage}</color>"
                        : $"<color=#6BF29B>{side.FirstStrikeDamage}</color><color=#FFD966>+{side.Damage}×{side.AttackCount - 1}</color>";
                }

                return $"<color=#6BF29B>{side.FirstStrikeDamage}</color>";
            }

            return side.CanFollowUp
                ? $"{side.Damage} <color=#FFD966>×{side.AttackCount}</color>"
                : side.FirstStrikeDamage.ToString();
        }

        private static string FormatCritText(CombatSideForecast side)
        {
            if (side.FirstStrikeCritChance != side.CritChance)
            {
                return side.CanFollowUp
                    ? $"<color=#6BF29B>{side.FirstStrikeCritChance}%</color>/{side.CritChance}%"
                    : $"<color=#6BF29B>{side.FirstStrikeCritChance}%</color>";
            }

            return $"{side.FirstStrikeCritChance}%";
        }

        private void ResolveOptionalFields()
        {
            playerWeaponName ??= FindSiblingText(playerUnitName, "WeaponName");
            enemyWeaponName ??= FindSiblingText(enemyUnitName, "WeaponName");
            playerCrit ??= EnsureSideCritRow(playerAtk, playerHit);
            enemyCrit ??= EnsureSideCritRow(enemyAtk, enemyHit);
        }

        private static TMP_Text EnsureSideCritRow(TMP_Text atkValueText, TMP_Text hitValueText)
        {
            if (hitValueText == null || hitValueText.transform.parent == null)
            {
                return null;
            }

            Transform sideRoot = hitValueText.transform.parent;
            TMP_Text existingCrit = FindSiblingText(hitValueText, "CritText");
            if (existingCrit != null)
            {
                return existingCrit;
            }

            TMP_Text hitLabel = FindSiblingText(hitValueText, "Hit");
            TMP_Text atkLabel = FindSiblingText(hitValueText, "Atk");

            // Align Atk, Hit, Crit neatly into 3 stacked rows inside the 360px side panel.
            SetRectAnchoredY(atkLabel, -48f);
            SetRectAnchoredY(atkValueText, -48f);
            SetRectAnchoredY(hitLabel, -94f);
            SetRectAnchoredY(hitValueText, -94f);

            if (hitLabel != null)
            {
                TMP_Text critLabel = Instantiate(hitLabel, sideRoot, false);
                critLabel.name = "Crit";
                critLabel.text = "CRIT";
                SetRectAnchoredY(critLabel, -140f);
            }

            TMP_Text critValue = Instantiate(hitValueText, sideRoot, false);
            critValue.name = "CritText";
            critValue.text = "0%";
            SetRectAnchoredY(critValue, -140f);
            return critValue;
        }

        private static void SetRectAnchoredY(TMP_Text text, float y)
        {
            if (text == null || text.rectTransform == null)
            {
                return;
            }

            Vector2 pos = text.rectTransform.anchoredPosition;
            pos.y = y;
            text.rectTransform.anchoredPosition = pos;
        }

        private static TMP_Text FindSiblingText(TMP_Text anchor, string objectName)
        {
            if (anchor == null || anchor.transform.parent == null)
            {
                return null;
            }

            foreach (TMP_Text text in anchor.transform.parent.GetComponentsInChildren<TMP_Text>(true))
            {
                if (text.gameObject.name == objectName)
                {
                    return text;
                }
            }

            return null;
        }

        public void SimulatePreviousWeaponClick()
        {
            onPreviousWeaponCallback?.Invoke();
        }

        public void SimulateNextWeaponClick()
        {
            onNextWeaponCallback?.Invoke();
        }

        private void OnPreviousWeaponClicked()
        {
            onPreviousWeaponCallback?.Invoke();
        }

        private void OnNextWeaponClicked()
        {
            onNextWeaponCallback?.Invoke();
        }

        private void EnsureWeaponSwitchControls()
        {
            if (playerWeaponName == null || playerWeaponName.transform.parent == null)
            {
                return;
            }

            if (prevWeaponButton == null)
            {
                prevWeaponButton = CreateArrowButton(
                    "PrevWeaponButton",
                    playerWeaponName.transform.parent,
                    "<",
                    OnPreviousWeaponClicked);
            }

            if (nextWeaponButton == null)
            {
                nextWeaponButton = CreateArrowButton(
                    "NextWeaponButton",
                    playerWeaponName.transform.parent,
                    ">",
                    OnNextWeaponClicked);
            }

            if (weaponSwitchHint == null)
            {
                var hintGo = new GameObject(
                    "WeaponSwitchHint",
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(TextMeshProUGUI));
                hintGo.transform.SetParent(playerWeaponName.transform.parent, false);
                weaponSwitchHint = hintGo.GetComponent<TextMeshProUGUI>();
                weaponSwitchHint.text = "↑↓ 切换武器";
                weaponSwitchHint.fontSize = 15f;
                weaponSwitchHint.alignment = TextAlignmentOptions.Center;
                weaponSwitchHint.color = new Color(0.95f, 0.84f, 0.45f, 0.95f);
                weaponSwitchHint.raycastTarget = false;
                if (playerWeaponName.font != null)
                {
                    weaponSwitchHint.font = playerWeaponName.font;
                }
            }

            PositionWeaponSwitchControls();
        }

        private void PositionWeaponSwitchControls()
        {
            RectTransform weaponRect = playerWeaponName.rectTransform;
            Vector2 center = weaponRect.anchoredPosition;
            float halfSpan = Mathf.Max(64f, weaponRect.sizeDelta.x * 0.5f + 16f);

            if (prevWeaponButton != null)
            {
                RectTransform prevRect = prevWeaponButton.GetComponent<RectTransform>();
                prevRect.anchorMin = weaponRect.anchorMin;
                prevRect.anchorMax = weaponRect.anchorMax;
                prevRect.pivot = new Vector2(0.5f, 0.5f);
                prevRect.anchoredPosition = new Vector2(center.x - halfSpan, center.y);
            }

            if (nextWeaponButton != null)
            {
                RectTransform nextRect = nextWeaponButton.GetComponent<RectTransform>();
                nextRect.anchorMin = weaponRect.anchorMin;
                nextRect.anchorMax = weaponRect.anchorMax;
                nextRect.pivot = new Vector2(0.5f, 0.5f);
                nextRect.anchoredPosition = new Vector2(center.x + halfSpan, center.y);
            }

            if (weaponSwitchHint != null)
            {
                RectTransform hintRect = weaponSwitchHint.rectTransform;
                hintRect.anchorMin = weaponRect.anchorMin;
                hintRect.anchorMax = weaponRect.anchorMax;
                hintRect.pivot = new Vector2(0.5f, 0.5f);
                hintRect.sizeDelta = new Vector2(160f, 22f);
                hintRect.anchoredPosition = new Vector2(center.x, center.y + 22f);
            }
        }

        private Button CreateArrowButton(
            string name,
            Transform parent,
            string glyph,
            UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(
                name,
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image),
                typeof(Button));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(28f, 28f);

            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.14f, 0.11f, 0.09f, 0.92f);

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bg;
            btn.onClick.AddListener(onClick);

            var labelGo = new GameObject(
                "Label",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(TextMeshProUGUI));
            labelGo.transform.SetParent(go.transform, false);
            var labelRect = labelGo.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;

            var tmp = labelGo.GetComponent<TextMeshProUGUI>();
            tmp.text = glyph;
            tmp.fontSize = 20f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(0.97f, 0.86f, 0.48f, 1f);
            tmp.raycastTarget = false;
            if (playerWeaponName != null && playerWeaponName.font != null)
            {
                tmp.font = playerWeaponName.font;
            }

            return btn;
        }

        private void SetWeaponSwitchVisible(bool visible)
        {
            if (prevWeaponButton != null)
            {
                prevWeaponButton.gameObject.SetActive(visible);
            }

            if (nextWeaponButton != null)
            {
                nextWeaponButton.gameObject.SetActive(visible);
            }

            if (weaponSwitchHint != null)
            {
                weaponSwitchHint.gameObject.SetActive(visible);
            }
        }

        private void OnDestroy()
        {
            if (prevWeaponButton != null)
            {
                prevWeaponButton.onClick.RemoveListener(OnPreviousWeaponClicked);
            }

            if (nextWeaponButton != null)
            {
                nextWeaponButton.onClick.RemoveListener(OnNextWeaponClicked);
            }
        }

        private void SetVisible(bool visible)
        {
            if (canvasGroup == null)
            {
                return;
            }

            canvasGroup.alpha = visible ? 1f : 0f;
            canvasGroup.interactable = visible;
            canvasGroup.blocksRaycasts = visible;
        }
    }
}
