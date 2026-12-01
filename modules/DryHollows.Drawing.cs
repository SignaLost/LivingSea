using System;
using System.Collections.Generic;
using LivingSea.Core;
using NullSignal.Shared;
using UnityEngine;

namespace LivingSea.Modules;

// Drawing the answer: aiming each point of a tile's water at its height, easing it there, and the still surfaces.
internal static partial class DryHollows
{
    /// <summary>Has the still surfaces take on the look of their tiles in the next frame, after another mod has restyled them.</summary>
    internal static void Restyled()
    {
        _lookNext = 0f;
    }

    /// <summary>Shades a tile's still water by the same depths as the tile's own, whenever those are set.</summary>
    internal static void Shade(WaterVolume tile, float[] depth)
    {
        if (Shapes.Count != 0 && Shapes.TryGetValue(tile, out Shape shape) && shape.PondMaterial)
        {
            shape.PondMaterial.SetFloatArray(DepthProperty, depth);
        }
    }

    /// <summary>
    ///     Works out where each point of a tile's water mesh is to go: to the sea's level where sea lies on or
    ///     beside it, to the still level where still water does, and otherwise under the lowest ground around it.
    ///     A tile whose water is all sea again is aimed back at the game's own shape.
    /// </summary>
    private static void Aim(WaterVolume tile, Shape shape, Hollows.Zone zone, float level, float rise)
    {
        MeshRenderer surface = tile.m_waterSurface;

        if (!surface)
        {
            return;
        }

        if (!shape.Filter)
        {
            shape.Filter = surface.GetComponent<MeshFilter>();

            if (!shape.Filter || !shape.Filter.sharedMesh)
            {
                return;
            }

            shape.Whole = shape.Filter.sharedMesh;
        }

        if (!Template(shape.Whole))
        {
            return;
        }

        int count = _vertices.Length;

        if (shape.SeaWanted == null)
        {
            shape.SeaWanted = new bool[count];
            shape.StillWanted = new bool[count];
            shape.SeaNow = new float[count];
            shape.StillNow = new float[count];
            shape.Sunk = new float[count];
            shape.Top = new float[count];
            shape.Rim = new float[count];
            shape.SeaFrom = new float[count];
            shape.StillFrom = new float[count];
            shape.SeaLast = new float[count];
            shape.StillLast = new float[count];

            // Until now the tile was drawn as the game has it: sea everywhere.
            for (int i = 0; i < count; i++)
            {
                shape.SeaWanted[i] = true;
                shape.SeaNow[i] = 1f;
                shape.SeaFrom[i] = shape.StillFrom[i] = shape.StillLast[i] = float.NaN;
                shape.SeaLast[i] = surface.transform.position.y;
            }
        }

        // Drawn again even if no point has to move: the ground they are sunk under may have changed.
        shape.Moving = true;
        shape.SeaDrawn = float.NaN;

        if (shape.State == null || zone.Heights == null)
        {
            for (int i = 0; i < count; i++)
            {
                shape.SeaWanted[i] = true;
                shape.StillWanted[i] = false;
            }

            return;
        }

        if (_cellX.Length < count)
        {
            _cellX = new float[count];
            _cellZ = new float[count];
        }

        Transform at = surface.transform;
        float half = _side * _scale * 0.5f;

        for (int i = 0; i < count; i++)
        {
            Vector3 world = at.TransformPoint(_vertices[i]);

            _cellX[i] = (world.x - (shape.Land.x - half)) / _scale;
            _cellZ[i] = (world.z - (shape.Land.z - half)) / _scale;
        }

        if (_wasSea.Length < count)
        {
            _wasSea = new bool[count];
            _wasStill = new bool[count];
        }

        Array.Copy(shape.SeaWanted, _wasSea, count);
        Array.Copy(shape.StillWanted, _wasStill, count);

        Hollows.Around(_cellX, _cellZ, count, shape.State, shape.Levels, shape.Rims, zone.Heights, zone.Y, _side, Tuning.HollowMargin, level, rise,
            shape.SeaWanted, shape.StillWanted, shape.Top, shape.Rim, shape.Sunk);

        // Water that passes from the still surface to the sea's or back is not drained and filled again: the one
        // surface goes at once and the other starts where it was, then moves to its own level.
        for (int i = 0; i < count; i++)
        {
            bool toSea = _wasStill[i] && !_wasSea[i] && shape.SeaWanted[i] && !shape.StillWanted[i];
            bool toStill = _wasSea[i] && !_wasStill[i] && shape.StillWanted[i] && !shape.SeaWanted[i];

            if (toSea)
            {
                shape.SeaFrom[i] = shape.StillNow[i] > 0f ? shape.StillLast[i] : float.NaN;
                shape.SeaNow[i] = 0f;
                shape.StillNow[i] = 0f;
            }
            else if (toStill)
            {
                shape.StillFrom[i] = shape.SeaNow[i] > 0f ? shape.SeaLast[i] : float.NaN;
                shape.SeaNow[i] = 0f;
                shape.StillNow[i] = 0f;
            }
        }

        for (int i = 0; i < count; i++)
        {
            shape.Sunk[i] += zone.Y - Tuning.HollowSink;
        }
    }

    /// <summary>Moves every point that is not yet where it is to be a step on its way, and keeps the still water drawn.</summary>
    private static void Ease()
    {
        float now = Time.unscaledTime;
        float step = float.IsNaN(_last) ? 0f : Mathf.Max(0f, now - _last) / Tuning.HollowEase;

        _last = now;
        Easing = false;

        if (Shapes.Count == 0)
        {
            return;
        }

        float time = WaterVolume.s_waterTime;
        float still = WaterMover.SurfaceAt(_still);
        bool look = Time.unscaledTime >= _lookNext;

        if (look)
        {
            _lookNext = Time.unscaledTime + Tuning.LookSeconds;
        }

        foreach (KeyValuePair<WaterVolume, Shape> pair in Shapes)
        {
            WaterVolume tile = pair.Key;
            Shape shape = pair.Value;

            if (!tile || !tile.m_waterSurface || shape.SeaWanted == null)
            {
                continue;
            }

            if (shape.PondMaterial)
            {
                if (look)
                {
                    FarWaves.Look(shape.PondMaterial, tile.m_waterSurface.sharedMaterial, 0f);
                }

                // The game hands its own tiles the time each frame; this surface is not among them.
                shape.PondMaterial.SetFloat(WaterTimeProperty, time);
            }

            float sea = tile.m_waterSurface.transform.position.y;
            bool moved = shape.Moving;

            if (moved)
            {
                // The last step is drawn too, so moved stays as it was.
                bool more = Step(shape.SeaNow, shape.SeaWanted, step);

                more |= Step(shape.StillNow, shape.StillWanted, step);
                shape.Moving = more;
                Easing |= more;
            }

            // The sunk points are fixed to the ground, not to the surface they hang from.
            // A pond with the sea over its rim, or in a flood, rises with every step the water takes.
            bool rising = shape.Pond && shape.Pond.activeSelf && (sea != shape.SeaDrawn || _rise != shape.RiseDrawn);

            if (moved || rising || float.IsNaN(shape.SeaDrawn) || Mathf.Abs(sea - shape.SeaDrawn) >= Tuning.HollowRedraw || still != shape.StillDrawn)
            {
                Draw(tile, shape, sea, still);
            }

            if (!shape.Moving && shape.State == null)
            {
                Gone.Add(tile);
            }
        }

        foreach (WaterVolume tile in Gone)
        {
            Release(Shapes[tile]);
            Shapes.Remove(tile);
        }

        Gone.Clear();
    }

    /// <summary>Moves each point's share toward what is wanted of it; true while any is still on its way.</summary>
    private static bool Step(float[] now, bool[] wanted, float step)
    {
        bool moving = false;

        for (int i = 0; i < now.Length; i++)
        {
            float target = wanted[i] ? 1f : 0f;

            if (now[i] != target)
            {
                now[i] = Mathf.MoveTowards(now[i], target, step);
                moving |= now[i] != target;
            }
        }

        return moving;
    }

    /// <summary>Gives a tile's sea surface, and its still surface where it has one, their points at the heights they have reached.</summary>
    private static void Draw(WaterVolume tile, Shape shape, float sea, float still)
    {
        Transform at = tile.m_waterSurface.transform;
        float tall = at.lossyScale.y > 0f ? at.lossyScale.y : 1f;
        int count = _vertices.Length;

        if (_points.Length != count)
        {
            _points = new Vector3[count];
        }

        if (!shape.Mesh)
        {
            shape.Mesh = UnityEngine.Object.Instantiate(_template);
            shape.Mesh.name = "Living Sea water";
            shape.Mesh.hideFlags = HideFlags.DontSave;
        }

        Bounds box = Place(shape.SeaNow, shape.SeaWanted, shape.SeaFrom, shape.SeaLast, shape.Sunk, null, null, sea, sea, tall, shape.Whole.bounds, out _);

        shape.Mesh.vertices = _points;
        shape.Mesh.bounds = box;
        shape.Filter.sharedMesh = shape.Mesh;
        shape.SeaDrawn = sea;

        // Each point of the still surface stands at its own pond's level, on a surface that sits at the average sea's.
        box = Place(shape.StillNow, shape.StillWanted, shape.StillFrom, shape.StillLast, shape.Sunk, shape.Top, shape.Rim, sea, still, tall, shape.Whole.bounds, out bool any);
        shape.StillDrawn = still;
        shape.RiseDrawn = _rise;

        if (!any)
        {
            if (shape.Pond)
            {
                if (shape.Pond.activeSelf)
                {
                    WaterSnapshot.Event("still surface of tile " + WaterSnapshot.ZoneName(shape.Land) + " hidden: no point of it is up");
                }

                shape.Pond.SetActive(false);
            }

            return;
        }

        bool shown = shape.Pond && shape.Pond.activeSelf;

        if (!shape.Pond && !Pond(tile, shape))
        {
            return;
        }

        Vector3 place = at.position;

        place.y = still;
        shape.Pond.transform.position = place;
        shape.PondMesh.vertices = _points;
        shape.PondMesh.bounds = box;

        if (!shown)
        {
            WaterSnapshot.Event(string.Format(System.Globalization.CultureInfo.InvariantCulture, "still surface of tile {0} shown at {1:0.00}, its points from {2:0.00} to {3:0.00} m",
                WaterSnapshot.ZoneName(shape.Land), still, place.y + box.min.y, place.y + box.max.y));
        }

        shape.Pond.SetActive(true);
    }

    /// <summary>
    ///     Fills the points of one surface: at the water's height by each point's share, and the rest of the way
    ///     down to where it is sunk. The water's height is the surface's own, or with basins given, what each
    ///     point's basin stands at now with the sea where it is. Returns the box around the points, which the
    ///     game's own is widened to.
    /// </summary>
    private static Bounds Place(float[] now, bool[] wanted, float[] from, float[] last, float[] sunk, float[] holds, float[] rims, float sea, float surface, float tall, Bounds whole, out bool any)
    {
        float lowest = 0f;
        float highest = 0f;

        // Levels are the sea's; the drawn surfaces may sit a fixed way off them.
        float drawn = WaterMover.SurfaceAt(0f);
        float seaLevel = sea - drawn;

        any = false;

        for (int i = 0; i < _points.Length; i++)
        {
            Vector3 point = _vertices[i];
            float share = now[i];
            float top = holds == null || share <= 0f ? surface : drawn + Hollows.Stands(holds[i], rims[i], seaLevel, _rise);
            float moved = top - surface;

            // A point that took over from the other surface starts where that one was; one that drains goes
            // under the ground, and one that is there or draining has no start of its own any more.
            if (share >= 1f || !wanted[i])
            {
                from[i] = float.NaN;
            }

            if (share < 1f)
            {
                // Smooth at both ends, so water neither starts nor stops with a jerk.
                float eased = share * share * (3f - 2f * share);
                float start = float.IsNaN(from[i]) ? Mathf.Min(sunk[i] - top, 0f) : from[i] - top;

                moved += start * (1f - eased);
            }

            last[i] = surface + moved;
            moved /= tall;
            point.y += moved;
            lowest = Mathf.Min(lowest, moved);
            highest = Mathf.Max(highest, moved);
            any |= share > 0f;
            _points[i] = point;
        }

        // A point sunk under deep ground, or a pond above the surface it is drawn with, must not get culled as out of sight.
        Vector3 min = whole.min;
        Vector3 max = whole.max;

        min.y += lowest;
        max.y += highest;
        whole.SetMinMax(min, max);

        return whole;
    }

    /// <summary>Makes the surface a tile's still water is drawn with: a copy of its own that has no waves.</summary>
    private static bool Pond(WaterVolume tile, Shape shape)
    {
        if (_cannotDraw)
        {
            return false;
        }

        try
        {
            GameObject pond = FarWaves.Copy(tile, "Living Sea still water", out _, out Material material);
            MeshFilter filter = pond ? pond.GetComponent<MeshFilter>() : null;

            if (!filter)
            {
                if (pond)
                {
                    UnityEngine.Object.Destroy(pond);
                }

                throw new InvalidOperationException("the water's surface has no mesh");
            }

            // The water's shader takes its waves from the wind only where it is told to use the world's; told not
            // to, it has none, while the depths at the tile's corners still shade it as they do the game's water.
            material.SetFloat(GlobalWindProperty, 0f);
            material.SetFloatArray(DepthProperty, tile.m_normalizedDepth);

            shape.Pond = pond;
            shape.PondMaterial = material;
            shape.PondMesh = UnityEngine.Object.Instantiate(_template);
            shape.PondMesh.name = "Living Sea still water";
            shape.PondMesh.hideFlags = HideFlags.DontSave;
            filter.sharedMesh = shape.PondMesh;

            return true;
        }
        catch (Exception e)
        {
            _cannotDraw = true;
            Log.LogWarning("Ponds and lakes could not be drawn at their own level: " + e.Message);

            return false;
        }
    }

    /// <summary>
    ///     Readies the mesh the reshaped ones are made from: the game's own where its points can be read, and
    ///     otherwise a flat grid of the same size.
    /// </summary>
    private static bool Template(Mesh whole)
    {
        if (_source == whole)
        {
            return _template;
        }

        _source = whole;
        _template = null;

        if (whole.isReadable)
        {
            _template = whole;
            _ownTemplate = false;
            _vertices = whole.vertices;
        }
        else
        {
            _template = Grid(whole.bounds);
            _ownTemplate = true;
            _vertices = _template.vertices;
        }

        return _template;
    }

    /// <summary>Returns a flat grid mesh over the same ground as the game's water mesh.</summary>
    private static Mesh Grid(Bounds bounds)
    {
        const int Cells = 32;

        int row = Cells + 1;
        Vector3[] vertices = new Vector3[row * row];
        Vector3[] normals = new Vector3[row * row];
        Vector4[] tangents = new Vector4[row * row];
        Vector2[] uv = new Vector2[row * row];
        int[] triangles = new int[Cells * Cells * 6];

        for (int z = 0; z < row; z++)
        {
            for (int x = 0; x < row; x++)
            {
                float u = (float)x / Cells;
                float v = (float)z / Cells;
                int i = z * row + x;

                vertices[i] = new Vector3(bounds.min.x + bounds.size.x * u, 0f, bounds.min.z + bounds.size.z * v);
                normals[i] = new Vector3(0f, 1f, 0f);
                tangents[i] = new Vector4(1f, 0f, 0f, -1f);
                uv[i] = new Vector2(u, v);
            }
        }

        for (int z = 0, t = 0; z < Cells; z++)
        {
            for (int x = 0; x < Cells; x++)
            {
                int i = z * row + x;

                triangles[t++] = i;
                triangles[t++] = i + row;
                triangles[t++] = i + 1;
                triangles[t++] = i + 1;
                triangles[t++] = i + row;
                triangles[t++] = i + row + 1;
            }
        }

        Mesh grid = new Mesh { name = "Living Sea water grid", hideFlags = HideFlags.DontSave };

        grid.vertices = vertices;
        grid.normals = normals;
        grid.tangents = tangents;
        grid.uv = uv;
        grid.triangles = triangles;
        grid.bounds = bounds;

        return grid;
    }

    /// <summary>Hands a tile the game's own water back and takes away what was drawn for it.</summary>
    private static void Release(Shape shape)
    {
        WaterSnapshot.Event("tile " + WaterSnapshot.ZoneName(shape.Land) + " handed back to the game's own water");

        if (shape.Filter && shape.Whole)
        {
            shape.Filter.sharedMesh = shape.Whole;
        }

        if (shape.Mesh)
        {
            UnityEngine.Object.Destroy(shape.Mesh);
        }

        if (shape.PondMaterial)
        {
            UnityEngine.Object.Destroy(shape.PondMaterial);
        }

        if (shape.PondMesh)
        {
            UnityEngine.Object.Destroy(shape.PondMesh);
        }

        if (shape.Pond)
        {
            UnityEngine.Object.Destroy(shape.Pond);
        }

        if (ByZone.TryGetValue(shape.Zone, out Shape listed) && listed == shape)
        {
            ByZone.Remove(shape.Zone);
        }
    }
}
