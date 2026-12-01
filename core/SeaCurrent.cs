using UnityEngine;

namespace LivingSea.Core;

/// <summary>
///     The sea's current, which the swell runs with. Each world has its own way, from its seed, and the current
///     swings slowly off it from day to day, settling on each day's way at the start of the day. It is worked out
///     from the world's seed and clock alone, so every player has the same current.
/// </summary>
internal static class SeaCurrent
{
    /// <summary>
    ///     The current's way at a moment, in degrees clockwise from north: the day before's and the day's, and how far
    ///     it has turned from the one to the other.
    /// </summary>
    internal static void At(int seed, double time, double dayLength, out float from, out float to, out float turned)
    {
        dayLength = System.Math.Max(1.0, dayLength);
        double days = time / dayLength;
        long day = (long)System.Math.Floor(days);
        float into = (float)(days - day);

        from = Bearing(seed, day - 1);
        to = Bearing(seed, day);
        turned = Mathf.Clamp01(into / Tuning.CurrentTurn);
    }

    /// <summary>The way the current settles on for a day.</summary>
    internal static float Bearing(int seed, long day)
    {
        float home = Hash(seed, long.MinValue) * 360f;
        double along = day / (double)Tuning.CurrentDays;
        long step = (long)System.Math.Floor(along);
        float t = (float)(along - step);
        t = t * t * (3f - 2f * t);
        float swing = Mathf.Lerp(Hash(seed, step), Hash(seed, step + 1), t) * 2f - 1f;
        float bearing = home + swing * Tuning.CurrentSwing;

        return bearing - 360f * Mathf.Floor(bearing / 360f);
    }

    /// <summary>A number from 0 to 1 for a world and a step, the same on every machine.</summary>
    private static float Hash(int seed, long step)
    {
        unchecked
        {
            ulong value = (ulong)step * 0x9E3779B97F4A7C15UL ^ (ulong)(uint)seed * 0xBF58476D1CE4E5B9UL;
            value ^= value >> 30;
            value *= 0xBF58476D1CE4E5B9UL;
            value ^= value >> 27;
            value *= 0x94D049BB133111EBUL;
            value ^= value >> 31;

            return (value >> 40) / (float)(1UL << 24);
        }
    }
}
