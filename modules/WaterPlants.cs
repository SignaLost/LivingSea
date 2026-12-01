using System;
using System.Collections.Generic;
using LivingSea.Common;
using LivingSea.Compatibility;
using LivingSea.Core;
using UnityEngine;

namespace LivingSea.Modules;

/// <summary>
///     Keeps the plants of the shallows in step with the water. The game grows them as clutter and draws each patch
///     straight from its renderer's instance array every frame, so rewriting the heights in that array shows on the
///     next frame. With FarLands or SteadyFrame, GpuGrassCompat keeps these plants on that path.
///     Water lilies float on the surface and rest on the ground where the tide has left them dry. Cattails are rooted:
///     they stand on the ground, and only when the water climbs past the middle of the plant does it lift a little off
///     the bottom, and never far.
/// </summary>
internal static class WaterPlants
{
    /// <summary>How far above the ground a lily left dry comes to rest.</summary>
    private const float LilyRest = 0.05f;

    private const string InstanceSuffix = " (Instance)";

    private enum Kind
    {
        Lily,
        Cattail
    }

    /// <summary>One clutter patch's plants: as the game placed them, and what is known of the ground under each.</summary>
    private sealed class Patch
    {
        internal InstanceRenderer Renderer;
        internal Kind Kind;
        internal Matrix4x4[] Placed = Array.Empty<Matrix4x4>();

        /// <summary>Terrain height under each plant.</summary>
        internal float[] Ground = Array.Empty<float>();

        /// <summary>Cattails: the height of the plant's middle above its foot.</summary>
        internal float[] Middle = Array.Empty<float>();

        /// <summary>Cattails: how far the plant's origin sits above its foot.</summary>
        internal float[] Origin = Array.Empty<float>();

        /// <summary>The level of the water at each plant where that is not the sea's: a pond's, or none where the water is left dry; NaN in the sea.</summary>
        internal float[] Water = Array.Empty<float>();

        /// <summary>For a plant on a pond, how high the pond's rim is.</summary>
        internal float[] Rim = Array.Empty<float>();

        /// <summary>Which working-out of the water that was read from.</summary>
        internal int Seen = -1;

        internal int Count = -1;
        internal float Applied = float.NaN;
    }

    /// <summary>A comma-separated setting of names, split once each time it changes.</summary>
    private sealed class Names
    {
        private readonly HashSet<string> _set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private string _from;

        internal bool Has(string list, string material)
        {
            list = list ?? "";

            // A setting hands back the same string until it is changed.
            if (!ReferenceEquals(list, _from))
            {
                _from = list;
                _set.Clear();

                foreach (string part in list.Split(','))
                {
                    if (part.Trim().Length > 0)
                    {
                        _set.Add(part.Trim());
                    }
                }
            }

            // Instanced copies of a material carry a suffix.
            if (material.EndsWith(InstanceSuffix, StringComparison.Ordinal))
            {
                material = material.Substring(0, material.Length - InstanceSuffix.Length);
            }

            return _set.Contains(material);
        }
    }

    /// <summary>One of the game's clutter rules for a water plant, with the heights it grows between as shipped.</summary>
    private sealed class Rule
    {
        internal ClutterSystem.Clutter Clutter;
        internal float MinAlt;
        internal float MaxAlt;
        internal float MaxOceanDepth;
    }

    private static readonly List<Rule> Rules = new List<Rule>();
    private static ClutterSystem _rulesFor;
    private static float _ruleShift;
    private static bool _ruleOn;

    private static readonly Dictionary<InstanceRenderer, Patch> Tracked = new Dictionary<InstanceRenderer, Patch>();
    private static readonly List<InstanceRenderer> Gone = new List<InstanceRenderer>();
    private static readonly Names Lilies = new Names();
    private static readonly Names Cattails = new Names();

    internal static int Patches => Tracked.Count;

    internal static bool IsLily(string material)
    {
        return Lilies.Has(Cfg.LilyMaterials.Value, material);
    }

    internal static bool IsCattail(string material)
    {
        return Cattails.Has(Cfg.CattailMaterials.Value, material);
    }

    /// <summary>Whether a clutter material is one this mod moves, and so must be drawn by the game itself.</summary>
    internal static bool IsWaterPlant(string material)
    {
        return IsLily(material) || IsCattail(material);
    }

    /// <summary>Called as a patch's renderer is enabled, before the game adds the plants to it.</summary>
    internal static void Track(InstanceRenderer renderer)
    {
        if (!renderer || !renderer.m_material || Tracked.ContainsKey(renderer))
        {
            return;
        }

        string material = renderer.m_material.name;

        if (IsLily(material))
        {
            Tracked.Add(renderer, new Patch { Renderer = renderer, Kind = Kind.Lily });
        }
        else if (IsCattail(material))
        {
            Tracked.Add(renderer, new Patch { Renderer = renderer, Kind = Kind.Cattail });
        }
    }

    internal static void Forget(InstanceRenderer renderer)
    {
        Tracked.Remove(renderer);
    }

    /// <summary>Forgets the last world's plants when another is entered.</summary>
    internal static void Reset()
    {
        Tracked.Clear();
    }

    /// <summary>
    ///     Moves the heights the game grows lilies and cattails at with Ocean Offset, so they grow where the average
    ///     sea has them in the water, and lets them grow from half a meter below the average sea to half a meter above.
    /// </summary>
    private static void GrowAroundTheSea()
    {
        ClutterSystem clutter = ClutterSystem.instance;

        if (!clutter)
        {
            return;
        }

        if (clutter != _rulesFor)
        {
            _rulesFor = clutter;
            _ruleShift = 0f;
            _ruleOn = false;
            Rules.Clear();

            foreach (ClutterSystem.Clutter rule in clutter.m_clutter)
            {
                InstanceRenderer renderer = rule.m_prefab ? rule.m_prefab.GetComponent<InstanceRenderer>() : null;

                if (renderer && renderer.m_material && IsWaterPlant(renderer.m_material.name))
                {
                    Rules.Add(new Rule
                    {
                        Clutter = rule,
                        MinAlt = rule.m_minAlt,
                        MaxAlt = rule.m_maxAlt,
                        MaxOceanDepth = rule.m_maxOceanDepth
                    });
                }
            }
        }

        bool on = Cfg.Enabled.Value && (Cfg.WaterLilies.Value || Cfg.Cattails.Value);
        float shift = on ? Cfg.OceanOffset.Value : 0f;

        if ((on == _ruleOn && Mathf.Abs(shift - _ruleShift) < 0.001f) || Rules.Count == 0)
        {
            return;
        }

        _ruleOn = on;
        _ruleShift = shift;

        // The tide leaves the shore between its high and low marks bare of the game's own band, so the band is
        // widened to reach a little above and below the average sea.
        float band = on ? Tuning.PlantBand : 0f;

        foreach (Rule rule in Rules)
        {
            rule.Clutter.m_minAlt = (on ? Mathf.Min(rule.MinAlt, -band) : rule.MinAlt) + shift;
            rule.Clutter.m_maxAlt = (on ? Mathf.Max(rule.MaxAlt, band) : rule.MaxAlt) + shift;

            // A rule with both depths the same has no depth test; one with a test keeps it, moved with the sea.
            if (rule.Clutter.m_minOceanDepth != rule.MaxOceanDepth)
            {
                rule.Clutter.m_maxOceanDepth = Mathf.Max(rule.Clutter.m_minOceanDepth + 0.01f, rule.MaxOceanDepth - shift);
            }
        }

        // Grown under the old heights; the game regrows the grass around the player.
        clutter.ClearAll();
    }

    internal static void Apply(float level)
    {
        GrowAroundTheSea();

        if (Tracked.Count == 0)
        {
            return;
        }

        bool on = Cfg.Enabled.Value;
        bool lilies = on && Cfg.WaterLilies.Value;
        bool cattails = on && Cfg.Cattails.Value;
        float grownAt = ClutterSystem.instance ? ClutterSystem.instance.m_waterLevel : TideState.VanillaSea;
        int water = DryHollows.Version;
        float rise = TideState.FloodRise;

        foreach (Patch p in Tracked.Values)
        {
            InstanceRenderer r = p.Renderer;

            if (!r)
            {
                Gone.Add(r);
                continue;
            }

            int count = r.m_instanceCount;

            bool sorted = p.Seen == water && count == p.Count;

            if (count != p.Count)
            {
                Capture(p, count);
            }

            if (count == 0)
            {
                continue;
            }

            // Turned off, the plants are put back once where the game placed them.
            bool moving = p.Kind == Kind.Lily ? lilies : cattails;
            float wanted = moving ? level : float.NegativeInfinity;

            // Two millimeters is below what can be seen, and saves rewriting every patch every frame.
            if (sorted && (wanted == p.Applied || (moving && Mathf.Abs(wanted - p.Applied) < 0.002f)))
            {
                continue;
            }

            if (!sorted)
            {
                Sort(p, count);
                p.Seen = water;
            }

            Matrix4x4[] live = r.m_instances;

            for (int i = 0; i < count; i++)
            {
                Matrix4x4 m = p.Placed[i];

                if (moving)
                {
                    // A plant on a pond stands at the pond's level, and one whose water is left out rests on the ground.
                    float holds = p.Water[i];
                    float surface = float.IsNaN(holds) ? level : float.IsNegativeInfinity(holds) ? holds : Hollows.Stands(holds, p.Rim[i], level, rise);

                    m.m13 = p.Kind == Kind.Lily ? LilyHeight(p, i, surface - grownAt) : CattailHeight(p, i, surface);
                }

                live[i] = m;
            }

            p.Applied = wanted;
        }

        foreach (InstanceRenderer r in Gone)
        {
            Tracked.Remove(r);
        }

        Gone.Clear();
    }

    /// <summary>On the surface, or on the ground where the surface has dropped below it.</summary>
    private static float LilyHeight(Patch p, int i, float offset)
    {
        return Mathf.Max(p.Placed[i].m13 + offset, p.Ground[i] + LilyRest);
    }

    /// <summary>
    ///     Returns the ground's height, raised by as much as the water stands above the plant's middle, up to <see
    ///     cref="Tuning.CattailLift" />.
    /// </summary>
    private static float CattailHeight(Patch p, int i, float level)
    {
        float lift = Mathf.Clamp(level - (p.Ground[i] + p.Middle[i]), 0f, Tuning.CattailLift);
        return p.Ground[i] + p.Origin[i] + lift;
    }

    /// <summary>Looks up what the water is at each of a patch's plants.</summary>
    private static void Sort(Patch p, int count)
    {
        if (p.Water.Length < count)
        {
            p.Water = new float[count];
            p.Rim = new float[count];
        }

        for (int i = 0; i < count; i++)
        {
            Matrix4x4 m = p.Placed[i];

            Vector3 at = new Vector3(m.m03, 0f, m.m23);
            byte kind = DryHollows.KindAt(at);

            p.Rim[i] = float.NaN;

            if (kind == Hollows.Dried)
            {
                p.Water[i] = float.NegativeInfinity;
            }
            else if (kind != Hollows.Still || !DryHollows.Basin(at, out p.Water[i], out p.Rim[i]))
            {
                p.Water[i] = float.NaN;
            }
        }
    }

    private static void Capture(Patch p, int count)
    {
        Matrix4x4[] live = p.Renderer.m_instances;

        // The game added to a patch already moved: put the moved ones back before copying.
        if (p.Count > 0 && !float.IsNaN(p.Applied))
        {
            int moved = Math.Min(p.Count, count);

            for (int i = 0; i < moved; i++)
            {
                live[i] = p.Placed[i];
            }
        }

        if (p.Placed.Length < count)
        {
            p.Placed = new Matrix4x4[count];
            p.Ground = new float[count];

            if (p.Kind == Kind.Cattail)
            {
                p.Middle = new float[count];
                p.Origin = new float[count];
            }
        }

        // The game thins a patch out with distance and the GPU grass does not: drawn whole, the plants reach as
        // far and stand as thick as the grass around them. The mods ask about the plants as each patch is grown.
        if (p.Count < 0 && GpuGrassCompat.Drawing)
        {
            p.Renderer.m_useLod = false;
        }

        // A patch lies in one piece of terrain or two, so the piece is looked up once and not for every plant.
        Heightmap terrain = Heightmap.FindHeightmap(p.Renderer.transform.position);

        // The plant's mesh, bottom to top, before each instance's own scale.
        float bottom = 0f;
        float height = 1f;

        if (p.Kind == Kind.Cattail && p.Renderer.m_mesh)
        {
            Bounds bounds = p.Renderer.m_mesh.bounds;
            bottom = bounds.min.y;
            height = bounds.size.y;
        }

        for (int i = 0; i < count; i++)
        {
            Matrix4x4 m = live[i];
            p.Placed[i] = m;
            Vector3 at = new Vector3(m.m03, m.m13, m.m23);
            p.Ground[i] = terrain && terrain.GetWorldHeight(at, out float ground) ? ground : GroundAt(at);

            if (p.Kind == Kind.Cattail)
            {
                // The length of the matrix's up column is how tall this instance is scaled.
                float scale = Mathf.Sqrt(m.m01 * m.m01 + m.m11 * m.m11 + m.m21 * m.m21);
                p.Origin[i] = -bottom * scale;
                p.Middle[i] = height * scale * 0.5f;
            }
        }

        p.Count = count;
        p.Applied = float.NaN;
    }

    /// <summary>Terrain height from the heightmap; the physics ray only where no heightmap is loaded.</summary>
    private static float GroundAt(Vector3 point)
    {
        if (Heightmap.GetHeight(point, out float height))
        {
            return height;
        }

        return ZoneSystem.instance ? ZoneSystem.instance.GetGroundHeight(point) : point.y;
    }
}
