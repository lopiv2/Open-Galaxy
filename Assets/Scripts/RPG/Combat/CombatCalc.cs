using System;

// M03 - Shared damage math (documented, single home for tuning).
public static class CombatCalc
{
    // Player: shield absorbs first; overflow is reduced by armor protection
    // (0..1 from the equipped armor item) and slightly by Endurance
    // (+/-1% per point from 5, clamped to 0.8x..1.2x).
    public static float PlayerHitThroughShield(float overflow, float protection, int endurance)
    {
        if (overflow <= 0f)
            return 0f;

        float afterArmor = overflow * (1f - Clamp01(protection));
        float endFactor = 1f - (endurance - 5) * 0.01f;
        endFactor = Math.Max(0.8f, Math.Min(1.2f, endFactor));
        return Math.Max(1f, afterArmor * endFactor);
    }

    // Enemies: flat reduction by their armor stat (0..1).
    public static float EnemyDamageAfterArmor(float raw, float armor)
    {
        if (raw <= 0f)
            return 0f;

        return Math.Max(1f, raw * (1f - Clamp01(armor)));
    }

    private static float Clamp01(float value)
    {
        return Math.Max(0f, Math.Min(1f, value));
    }
}
