using System;

namespace LivingSea.Core;

/// <summary>
///     The tide before the weather touches it, worked out from the world clock alone so every machine gets the same
///     value. It adds the five main real tide components: big spring tides and small neap tides, with the sun's share
///     fixed to the clock so the high water of a spring tide always comes at the same hour of the evening.
///     A moon with phases (WeatherOverhaul's) is laid over that: spring tides are brought into step with it, and it
///     sets how large the tides may be.
/// </summary>
internal static class TideClock
{
    private const double TwoPi = Math.PI * 2.0;

    // Hours: N2 (the moon, twice a day), K1, O1 (once a day). The moon's M2 and the sun's S2 are handled apart.
    private static readonly double[] Periods = { 12.65834751, 23.93447213, 25.81933871 };

    // Sizes against M2's 1, typical of an Atlantic coast where the twice-daily tide dominates.
    private static readonly double[] Amplitudes = { 0.19, 0.12, 0.10 };

    private const double MoonPeriod = 12.4206012;

    private const double SunAmplitude = 0.33;

    private const double Total = 1.0 + SunAmplitude + 0.19 + 0.12 + 0.10;

    /// <summary>
    ///     Returns the tide from -1 to 1, scaled so the configured rise and fall are true limits that only the
    ///     biggest spring tides come close to.
    /// </summary>
    internal static float Sample(double days, double eveningHigh, double moonCycleDays)
    {
        double hours = days * 24.0 - eveningHigh;
        double sun = Math.Cos(TwoPi * hours / 12.0);

        double moon = moonCycleDays > 0.0
            ? Math.Cos(TwoPi * hours / 12.0 - 2.0 * TwoPi * days / moonCycleDays)
            : Math.Cos(TwoPi * hours / MoonPeriod);
        double sum = moon + SunAmplitude * sun;

        for (int i = 0; i < Periods.Length; i++)
        {
            sum += Amplitudes[i] * Math.Cos(TwoPi * hours / Periods[i]);
        }

        return (float)(sum / Total);
    }

    /// <summary>
    ///     Returns how lit the moon is, from 0 at the new moon to 1 at the full moon, with day 0 a full moon as
    ///     WeatherOverhaul counts it.
    /// </summary>
    internal static float MoonLight(double days, double cycleDays)
    {
        return (float)((1.0 + Math.Cos(TwoPi * days / cycleDays)) * 0.5);
    }

    /// <summary>How large a moon this lit lets the tide be, between the new moon's and the full moon's share.</summary>
    internal static float MoonAmplitude(float light, float fullMoon, float newMoon)
    {
        return newMoon + (fullMoon - newMoon) * light;
    }
}
