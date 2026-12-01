using System.Collections.Generic;
using LivingSea.Core;
using UnityEngine;

namespace LivingSea.Modules;

// What the water snapshot is told of the ponds and hollows, kept apart from the work itself.
internal static partial class DryHollows
{
    /// <summary>What the water at a point was worked out to be and what is drawn for it there.</summary>
    internal static string DescribeAt(Vector3 point)
    {
        if (_side <= 0 || _scale <= 0f)
        {
            return "nothing worked out yet";
        }

        long key = Key(point.x, point.z);
        WaterVolume tile = null;

        foreach (WaterVolume known in WaterMover.SeaTilesNow)
        {
            if (known && known.m_heightmap && Key(known.m_heightmap.transform.position.x, known.m_heightmap.transform.position.z) == key)
            {
                tile = known;
                break;
            }
        }

        float size = _side * _scale;
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        System.Globalization.CultureInfo plain = System.Globalization.CultureInfo.InvariantCulture;

        text.AppendFormat(plain, "zone {0},{1}", Mathf.RoundToInt(point.x / size), Mathf.RoundToInt(point.z / size));

        if (!tile)
        {
            return text.Append(": no sea tile of the game here").ToString();
        }

        float[] depth = tile.m_normalizedDepth;

        text.AppendFormat(plain, ": sea {0:0.00}, average {1:0.00}, flood {2:0.00}; tile depth {3:0.00} {4:0.00} {5:0.00} {6:0.00}; the game answers {7:0.00}",
            TideState.VanillaSea + WaterMover.Moved, _still, _rise, depth[0], depth[1], depth[2], depth[3], tile.GetWaterSurface(point));

        Material water = tile.m_waterSurface ? tile.m_waterSurface.sharedMaterial : null;

        if (water)
        {

            text.AppendFormat(plain, "; the view through the water is bent by {0:0.000}, at most {1:0.000}", water.GetFloat(RefractionScaleProperty), water.GetFloat(RefractionMaxProperty));
        }

        if (!Shapes.TryGetValue(tile, out Shape shape))
        {
            return text.Append("; tile untouched, all the game's water").ToString();
        }

        int cell = Cell(shape, point);

        if (shape.State == null || cell < 0)
        {
            text.Append("; tile going back to the game's water");
        }
        else
        {
            byte state = shape.State[cell];

            text.Append(state == Hollows.Sea ? "; cell sea" : state == Hollows.Still ? "; cell still" : state == Hollows.Dried ? "; cell dried" : "; cell land");

            if (Lands.TryGetValue(tile, out Land land) && land.Zone.Heights != null)
            {
                text.AppendFormat(plain, ", ground {0:0.00}", land.Zone.Heights[cell] + land.Zone.Y);
            }

            if (shape.Levels != null && !float.IsNaN(shape.Levels[cell]))
            {
                text.AppendFormat(plain, ", basin holds {0:0.00}, rim {1:0.00}", shape.Levels[cell], shape.Rims[cell]);
            }
        }

        if (shape.SeaNow == null || _vertices == null || !tile.m_waterSurface)
        {
            return text.Append("; nothing reshaped").ToString();
        }

        Transform at = tile.m_waterSurface.transform;
        int nearest = -1;
        float best = float.MaxValue;

        for (int i = 0; i < _vertices.Length && i < shape.SeaNow.Length; i++)
        {
            Vector3 world = at.TransformPoint(_vertices[i]);
            float away = (world.x - point.x) * (world.x - point.x) + (world.z - point.z) * (world.z - point.z);

            if (away < best)
            {
                best = away;
                nearest = i;
            }
        }

        if (nearest < 0)
        {
            return text.ToString();
        }

        bool ours = shape.Mesh && shape.Filter && shape.Filter.sharedMesh == shape.Mesh;

        text.AppendFormat(plain, "; nearest sea point {0} share {1:0.00}, drawn at {2:0.00}", shape.SeaWanted[nearest] ? "up" : "sunk", shape.SeaNow[nearest],
            ours ? at.TransformPoint(shape.Mesh.vertices[nearest]).y : at.position.y);

        if (shape.Pond && shape.Pond.activeSelf && shape.PondMesh)
        {
            text.AppendFormat(plain, "; nearest still point {0} share {1:0.00}, drawn at {2:0.00}", shape.StillWanted[nearest] ? "up" : "sunk", shape.StillNow[nearest],
                shape.Pond.transform.TransformPoint(shape.PondMesh.vertices[nearest]).y);
            text.Append(shape.PondMaterial == tile.m_waterSurface.sharedMaterial ? ", sharing the tile's material" : ", with a material of its own");
        }
        else
        {
            text.Append("; no still surface on this tile");
        }

        return text.ToString();
    }

    /// <summary>
    ///     Counts the points where the sea's surface is drawn above the ground over still water's cells or where
    ///     still water is drawn too, and describes the one nearest a place.
    /// </summary>
    internal static string SeaUnderStill(Vector3 near, out int count)
    {
        count = 0;

        if (Shapes.Count == 0 || _vertices == null || _side <= 0 || _scale <= 0f)
        {
            return "";
        }

        System.Globalization.CultureInfo plain = System.Globalization.CultureInfo.InvariantCulture;
        string nearest = "";
        float best = float.MaxValue;
        float half = _side * _scale * 0.5f;
        int row = _side + 1;

        foreach (KeyValuePair<WaterVolume, Shape> pair in Shapes)
        {
            WaterVolume tile = pair.Key;
            Shape shape = pair.Value;

            if (!tile || !tile.m_waterSurface || shape.State == null || shape.SeaNow == null || !shape.Mesh || !Lands.TryGetValue(tile, out Land land) || land.Zone.Heights == null)
            {
                continue;
            }

            Vector3[] sea = shape.Mesh.vertices;
            bool pond = shape.Pond && shape.Pond.activeSelf && shape.PondMesh;
            Vector3[] still = pond ? shape.PondMesh.vertices : null;
            Transform seaAt = tile.m_waterSurface.transform;

            for (int i = 0; i < sea.Length && i < shape.SeaNow.Length; i++)
            {
                if (shape.SeaNow[i] <= 0f)
                {
                    continue;
                }

                Vector3 point = seaAt.TransformPoint(sea[i]);
                float cx = Mathf.Clamp((point.x - (shape.Land.x - half)) / _scale, 0f, _side);
                float cz = Mathf.Clamp((point.z - (shape.Land.z - half)) / _scale, 0f, _side);
                int x0 = Mathf.Min((int)cx, _side - 1);
                int z0 = Mathf.Min((int)cz, _side - 1);
                float fx = cx - x0;
                float fz = cz - z0;
                float[] h = land.Zone.Heights;
                float ground = land.Zone.Y + Mathf.Lerp(Mathf.Lerp(h[z0 * row + x0], h[z0 * row + x0 + 1], fx), Mathf.Lerp(h[(z0 + 1) * row + x0], h[(z0 + 1) * row + x0 + 1], fx), fz);

                if (!(point.y > ground + 0.01f))
                {
                    continue;
                }

                int cell = Mathf.RoundToInt(cz) * row + Mathf.RoundToInt(cx);
                bool overStill = shape.State[cell] == Hollows.Still;
                bool both = pond && shape.StillNow[i] > 0f;

                if (!overStill && !both)
                {
                    continue;
                }

                count++;

                float away = (point.x - near.x) * (point.x - near.x) + (point.z - near.z) * (point.z - near.z);

                if (away >= best)
                {
                    continue;
                }

                best = away;

                int seaCells = 0, stillCells = 0, dried = 0, landCells = 0;

                for (int z = Mathf.Max(0, Mathf.FloorToInt(cz) - Tuning.HollowMargin); z <= Mathf.Min(_side, Mathf.CeilToInt(cz) + Tuning.HollowMargin); z++)
                {
                    for (int x = Mathf.Max(0, Mathf.FloorToInt(cx) - Tuning.HollowMargin); x <= Mathf.Min(_side, Mathf.CeilToInt(cx) + Tuning.HollowMargin); x++)
                    {
                        byte state = shape.State[z * row + x];

                        seaCells += state == Hollows.Sea ? 1 : 0;
                        stillCells += state == Hollows.Still ? 1 : 0;
                        dried += state == Hollows.Dried ? 1 : 0;
                        landCells += state == 0 ? 1 : 0;
                    }
                }

                byte here = shape.State[cell];

                nearest = string.Format(plain, "x {0:0.0}, z {1:0.0} ({2:0} m away): sea drawn at {3:0.00} (share {4:0.00}) over ground {5:0.00}, still water {6}; the cell is {7}{8}; around it {9} sea, {10} still, {11} dried and {12} land cells",
                    point.x, point.z, Mathf.Sqrt(away), point.y, shape.SeaNow[i], ground,
                    both ? string.Format(plain, "drawn at {0:0.00}", shape.Pond.transform.TransformPoint(still[i]).y) : "not drawn there",
                    here == Hollows.Sea ? "sea" : here == Hollows.Still ? "still" : here == Hollows.Dried ? "dried" : "land",
                    shape.Levels != null && !float.IsNaN(shape.Levels[cell]) ? string.Format(plain, " (basin holds {0:0.00}, rim {1:0.00})", shape.Levels[cell], shape.Rims[cell]) : "",
                    seaCells, stillCells, dried, landCells);
            }
        }

        return nearest;
    }

    /// <summary>What is known of one reshaped tile.</summary>
    internal sealed class TileInfo
    {
        internal int Sea;
        internal int Still;
        internal int Dried;
        internal int Land;
        internal float Low = float.NaN;
        internal float High = float.NaN;
        internal float SeaDrawn;
        internal float StillDrawn;
        internal bool Moving;
        internal bool OwnMesh;
        internal MeshRenderer Pond;
        internal Material PondMaterial;
        internal bool PondActive;
    }

    /// <summary>Describes a tile's reshaping, or returns null where the tile is all the game's water.</summary>
    internal static TileInfo Info(WaterVolume tile)
    {
        if (!tile || !Shapes.TryGetValue(tile, out Shape shape))
        {
            return null;
        }

        TileInfo info = new TileInfo
        {
            SeaDrawn = shape.SeaDrawn,
            StillDrawn = shape.StillDrawn,
            Moving = shape.Moving,
            OwnMesh = shape.Mesh && shape.Filter && shape.Filter.sharedMesh == shape.Mesh,
            Pond = shape.Pond ? shape.Pond.GetComponent<MeshRenderer>() : null,
            PondMaterial = shape.PondMaterial,
            PondActive = shape.Pond && shape.Pond.activeSelf
        };

        if (shape.State != null)
        {
            for (int i = 0; i < shape.State.Length; i++)
            {
                byte state = shape.State[i];

                info.Sea += state == Hollows.Sea ? 1 : 0;
                info.Still += state == Hollows.Still ? 1 : 0;
                info.Dried += state == Hollows.Dried ? 1 : 0;
                info.Land += state == 0 ? 1 : 0;

                if (shape.Levels != null && state == Hollows.Still && !float.IsNaN(shape.Levels[i]))
                {
                    info.Low = float.IsNaN(info.Low) ? shape.Levels[i] : Mathf.Min(info.Low, shape.Levels[i]);
                    info.High = float.IsNaN(info.High) ? shape.Levels[i] : Mathf.Max(info.High, shape.Levels[i]);
                }
            }
        }

        return info;
    }

    /// <summary>The renderers of every still surface, shown or not.</summary>
    internal static List<MeshRenderer> StillSurfaces()
    {
        List<MeshRenderer> ponds = new List<MeshRenderer>();

        foreach (Shape shape in Shapes.Values)
        {
            MeshRenderer renderer = shape.Pond ? shape.Pond.GetComponent<MeshRenderer>() : null;

            if (renderer)
            {
                ponds.Add(renderer);
            }
        }

        return ponds;
    }
}
