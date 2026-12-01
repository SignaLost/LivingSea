using System;
using LivingSea.Common;
using UnityEngine;

namespace LivingSea.Core;

/// <summary>
///     The sea shrinks from the Forsaken. While a boss's own weather hangs over the fight the water is dragged out, and
///     when the fight ends it comes back in a single wave before settling. Everyone in the fight is under the same
///     event, so they see the same sea.
/// </summary>
internal static class BossTide
{
    /// <summary>Seconds for the sea to be dragged all the way out.</summary>
    private const float OutSeconds = 20f;

    private const float BackSeconds = 8f;

    /// <summary>Seconds the returning wave takes to rise and fall.</summary>
    private const float WaveSeconds = 60f;

    /// <summary>The returning wave's height, as a share of the drawback.</summary>
    private const float WaveShare = 0.5f;

    private static float _out;
    private static float _wave = -1f;
    private static bool _fighting;

    private static string _asked;
    private static string _askedOf;
    private static bool _answer;

    /// <summary>Forgets a fight left behind in the last world.</summary>
    internal static void Reset()
    {
        _out = 0f;
        _wave = -1f;
        _fighting = false;
    }

    /// <summary>Whether a forced weather is a boss's, kept from frame to frame while neither it nor the list changes.</summary>
    private static bool IsBoss(string forced)
    {
        string list = Cfg.BossWeather.Value;

        if (!ReferenceEquals(forced, _asked) || !ReferenceEquals(list, _askedOf))
        {
            _asked = forced;
            _askedOf = list;
            _answer = WeatherTide.Matches(forced, list);
        }

        return _answer;
    }

    /// <summary>The boss whose weather is forced right now, for the console readout.</summary>
    internal static string Weather { get; private set; } = "";

    /// <summary>Meters the fight moves the sea: down while it lasts, briefly up after.</summary>
    internal static float Sample()
    {
        string forced = RandEventSystem.instance ? RandEventSystem.instance.GetEnvOverride() : null;
        bool boss = Cfg.BossTides.Value && (SeaDebug.Boss ?? (!string.IsNullOrEmpty(forced) && IsBoss(forced)));
        float dt = Time.deltaTime;

        Weather = boss ? SeaDebug.Boss.HasValue ? "forced" : forced : "";

        if (boss)
        {
            _fighting = true;
            _wave = -1f;
            _out = Mathf.MoveTowards(_out, 1f, dt / OutSeconds);
        }
        else
        {
            if (_fighting)
            {
                _fighting = false;
                _wave = 0f;
            }

            _out = Mathf.MoveTowards(_out, 0f, dt / BackSeconds);

            if (_wave >= 0f)
            {
                _wave += dt;

                if (_wave >= WaveSeconds)
                {
                    _wave = -1f;
                }
            }
        }

        float wave = 0f;

        if (_wave >= 0f)
        {
            float s = Mathf.Sin((float)Math.PI * _wave / WaveSeconds);
            wave = s * s;
        }

        return Tuning.BossDrawback * (WaveShare * wave - _out);
    }
}
