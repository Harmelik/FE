namespace FE.Core
{
    public enum WeaponTriangleColor
    {
        None = 0,
        Red = 1,
        Green = 2,
        Blue = 3
    }

    public enum WeaponTriangleOutcome
    {
        Neutral = 0,
        Advantage = 1,
        Disadvantage = 2
    }

    public readonly struct WeaponTriangleResult
    {
        public static WeaponTriangleResult Neutral => new WeaponTriangleResult(
            WeaponTriangleColor.None,
            WeaponTriangleColor.None,
            WeaponTriangleOutcome.Neutral,
            WeaponTriangleOutcome.Neutral,
            0,
            0,
            0,
            0,
            false,
            false);

        public WeaponTriangleColor AttackerColor { get; }
        public WeaponTriangleColor DefenderColor { get; }
        public WeaponTriangleOutcome AttackerOutcome { get; }
        public WeaponTriangleOutcome DefenderOutcome { get; }
        public int AttackerDamageDelta { get; }
        public int AttackerHitDelta { get; }
        public int DefenderDamageDelta { get; }
        public int DefenderHitDelta { get; }
        public bool IsReversed { get; }
        public bool CanBreakDefender { get; }

        public WeaponTriangleResult(
            WeaponTriangleColor attackerColor,
            WeaponTriangleColor defenderColor,
            WeaponTriangleOutcome attackerOutcome,
            WeaponTriangleOutcome defenderOutcome,
            int attackerDamageDelta,
            int attackerHitDelta,
            int defenderDamageDelta,
            int defenderHitDelta,
            bool isReversed,
            bool canBreakDefender)
        {
            AttackerColor = attackerColor;
            DefenderColor = defenderColor;
            AttackerOutcome = attackerOutcome;
            DefenderOutcome = defenderOutcome;
            AttackerDamageDelta = attackerDamageDelta;
            AttackerHitDelta = attackerHitDelta;
            DefenderDamageDelta = defenderDamageDelta;
            DefenderHitDelta = defenderHitDelta;
            IsReversed = isReversed;
            CanBreakDefender = canBreakDefender;
        }
    }

    /// <summary>
    /// Resolves the color-based weapon triangle (Red > Green > Blue > Red),
    /// Reaver 2x reversal (cancels when both reverse), and Break eligibility.
    /// </summary>
    public static class WeaponTriangleResolver
    {
        public const int StandardDamageDelta = 2;
        public const int StandardHitDelta = 20;

        /// <summary>
        /// When true, initiating with triangle advantage must hit and deal &gt; 0 HP damage
        /// past Shield to inflict Broken; when false, landing the hit is sufficient.
        /// </summary>
        public static bool RequireHpDamageForBreak { get; set; } = true;

        public static WeaponTriangleColor GetColor(WeaponCategory category)
        {
            switch (category)
            {
                case WeaponCategory.Sword:
                case WeaponCategory.Tome:
                    return WeaponTriangleColor.Red;

                case WeaponCategory.Axe:
                case WeaponCategory.Bow:
                    return WeaponTriangleColor.Green;

                case WeaponCategory.Lance:
                case WeaponCategory.Crossbow:
                    return WeaponTriangleColor.Blue;

                default:
                    return WeaponTriangleColor.None;
            }
        }

        public static WeaponTriangleResult Evaluate(
            WeaponProfile attackerWeapon,
            WeaponProfile defenderWeapon,
            bool defenderImmuneToBreak = false)
        {
            if (attackerWeapon == null || defenderWeapon == null)
            {
                return WeaponTriangleResult.Neutral;
            }

            WeaponTriangleColor attackerColor = GetColor(attackerWeapon.Category);
            WeaponTriangleColor defenderColor = GetColor(defenderWeapon.Category);
            if (attackerColor == WeaponTriangleColor.None ||
                defenderColor == WeaponTriangleColor.None ||
                attackerColor == defenderColor)
            {
                return new WeaponTriangleResult(
                    attackerColor,
                    defenderColor,
                    WeaponTriangleOutcome.Neutral,
                    WeaponTriangleOutcome.Neutral,
                    0,
                    0,
                    0,
                    0,
                    false,
                    false);
            }

            bool bothReversed = attackerWeapon.ReversesWeaponTriangle && defenderWeapon.ReversesWeaponTriangle;
            if (bothReversed)
            {
                return new WeaponTriangleResult(
                    attackerColor,
                    defenderColor,
                    WeaponTriangleOutcome.Neutral,
                    WeaponTriangleOutcome.Neutral,
                    0,
                    0,
                    0,
                    0,
                    false,
                    false);
            }

            bool baseAdvantage = Beats(attackerColor, defenderColor);
            bool singleReversed = attackerWeapon.ReversesWeaponTriangle ^ defenderWeapon.ReversesWeaponTriangle;
            bool attackerAdvantage = singleReversed ? !baseAdvantage : baseAdvantage;

            int multiplier = singleReversed ? 2 : 1;
            int dmgDelta = StandardDamageDelta * multiplier;
            int hitDelta = StandardHitDelta * multiplier;

            if (attackerAdvantage)
            {
                return new WeaponTriangleResult(
                    attackerColor,
                    defenderColor,
                    WeaponTriangleOutcome.Advantage,
                    WeaponTriangleOutcome.Disadvantage,
                    dmgDelta,
                    hitDelta,
                    -dmgDelta,
                    -hitDelta,
                    singleReversed,
                    !defenderImmuneToBreak);
            }

            return new WeaponTriangleResult(
                attackerColor,
                defenderColor,
                WeaponTriangleOutcome.Disadvantage,
                WeaponTriangleOutcome.Advantage,
                -dmgDelta,
                -hitDelta,
                dmgDelta,
                hitDelta,
                singleReversed,
                false);
        }

        private static bool Beats(WeaponTriangleColor attacker, WeaponTriangleColor defender)
        {
            return (attacker == WeaponTriangleColor.Red && defender == WeaponTriangleColor.Green)
                || (attacker == WeaponTriangleColor.Green && defender == WeaponTriangleColor.Blue)
                || (attacker == WeaponTriangleColor.Blue && defender == WeaponTriangleColor.Red);
        }
    }
}
