using System.Collections.Generic;
using System.Globalization;
using LivingSea.Common;

namespace LivingSea.Core;

/// <summary>
///     Conditions forced by hand for testing, on this machine only. Nothing here is saved: it is forgotten when the
///     world is left, and the game decides everything again. Forced weather is also shown through the game's own
///     testing override, which the game does not save either.
/// </summary>
internal static class SeaDebug
{
    /// <summary>A stretch of time the weather was forced to one kind, from the moment it was forced until it was let go.</summary>
    internal struct Spell
    {
        internal WeatherKind Kind;
        internal double From;
        internal double Until;
    }

    private static readonly List<Spell> Spells = new List<Spell>();

    /// <summary>The game whose weather is shown, the weather shown in it, and the game's own override it replaced.</summary>
    private static EnvMan _shownIn;
    private static string _shown = "";
    private static string _before = "";

    /// <summary>The tide of the sun and moon, -1 to 1, in place of the clock's; null while the clock decides.</summary>
    internal static float? Tide { get; set; }

    /// <summary>How lit the moon is, 0 to 1, in place of the clock's; null while the clock decides.</summary>
    internal static float? Moon { get; set; }

    /// <summary>Whether a boss fight is going on, in place of the game's; null while the game decides.</summary>
    internal static bool? Boss { get; set; }

    /// <summary>How frozen the sea is, 0 to 1, in place of the season mods'; null while they decide.</summary>
    internal static float? Frozen { get; set; }

    /// <summary>Meters the sea is raised by, or lowered by when below 0, on top of everything else.</summary>
    internal static float Offset { get; set; }

    /// <summary>The kind the weather is forced to now, or null while the game decides it.</summary>
    internal static WeatherKind? Weather => Spells.Count > 0 && double.IsPositiveInfinity(Spells[Spells.Count - 1].Until) ? Spells[Spells.Count - 1].Kind : (WeatherKind?)null;

    /// <summary>True while anything at all is forced.</summary>
    internal static bool Any => Weather.HasValue || Tide.HasValue || Moon.HasValue || Boss.HasValue || Frozen.HasValue || Offset != 0f;

    /// <summary>What is forced now, in a few words, or "nothing".</summary>
    internal static string Describe()
    {
        if (!Any)
        {
            return "nothing";
        }

        CultureInfo plain = CultureInfo.InvariantCulture;
        List<string> parts = new List<string>();

        if (Weather.HasValue)
        {
            parts.Add("weather " + Weather.Value + (_shown.Length > 0 ? " (shown as " + _shown + ")" : ""));
        }

        if (Tide.HasValue)
        {
            parts.Add(string.Format(plain, "tide {0:+0.00;-0.00}", Tide.Value));
        }

        if (Moon.HasValue)
        {
            parts.Add(string.Format(plain, "moon {0:P0} lit", Moon.Value));
        }

        if (Offset != 0f)
        {
            parts.Add(string.Format(plain, "sea moved {0:+0.00;-0.00} m", Offset));
        }

        if (Boss.HasValue)
        {
            parts.Add("boss fight");
        }

        if (Frozen.HasValue)
        {
            parts.Add(string.Format(plain, "{0:P0} frozen", Frozen.Value));
        }

        return string.Join(", ", parts.ToArray());
    }

    /// <summary>
    ///     Forces the weather to one kind from this moment on, and shows the game's first weather of that kind from
    ///     the settings' lists around the player. Returns the weather shown, or "" when the kind has none.
    /// </summary>
    internal static string ForceWeather(WeatherKind kind, double now)
    {
        LetWeatherGo(now);
        Spells.Add(new Spell { Kind = kind, From = now, Until = double.PositiveInfinity });

        return Show(kind);
    }

    /// <summary>Hands the weather back to the game from this moment on; what was forced before still counts, as weather that has passed.</summary>
    internal static void LetWeatherGo(double now)
    {
        if (Weather.HasValue)
        {
            Spell last = Spells[Spells.Count - 1];

            last.Until = now;
            Spells[Spells.Count - 1] = last;
        }

        HandBack();
    }

    /// <summary>
    ///     Shows a weather of the kind through the game's own testing override (what its <c>env</c> command sets),
    ///     so the wind and waves match the forced tide. The override is never saved and is on this machine only.
    /// </summary>
    private static string Show(WeatherKind kind)
    {
        EnvMan env = EnvMan.instance;
        string list = ListOf(kind);

        HandBack();

        if (!env || list.Length == 0)
        {
            return "";
        }

        foreach (string part in list.Split(','))
        {
            string name = part.Trim();

            if (name.Length > 0 && env.m_environments.Exists(e => e.m_name == name))
            {
                _shownIn = env;
                _before = env.m_debugEnv ?? "";
                _shown = name;
                env.m_debugEnv = name;

                return name;
            }
        }

        return "";
    }

    /// <summary>Puts back the game's weather override as it was before Living Sea showed one, unless something has changed it since.</summary>
    private static void HandBack()
    {
        if (_shown.Length > 0 && _shownIn && _shownIn.m_debugEnv == _shown)
        {
            _shownIn.m_debugEnv = _before;
        }

        _shownIn = null;
        _shown = "";
        _before = "";
    }

    /// <summary>The settings' list of weather names for a kind; neutral weather has none.</summary>
    private static string ListOf(WeatherKind kind)
    {
        switch (kind)
        {
            case WeatherKind.Storm: return Cfg.StormWeather.Value ?? "";
            case WeatherKind.HeavyRain: return Cfg.HeavyRainWeather.Value ?? "";
            case WeatherKind.Fog: return Cfg.FogWeather.Value ?? "";
            case WeatherKind.Clear: return Cfg.ClearWeather.Value ?? "";
            default: return "";
        }
    }

    /// <summary>The forced weather at a moment and until when it lasts; false where the game's own weather was.</summary>
    internal static bool SpellAt(double time, out WeatherKind kind, out double until)
    {
        foreach (Spell spell in Spells)
        {
            if (spell.From <= time && time < spell.Until)
            {
                kind = spell.Kind;
                until = spell.Until;

                return true;
            }
        }

        kind = WeatherKind.Neutral;
        until = double.NaN;

        return false;
    }

    /// <summary>When the next forced weather after a moment began, or infinity.</summary>
    internal static double NextSpell(double time)
    {
        double next = double.PositiveInfinity;

        foreach (Spell spell in Spells)
        {
            if (spell.From > time && spell.From < next)
            {
                next = spell.From;
            }
        }

        return next;
    }

    /// <summary>Forgets forced weather that ended before a moment, which no longer has any hold on the sea.</summary>
    internal static void Prune(double before)
    {
        Spells.RemoveAll(spell => spell.Until < before);
    }

    /// <summary>Lets the game decide everything again, forgetting all that was forced.</summary>
    internal static void Reset()
    {
        HandBack();
        Spells.Clear();
        Tide = null;
        Moon = null;
        Boss = null;
        Frozen = null;
        Offset = 0f;
    }
}
