using System.Collections.Generic;
using UnityEngine;

namespace LivingSea.Core;

/// <summary>
///     The arithmetic of the far waves: which zones lie within reach of the camera, where a zone's four corners
///     are, and how much of a wave is left at a distance.
/// </summary>
internal static class SeaRing
{
    // The game numbers a water tile's corners this way: west-north, east-north, east-south, west-south.
    private static readonly int[] CornerX = { 0, 1, 1, 0 };
    private static readonly int[] CornerZ = { 1, 1, 0, 0 };

    /// <summary>Returns the share of a wave's height left at a distance: all of it up to the start, none from the end.</summary>
    internal static float Fade(float distance, float start, float end)
    {
        return end <= start ? (distance < end ? 1f : 0f) : Mathf.Clamp01((end - distance) / (end - start));
    }

    /// <summary>Returns the zone a coordinate lies in; zones are centered on multiples of their size.</summary>
    internal static int ZoneOf(float coordinate, float size)
    {
        return Mathf.FloorToInt((coordinate + size * 0.5f) / size);
    }

    /// <summary>Returns one number for a pair of zone or corner coordinates.</summary>
    internal static long Key(int x, int z)
    {
        return ((long)x << 32) | (uint)z;
    }

    /// <summary>Returns the key of a zone's corner, shared with the neighbors that meet there.</summary>
    internal static long CornerKey(int zoneX, int zoneZ, int corner)
    {
        return Key(zoneX + CornerX[corner], zoneZ + CornerZ[corner]);
    }

    /// <summary>Gives the world position of a zone's corner.</summary>
    internal static void CornerAt(int zoneX, int zoneZ, int corner, float size, out float x, out float z)
    {
        x = (zoneX + CornerX[corner] - 0.5f) * size;
        z = (zoneZ + CornerZ[corner] - 0.5f) * size;
    }

    /// <summary>Lists the zones any part of which lies within a distance of a point.</summary>
    internal static void ZonesWithin(float x, float z, float distance, float size, List<long> zones)
    {
        zones.Clear();

        int fromX = ZoneOf(x - distance, size);
        int toX = ZoneOf(x + distance, size);
        int fromZ = ZoneOf(z - distance, size);
        int toZ = ZoneOf(z + distance, size);

        for (int zoneZ = fromZ; zoneZ <= toZ; zoneZ++)
        {
            for (int zoneX = fromX; zoneX <= toX; zoneX++)
            {
                float dx = Mathf.Max(0f, Mathf.Abs(x - zoneX * size) - size * 0.5f);
                float dz = Mathf.Max(0f, Mathf.Abs(z - zoneZ * size) - size * 0.5f);

                if (dx * dx + dz * dz < distance * distance)
                {
                    zones.Add(Key(zoneX, zoneZ));
                }
            }
        }
    }

    /// <summary>Gives back the two coordinates of a key.</summary>
    internal static void Unkey(long key, out int x, out int z)
    {
        x = (int)(key >> 32);
        z = (int)(uint)key;
    }
}
