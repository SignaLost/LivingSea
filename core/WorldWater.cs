using System;

namespace LivingSea.Core;

/// <summary>
///     The world's water seen whole, on a coarse grid of the world generator's heights: which water the outer
///     ocean reaches, how wide the narrowest stretch on the way there is, and which water it does not reach at
///     all. Nothing of the game is touched here, so it can be worked out beside the game's thread.
/// </summary>
internal static class WorldWater
{
    internal const byte Land = 0;
    internal const byte Attached = 1;
    internal const byte Closed = 2;

    /// <summary>One look at the world: a square grid of cells, its center at the world's.</summary>
    internal sealed class Map
    {
        internal int Side;
        internal float Spacing;
        internal float Radius;
        internal float Still;
        internal byte[] Kind;

        /// <summary>For water the ocean reaches: meters to land at the narrowest stretch on the widest way to the ocean.</summary>
        internal float[] Narrowest;

        /// <summary>For water the ocean does not reach: the height its basin holds it at, never above the game's own water. NaN elsewhere.</summary>
        internal float[] Holds;

        /// <summary>For water the ocean reaches: the narrowest way from the ocean to the open middle of the water a cell lies in, in meters from land. A beach on the open sea is as open as that sea.</summary>
        internal float[] Open;

        /// <summary>Land cells counted from the grid's first corner to each corner of the cells, a row and a column longer than the grid, so the land in any square is four lookups.</summary>
        internal int[] LandSum;

        internal int AttachedCells;
        internal int ClosedCells;
        internal int ClosedBodies;
        internal float LargestClosed;

        /// <summary>
        ///     For a map of only the area around a place: where its first cell lies in the whole world's grid, and
        ///     that grid's side. Water such a map finds joined to its edge may still be closed in further out, so
        ///     only what it finds closed in is known.
        /// </summary>
        internal bool Partial;
        internal int OffsetX;
        internal int OffsetZ;
        internal int WholeSide;

        /// <summary>
        ///     The share of the ground within a square around a point that is land, from 0 to 1; the part of the square
        ///     outside the grid is not counted. -1 when it is not known.
        /// </summary>
        internal float LandAround(float x, float z, float reach)
        {
            if (LandSum == null)
            {
                return -1f;
            }

            float middle = (Partial ? WholeSide : Side) * 0.5f;
            int cx = (int)Math.Floor(x / Spacing + middle) - OffsetX;
            int cz = (int)Math.Floor(z / Spacing + middle) - OffsetZ;
            int r = Math.Max(1, (int)Math.Round(reach / Spacing));
            int x0 = Math.Max(0, cx - r);
            int z0 = Math.Max(0, cz - r);
            int x1 = Math.Min(Side, cx + r + 1);
            int z1 = Math.Min(Side, cz + r + 1);

            if (x1 <= x0 || z1 <= z0)
            {
                return -1f;
            }

            int row = Side + 1;
            int land = LandSum[z1 * row + x1] - LandSum[z0 * row + x1] - LandSum[z1 * row + x0] + LandSum[z0 * row + x0];
            return land / (float)((x1 - x0) * (z1 - z0));
        }

        /// <summary>The cell a point of the world lies in, or -1 outside the grid.</summary>
        internal int Cell(float x, float z)
        {
            float middle = (Partial ? WholeSide : Side) * 0.5f;
            int cx = (int)Math.Floor(x / Spacing + middle) - OffsetX;
            int cz = (int)Math.Floor(z / Spacing + middle) - OffsetZ;

            return cx < 0 || cz < 0 || cx >= Side || cz >= Side ? -1 : cz * Side + cx;
        }
    }

    /// <summary>
    ///     Makes the coarse grid from a finer one, each cell as low as the lowest ground read in it, so that a
    ///     channel narrower than a cell still joins what it joins.
    /// </summary>
    internal static float[] Pool(float[] fine, int fineSide, int factor)
    {
        int side = fineSide / factor;
        float[] heights = new float[side * side];

        for (int z = 0; z < side; z++)
        {
            for (int x = 0; x < side; x++)
            {
                float lowest = float.MaxValue;
                bool beyond = false;

                for (int dz = 0; dz < factor; dz++)
                {
                    for (int dx = 0; dx < factor; dx++)
                    {
                        float h = fine[(z * factor + dz) * fineSide + x * factor + dx];

                        beyond |= float.IsNaN(h);
                        lowest = Math.Min(lowest, h);
                    }
                }

                heights[z * side + x] = beyond ? float.NaN : lowest;
            }
        }

        return heights;
    }

    /// <summary>How much of the tide reaches water whose narrowest way to the ocean is this wide: all of it on the open sea, a little far inland.</summary>
    internal static float Share(float narrowest)
    {
        float t = (narrowest - Tuning.InlandNarrow) / (Tuning.InlandOpen - Tuning.InlandNarrow);

        t = t < 0f ? 0f : t > 1f ? 1f : t;
        t = t * t * (3f - 2f * t);

        return Tuning.InlandFloor + (1f - Tuning.InlandFloor) * t;
    }

    /// <summary>How much of a wave's height is left on water this open to the ocean: all of it on the open sea, a part on a lake or inlet behind a narrow channel.</summary>
    internal static float Waves(float open)
    {
        float t = (open - Tuning.InlandNarrow) / (Tuning.InlandOpen - Tuning.InlandNarrow);

        t = t < 0f ? 0f : t > 1f ? 1f : t;
        t = t * t * (3f - 2f * t);

        return Tuning.InlandWaves + (1f - Tuning.InlandWaves) * t;
    }

    /// <summary>The grid a world of this radius takes at this spacing, in cells along a side.</summary>
    internal static int SideFor(float radius, float spacing)
    {
        return (int)Math.Ceiling(2f * radius / spacing) + 2;
    }

    /// <summary>
    ///     Sorts a grid of ground heights into land, water the ocean reaches and water it does not. NaN stands for
    ///     the ocean beyond the world, where the reach begins.
    /// </summary>
    /// <summary>The running count of land cells for <see cref="Map.LandSum" />.</summary>
    internal static int[] LandSums(byte[] kind, int side)
    {
        int row = side + 1;
        int[] sums = new int[row * row];

        for (int z = 0; z < side; z++)
        {
            int across = 0;

            for (int x = 0; x < side; x++)
            {
                across += kind[z * side + x] == Land ? 1 : 0;
                sums[(z + 1) * row + x + 1] = sums[z * row + x + 1] + across;
            }
        }

        return sums;
    }

    internal static Map Solve(float[] heights, int side, float spacing, float radius, float still)
    {
        int cells = side * side;
        Map map = new Map { Side = side, Spacing = spacing, Radius = radius, Still = still, Kind = new byte[cells], Narrowest = new float[cells] };
        float[] width = new float[cells];
        float far = side * spacing * 2f;
        float diagonal = spacing * 1.41421356f;

        for (int i = 0; i < cells; i++)
        {
            width[i] = float.IsNaN(heights[i]) || heights[i] < still ? far : 0f;
        }

        // Meters to the nearest land, swept there and back.
        for (int z = 0; z < side; z++)
        {
            for (int x = 0; x < side; x++)
            {
                int at = z * side + x;
                float w = width[at];

                if (w == 0f)
                {
                    continue;
                }

                if (x > 0) w = Math.Min(w, width[at - 1] + spacing);
                if (z > 0) w = Math.Min(w, width[at - side] + spacing);
                if (x > 0 && z > 0) w = Math.Min(w, width[at - side - 1] + diagonal);
                if (x < side - 1 && z > 0) w = Math.Min(w, width[at - side + 1] + diagonal);
                width[at] = w;
            }
        }

        for (int z = side - 1; z >= 0; z--)
        {
            for (int x = side - 1; x >= 0; x--)
            {
                int at = z * side + x;
                float w = width[at];

                if (w == 0f)
                {
                    continue;
                }

                if (x < side - 1) w = Math.Min(w, width[at + 1] + spacing);
                if (z < side - 1) w = Math.Min(w, width[at + side] + spacing);
                if (x < side - 1 && z < side - 1) w = Math.Min(w, width[at + side + 1] + diagonal);
                if (x > 0 && z < side - 1) w = Math.Min(w, width[at + side - 1] + diagonal);
                width[at] = w;
            }
        }

        // The widest way in from the ocean: always carry on from the water whose way so far is widest.
        float[] key = new float[cells];
        int[] heap = new int[cells];
        int heaped = 0;
        bool[] done = new bool[cells];

        for (int i = 0; i < cells; i++)
        {
            if (float.IsNaN(heights[i]))
            {
                map.Narrowest[i] = far;
                done[i] = true;
                Push(heap, key, ref heaped, i, far);
            }
        }

        while (heaped > 0)
        {
            int at = Pop(heap, key, ref heaped);
            int x = at % side;
            int z = at / side;

            map.Kind[at] = Attached;

            for (int n = 0; n < 4; n++)
            {
                int nx = x + (n == 0 ? 1 : n == 1 ? -1 : 0);
                int nz = z + (n == 2 ? 1 : n == 3 ? -1 : 0);

                if (nx < 0 || nz < 0 || nx >= side || nz >= side)
                {
                    continue;
                }

                int next = nz * side + nx;

                if (done[next] || width[next] == 0f)
                {
                    continue;
                }

                done[next] = true;
                map.Narrowest[next] = Math.Min(map.Narrowest[at], width[next]);
                Push(heap, key, ref heaped, next, map.Narrowest[next]);
            }
        }

        // How open the water a cell lies in is: every cell takes its answer from the neighbor farther from land,
        // so a shore takes that of the water it borders. Farthest from land first.
        map.Open = new float[cells];

        int joined = 0;

        for (int i = 0; i < cells; i++)
        {
            if (map.Kind[i] == Attached)
            {
                joined++;
            }
        }

        float[] nearness = new float[joined];
        int[] order = new int[joined];

        joined = 0;

        for (int i = 0; i < cells; i++)
        {
            if (map.Kind[i] == Attached)
            {
                nearness[joined] = -width[i];
                order[joined++] = i;
            }
        }

        Array.Sort(nearness, order);

        for (int k = 0; k < joined; k++)
        {
            int at = order[k];
            int x = at % side;
            int z = at / side;
            float widest = width[at];
            int toward = -1;

            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx;
                    int nz = z + dz;

                    if ((dx == 0 && dz == 0) || nx < 0 || nz < 0 || nx >= side || nz >= side)
                    {
                        continue;
                    }

                    int next = nz * side + nx;

                    if (map.Kind[next] == Attached && width[next] > widest)
                    {
                        widest = width[next];
                        toward = next;
                    }
                }
            }

            map.Open[at] = toward < 0 ? map.Narrowest[at] : map.Open[toward];
        }

        // How high the land around lets water stand everywhere the ocean does not reach: always carry on from
        // the lowest place reached so far, and nothing behind it can stand lower.
        float[] fill = new float[cells];
        bool[] reached = new bool[cells];
        float most = Math.Max(Tuning.GameSea, still);

        heaped = 0;

        for (int i = 0; i < cells; i++)
        {
            if (map.Kind[i] == Attached)
            {
                fill[i] = still;
                reached[i] = true;
                Push(heap, key, ref heaped, i, -still);
            }
        }

        while (heaped > 0)
        {
            int at = Pop(heap, key, ref heaped);
            int x = at % side;
            int z = at / side;

            for (int n = 0; n < 4; n++)
            {
                int nx = x + (n == 0 ? 1 : n == 1 ? -1 : 0);
                int nz = z + (n == 2 ? 1 : n == 3 ? -1 : 0);

                if (nx < 0 || nz < 0 || nx >= side || nz >= side)
                {
                    continue;
                }

                int next = nz * side + nx;

                if (reached[next])
                {
                    continue;
                }

                reached[next] = true;
                fill[next] = Math.Max(fill[at], heights[next]);
                Push(heap, key, ref heaped, next, -fill[next]);
            }
        }

        map.Holds = new float[cells];

        for (int i = 0; i < cells; i++)
        {
            map.Holds[i] = float.NaN;
        }

        // What is left under water is closed in by land; each body is walked once to be counted.
        float area = spacing * spacing;

        for (int i = 0; i < cells; i++)
        {
            if (float.IsNaN(heights[i]))
            {
                continue;
            }

            if (map.Kind[i] == Attached)
            {
                map.AttachedCells++;
                continue;
            }

            if (width[i] == 0f || done[i])
            {
                continue;
            }

            int size = 0;

            heaped = 0;
            heap[heaped++] = i;
            done[i] = true;

            while (heaped > 0)
            {
                int at = heap[--heaped];
                int x = at % side;
                int z = at / side;

                map.Kind[at] = Closed;
                map.Holds[at] = Math.Min(fill[at], most);
                size++;

                for (int n = 0; n < 4; n++)
                {
                    int nx = x + (n == 0 ? 1 : n == 1 ? -1 : 0);
                    int nz = z + (n == 2 ? 1 : n == 3 ? -1 : 0);

                    if (nx < 0 || nz < 0 || nx >= side || nz >= side)
                    {
                        continue;
                    }

                    int next = nz * side + nx;

                    if (!done[next] && width[next] != 0f)
                    {
                        done[next] = true;
                        heap[heaped++] = next;
                    }
                }
            }

            map.ClosedCells += size;
            map.ClosedBodies++;
            map.LargestClosed = Math.Max(map.LargestClosed, size * area);
        }

        map.LandSum = LandSums(map.Kind, side);
        return map;
    }

    private static void Push(int[] heap, float[] key, ref int count, int cell, float value)
    {
        int at = count++;

        key[cell] = value;

        while (at > 0)
        {
            int parent = (at - 1) / 2;

            if (key[heap[parent]] >= value)
            {
                break;
            }

            heap[at] = heap[parent];
            at = parent;
        }

        heap[at] = cell;
    }

    private static int Pop(int[] heap, float[] key, ref int count)
    {
        int top = heap[0];
        int last = heap[--count];
        float value = key[last];
        int at = 0;

        while (true)
        {
            int child = at * 2 + 1;

            if (child >= count)
            {
                break;
            }

            if (child + 1 < count && key[heap[child + 1]] > key[heap[child]])
            {
                child++;
            }

            if (key[heap[child]] <= value)
            {
                break;
            }

            heap[at] = heap[child];
            at = child;
        }

        if (count > 0)
        {
            heap[at] = last;
        }

        return top;
    }
}
