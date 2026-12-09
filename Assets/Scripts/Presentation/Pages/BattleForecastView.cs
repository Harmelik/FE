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

        private void Awake()
        {
            ResolveOptionalFields();
            SetVisible(false);
        }

        public void Hide()
        {
            SetVisible(false);
        }

        public void Show(
            CombatForecastResult forecast,
            BattleUnit player,
            BattleUnit enemy,
            string attackerWeaponOverride = null,
            int additionalAffectedEnemyCount = 0)
        {
            if (player == null || enemy == null)
            {
                Hide();
                return;
            }

            ResolveOptionalFields();
            SetVisible(true);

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
                playerWeaponName.text = !string.IsNullOrEmpty(attackerWeaponOverride)
                    ? attackerWeaponOverride
                    : (player.EquippedWeapon != null ? player.EquippedWeapon.DisplayName : string.Empty);
            }

            if (enemyWeaponName != null)
            {
                enemyWeaponName.text = enemy.EquippedWeapon != null
                    ? enemy.EquippedWeapon.DisplayName
                    : string.Empty;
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
                playerCrit.text = $"{playerForecast.CritChance}%";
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
                    ? $"{enemyForecast.CritChance}%"
                    : "--";
            }
        }

        private static string FormatDamageText(CombatSideForecast side)
        {
            return side.CanFollowUp
                ? $"{side.Damage} <color=#FFD966>×{side.AttackCount}</color>"
                : side.Damage.ToString();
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
