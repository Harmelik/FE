using System;
using UnityEngine;

namespace FE.Presentation
{
    /// <summary>
    /// Stores combat presentation speed and cinema mode preferences.
    /// Uses the user-approved 0.8x mockup pacing as the official 1x baseline.
    /// Never mutates global Time.timeScale.
    /// </summary>
    public static class BattlePresentationSettings
    {
        private const string SpeedPrefKey = "FE_CombatSpeedTier";
        private const string CinemaModePrefKey = "FE_CombatCinemaMode";

        /// <summary>
        /// Official 1x baseline pacing factor (0.8x relative to raw fast timings).
        /// </summary>
        public const float BasePaceFactor = 0.8f;

        private static bool initialized;
        private static int speedTier = 1; // 1 = 1x, 2 = 2x
        private static bool isCinemaMode = true;

        public static event Action SettingsChanged;

        public static bool IsDoubleSpeed
        {
            get
            {
                EnsureLoaded();
                return speedTier >= 2;
            }
        }

        public static bool IsCinemaMode
        {
            get
            {
                EnsureLoaded();
                return isCinemaMode;
            }
        }

        public static float EffectiveSpeed => BasePaceFactor * (IsDoubleSpeed ? 2f : 1f);

        public static float ScaleDuration(float baseSeconds)
        {
            return Mathf.Max(0.01f, baseSeconds / EffectiveSpeed);
        }

        public static void ToggleSpeed()
        {
            EnsureLoaded();
            speedTier = speedTier >= 2 ? 1 : 2;
            PlayerPrefs.SetInt(SpeedPrefKey, speedTier);
            PlayerPrefs.Save();
            SettingsChanged?.Invoke();
        }

        public static void ToggleCinemaMode()
        {
            EnsureLoaded();
            isCinemaMode = !isCinemaMode;
            PlayerPrefs.SetInt(CinemaModePrefKey, isCinemaMode ? 1 : 0);
            PlayerPrefs.Save();
            SettingsChanged?.Invoke();
        }

        private static void EnsureLoaded()
        {
            if (initialized)
            {
                return;
            }

            initialized = true;
            speedTier = PlayerPrefs.GetInt(SpeedPrefKey, 1) >= 2 ? 2 : 1;
            isCinemaMode = PlayerPrefs.GetInt(CinemaModePrefKey, 1) != 0;
        }
    }
}
