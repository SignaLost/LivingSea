using System.Collections.Generic;
using LivingSea.Common;
using LivingSea.Core;
using UnityEngine;

namespace LivingSea.Modules;

/// <summary>
///     How far the ground looks damp beside the water: up to a set height above it, and only a short way across
///     flat ground. The terrain shader (rewritten to take the higher of two levels) reads one level from its
///     material and one from each point of the ground's mesh. The material is kept just under the sea, so it
///     never darkens dry ground by itself; each point of the mesh near the water carries the water's level with the
///     margin, out to a set distance from the water's edge, and falling away quickly past it. On a slope the
///     margin's height stops the damp look first; on flat ground the distance does. The sea's edge is found between the points of the mesh, so it
///     moves smoothly with the tide; ponds and lakes use their own level the same way.
/// </summary>
internal static class WetGround
{
    private sealed class Ground
    {
        /// <summary>Heights of the ground's points and of a border of its neighbors' around them, row by row.</summary>
        internal float[] Heights;

        internal int Pad;
        internal int Side;
        internal float Scale;
        /// <summary>The lowest and highest of those heights, border included.</summary>
        internal float Low;

        internal float High;

        /// <summary>When the border was read where a neighbor was not loaded yet: read again after a while.</summary>
        internal float RetryAt = float.NaN;

        internal bool Carried;
        internal byte[] State;
        internal float[] Levels;
        internal float Rise = float.NaN;
        internal float Sea = float.NaN;
    }

    private static readonly Dictionary<Heightmap, Ground> Grounds = new Dictionary<Heightmap, Ground>();
    private static readonly Dictionary<Heightmap, WaterVolume> TileOf = new Dictionary<Heightmap, WaterVolume>();
    private static readonly List<Heightmap> GoneGround = new List<Heightmap>();
    private static readonly List<Vector4> Uvs = new List<Vector4>();

    private static float[] _values = new float[0];
    private static int _next;
    private static bool _on;

    /// <summary>The level the terrain material carries for the sea: just under it while the mesh carries the damp shore, else the sea with the margin.</summary>
    internal static float MaterialLevel(float level)
    {
        return TerrainShader.SpotLevels ? level - Tuning.WetFade : level + Tuning.WetMargin;
    }

    /// <summary>The game made a piece of ground's mesh anew, without the levels it carried, and maybe with new heights.</summary>
    internal static void Rebuilt(Heightmap ground)
    {
        Grounds.Remove(ground);
    }

    internal static void Reset()
    {
        Grounds.Clear();
    }

    /// <summary>Keeps the levels on the ground's mesh up to date; called every frame.</summary>
    internal static void Apply(float level)
    {
        bool on = Cfg.Enabled.Value && Cfg.WetShore.Value && TerrainShader.SandFixed && TerrainShader.SpotLevels;

        if (!on)
        {
            if (_on)
            {
                Clear();
            }

            _on = false;

            return;
        }

        _on = true;
        TileOf.Clear();

        foreach (WaterVolume tile in WaterMover.SeaTilesNow)
        {
            if (tile && tile.m_heightmap)
            {
                TileOf[tile.m_heightmap] = tile;
            }
        }

        // When the sea moves every shore's mesh is due at once; a few are written each frame, taking turns, so the
        // work is spread out rather than landing in one frame.
        List<Heightmap> all = Heightmap.GetAllHeightmaps();
        int count = all.Count;
        int writes = 0;
        int start = count == 0 ? 0 : _next % count;

        for (int n = 0; n < count; n++)
        {
            int i = (start + n) % count;
            Heightmap ground = all[i];

            if (ground && ground.m_renderMesh && ground.m_materialInstance && TerrainShader.IsGame(ground.m_materialInstance.shader)
                && Levels(ground, level, writes < Tuning.WetWritesPerFrame) && ++writes == Tuning.WetWritesPerFrame)
            {
                _next = i + 1;
            }
        }

        GoneGround.Clear();

        foreach (Heightmap ground in Grounds.Keys)
        {
            if (!ground)
            {
                GoneGround.Add(ground);
            }
        }

        foreach (Heightmap ground in GoneGround)
        {
            Grounds.Remove(ground);
        }
    }

    /// <summary>Puts the damp levels on a piece of ground's mesh when the water beside it has moved since, if it may work this frame; true when it read or wrote.</summary>
    private static bool Levels(Heightmap map, float level, bool mayWrite)
    {
        bool worked = false;

        if (!Grounds.TryGetValue(map, out Ground ground) || (!float.IsNaN(ground.RetryAt) && Time.unscaledTime >= ground.RetryAt))
        {
            // Reading the heights is work of its own, so it waits its turn as writing does.
            if (!mayWrite)
            {
                return false;
            }

            worked = true;
            Ground read = Read(map);

            if (read == null)
            {
                return true;
            }

            if (ground != null)
            {
                read.Carried = ground.Carried;
            }

            ground = read;
            Grounds[map] = ground;
        }

        byte[] state = null;
        float[] levels = null;
        float[] rims = null;

        if (TileOf.TryGetValue(map, out WaterVolume tile) && DryHollows.ShapeOn(tile, out Heightmap shaped, out byte[] kinds, out float[] still, out float[] stillRims, out int side)
            && shaped == map && side == ground.Side && kinds.Length == (side + 1) * (side + 1))
        {
            state = kinds;
            levels = still;
            rims = stillRims;
        }

        // Ground nowhere near the sea's edge, and with no pond, needs nothing but the material's level.
        bool shore = ground.Low < level && ground.High > level - Tuning.WetFade;

        if (!shore && levels == null)
        {
            if (!ground.Carried || !mayWrite)
            {
                return worked;
            }

            Put(map, null, ground.Side);
            ground.Carried = false;
            ground.Sea = float.NaN;

            return true;
        }

        float rise = DryHollows.Rise;

        if (!mayWrite || (ground.Carried && ground.State == state && ground.Levels == levels && Mathf.Abs(ground.Rise - rise) < Tuning.WetStep && Mathf.Abs(ground.Sea - level) < Tuning.WetStep))
        {
            return worked;
        }

        int row = ground.Side + 1;
        int cells = row * row;

        if (_values.Length < cells)
        {
            _values = new float[cells];
        }

        System.Array.Clear(_values, 0, cells);

        if (shore)
        {
            Sea(ground, state, level);
        }

        if (levels != null)
        {
            Ponds(ground, state, levels, rims, level, rise);
        }

        if (Put(map, _values, ground.Side))
        {
            ground.Carried = true;
            ground.State = state;
            ground.Levels = levels;
            ground.Rise = rise;
            ground.Sea = level;
        }

        return true;
    }

    /// <summary>Copies a piece of ground's heights, with a border of its neighbors' around it; null while the game has not built them.</summary>
    private static Ground Read(Heightmap map)
    {
        int side = map.m_width;
        int row = side + 1;
        float scale = map.m_scale;
        List<float> heights = map.m_heights;

        if (side <= 0 || scale <= 0f || heights == null || heights.Count != row * row)
        {
            return null;
        }

        int pad = Mathf.CeilToInt((Tuning.WetReach + (Tuning.WetMargin + Tuning.WetFade) / Tuning.WetFalloff + scale) / scale);
        int wide = row + 2 * pad;
        Ground ground = new Ground { Heights = new float[wide * wide], Pad = pad, Side = side, Scale = scale, Low = float.MaxValue, High = float.MinValue };
        Vector3 at = map.transform.position;
        float half = side * scale * 0.5f;
        bool missing = false;

        for (int z = 0; z < wide; z++)
        {
            for (int x = 0; x < wide; x++)
            {
                int ix = x - pad;
                int iz = z - pad;
                float height;

                if (ix >= 0 && iz >= 0 && ix <= side && iz <= side)
                {
                    height = heights[iz * row + ix] + at.y;
                }
                else if (!Heightmap.GetHeight(new Vector3(at.x - half + ix * scale, 0f, at.z - half + iz * scale), out height))
                {
                    // A neighbor not loaded yet: the nearest of this ground's own heights stands in until it is.
                    height = heights[Mathf.Clamp(iz, 0, side) * row + Mathf.Clamp(ix, 0, side)] + at.y;
                    missing = true;
                }

                // The border counts too: water just over the edge reaches onto this ground.
                ground.Low = Mathf.Min(ground.Low, height);
                ground.High = Mathf.Max(ground.High, height);
                ground.Heights[z * wide + x] = height;
            }
        }

        ground.RetryAt = missing ? Time.unscaledTime + Tuning.WetRetry : float.NaN;

        return ground;
    }

    /// <summary>
    ///     The sea's damp shore: each point under the sea, and each point within reach of its edge, carries the sea's
    ///     level with the margin, falling away past the reach. The edge is taken between points,
    ///     where the ground crosses the sea's level, so that it moves smoothly as the tide does.
    /// </summary>
    private static void Sea(Ground ground, byte[] state, float level)
    {
        int pad = ground.Pad;
        int side = ground.Side;
        int row = side + 1;
        int wide = row + 2 * pad;
        float scale = ground.Scale;
        float top = level + Tuning.WetMargin;
        float[] h = ground.Heights;

        for (int z = 0; z < wide; z++)
        {
            for (int x = 0; x < wide; x++)
            {
                int w = z * wide + x;

                if (!Wet(ground, state, x, z, level))
                {
                    continue;
                }

                // How far toward its driest dry neighbor the water reaches before the ground rises out of it.
                float reach = -1f;

                for (int k = 0; k < 4; k++)
                {
                    int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0);
                    int nz = z + (k == 2 ? 1 : k == 3 ? -1 : 0);

                    if (nx < 0 || nz < 0 || nx >= wide || nz >= wide || Wet(ground, state, nx, nz, level))
                    {
                        continue;
                    }

                    float rise = h[nz * wide + nx] - h[w];

                    reach = Mathf.Max(reach, rise > 0f ? Mathf.Clamp01((level - h[w]) / rise) * scale : 0f);
                }

                int ix = x - pad;
                int iz = z - pad;

                if (ix >= 0 && iz >= 0 && ix <= side && iz <= side)
                {
                    int c = iz * row + ix;

                    _values[c] = Mathf.Max(_values[c], top);
                }

                // Only the water's edge reaches out over the land.
                if (reach < 0f)
                {
                    continue;
                }

                for (int dz = -pad; dz <= pad; dz++)
                {
                    for (int dx = -pad; dx <= pad; dx++)
                    {
                        int tx = ix + dx;
                        int tz = iz + dz;

                        if (tx < 0 || tz < 0 || tx > side || tz > side)
                        {
                            continue;
                        }

                        float meters = Mathf.Max(0f, Mathf.Sqrt(dx * dx + dz * dz) * scale - reach);
                        float value = top - Tuning.WetFalloff * Mathf.Max(0f, meters - Tuning.WetReach);
                        int c = tz * row + tx;

                        if (value > _values[c])
                        {
                            _values[c] = value;
                        }
                    }
                }
            }
        }
    }

    /// <summary>Whether a point of the bordered grid lies under the sea: below its level, and not in a dried hollow or under still water.</summary>
    private static bool Wet(Ground ground, byte[] state, int x, int z, float level)
    {
        int wide = ground.Side + 1 + 2 * ground.Pad;

        if (ground.Heights[z * wide + x] >= level)
        {
            return false;
        }

        int ix = x - ground.Pad;
        int iz = z - ground.Pad;

        if (state == null || ix < 0 || iz < 0 || ix > ground.Side || iz > ground.Side)
        {
            return true;
        }

        byte kind = state[iz * (ground.Side + 1) + ix];

        return kind != Hollows.Dried && kind != Hollows.Still;
    }

    /// <summary>Each still cell's level with the margin, and past the water's edge the same out to the reach, falling away beyond it.</summary>
    private static void Ponds(Ground ground, byte[] state, float[] levels, float[] rims, float level, float rise)
    {
        int side = ground.Side;
        int row = side + 1;
        int cells = row * row;
        int reach = ground.Pad;

        for (int c = 0; c < cells; c++)
        {
            if (state[c] != Hollows.Still || float.IsNaN(levels[c]))
            {
                continue;
            }

            float top = Hollows.Stands(levels[c], rims[c], level, rise) + Tuning.WetMargin;
            int x = c % row;
            int z = c / row;

            _values[c] = Mathf.Max(_values[c], top);

            // Inside the water its neighbors have their own level; only its edge reaches out over the land.
            bool inside = x > 0 && z > 0 && x < side && z < side
                          && state[c - 1] == Hollows.Still && state[c + 1] == Hollows.Still && state[c - row] == Hollows.Still && state[c + row] == Hollows.Still;

            if (inside)
            {
                continue;
            }

            for (int dz = -reach; dz <= reach; dz++)
            {
                for (int dx = -reach; dx <= reach; dx++)
                {
                    int nx = x + dx;
                    int nz = z + dz;

                    if (nx < 0 || nz < 0 || nx > side || nz > side)
                    {
                        continue;
                    }

                    float value = top - Tuning.WetFalloff * Mathf.Max(0f, Mathf.Sqrt(dx * dx + dz * dz) * ground.Scale - Tuning.WetReach);
                    int n = nz * row + nx;

                    if (value > _values[n])
                    {
                        _values[n] = value;
                    }
                }
            }
        }
    }

    /// <summary>Writes levels, or none, into the third part of a ground mesh's first texture coordinates; false when the mesh does not fit.</summary>
    private static bool Put(Heightmap ground, float[] values, int side)
    {
        Mesh mesh = ground.m_renderMesh;
        int row = side + 1;

        if (!mesh || mesh.vertexCount != row * row)
        {
            return false;
        }

        Uvs.Clear();
        mesh.GetUVs(0, Uvs);

        if (Uvs.Count != row * row)
        {
            return false;
        }

        for (int i = 0; i < Uvs.Count; i++)
        {
            Vector4 uv = Uvs[i];

            uv.z = values == null ? 0f : values[i];
            Uvs[i] = uv;
        }

        mesh.SetUVs(0, Uvs);

        return true;
    }

    /// <summary>The damp level the ground's mesh carries at the point nearest a place, for the water snapshot.</summary>
    internal static string DescribeAt(Heightmap ground, Vector3 point)
    {
        Mesh mesh = ground ? ground.m_renderMesh : null;
        int row = ground ? ground.m_width + 1 : 0;

        if (!mesh || mesh.vertexCount != row * row)
        {
            return "no damp level on its mesh (no mesh of the expected size)";
        }

        Uvs.Clear();
        mesh.GetUVs(0, Uvs);

        if (Uvs.Count != row * row)
        {
            return "no damp level on its mesh (no texture coordinates)";
        }

        Vector3 corner = ground.transform.position - new Vector3(ground.m_width * ground.m_scale * 0.5f, 0f, ground.m_width * ground.m_scale * 0.5f);
        int x = Mathf.Clamp(Mathf.RoundToInt((point.x - corner.x) / ground.m_scale), 0, ground.m_width);
        int z = Mathf.Clamp(Mathf.RoundToInt((point.z - corner.z) / ground.m_scale), 0, ground.m_width);
        float spot = Uvs[z * row + x].z;

        return spot == 0f ? "no damp level on its mesh here" : "damp level on its mesh here " + spot.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Takes the levels off every piece of ground they were put on.</summary>
    private static void Clear()
    {
        foreach (KeyValuePair<Heightmap, Ground> pair in Grounds)
        {
            if (pair.Key && pair.Value.Carried)
            {
                Put(pair.Key, null, pair.Key.m_width);
            }
        }

        Grounds.Clear();
    }
}
