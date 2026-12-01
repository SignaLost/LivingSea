using System;
using System.Collections.Generic;

namespace LivingSea.Core;

/// <summary>
///     Decides what the water over a stretch of ground is: sea, where the sea reaches it; still water, in ponds
///     and lakes that land closes in; or nothing, in small, shallow hollows and in films of water away from
///     anything deeper. A pond or lake fills to the lowest point of its own rim, but no higher than the level
///     the game puts water at; rims are measured from the average sea, so the tide does not change them. A
///     flood raises it as it raises the sea, and once the sea stands over its rim it stands as high as the
///     sea, without ever changing hands. Arithmetic only, so it can run beside the game's thread; one search
///     at a time.
/// </summary>
internal static class Hollows
{
    internal const byte Sea = 1;
    internal const byte Dried = 2;
    internal const byte Still = 3;

    /// <summary>One zone's ground: where it is, its heights row by row, and whether it is swamp.</summary>
    internal sealed class Zone
    {
        internal float X;
        internal float Y;
        internal float Z;
        internal float[] Heights;
        internal bool Swamp;
    }

    /// <summary>One body of water that was left dry: its size, its depth and where its deepest spot is.</summary>
    internal struct Spot
    {
        internal float Area;
        internal float Depth;
        internal float X;
        internal float Z;
    }

    /// <summary>What a search found: for each zone the state of its cells, or null where nothing is left dry.</summary>
    internal sealed class Answer
    {
        internal byte[][] States;

        /// <summary>For each zone with still water, the height water stands at in each cell's basin, or NaN outside any.</summary>
        internal float[][] Levels;

        /// <summary>For the same zones, the height of the rim around each cell: where the sea comes over it.</summary>
        internal float[][] Rims;
        internal bool Skipped;
        internal int Closed;
        internal int Left;
        internal int Large;
        internal int Deep;
        internal int Swamp;
        internal int Held;
        internal float DriedArea;
        internal float StillArea;
        internal float StillLow = float.MaxValue;
        internal float StillHigh = float.MinValue;
        internal List<Spot> Spots = new List<Spot>();
    }

    private static readonly List<WetMap.Body> Bodies = new List<WetMap.Body>();
    private static readonly List<WetMap.Body> Basins = new List<WetMap.Body>();
    private static readonly List<WetMap.Body> Ponds = new List<WetMap.Body>();
    private static readonly List<WetMap.Body> Whole = new List<WetMap.Body>();
    private static readonly List<byte> Judged = new List<byte>();
    private static readonly Stack<int> Work = new Stack<int>();
    private static readonly List<int> Lapped = new List<int>();
    private static readonly List<int> Reached = new List<int>();
    private static readonly List<byte> Pools = new List<byte>();
    private static readonly List<byte> Verdicts = new List<byte>();

    private static float[] _ground = new float[0];
    private static float[] _fill = new float[0];
    private static float[] _pond = new float[0];
    private static float[] _brim = new float[0];
    private static int[] _body = new int[0];
    private static int[] _basin = new int[0];
    private static int[] _reach = new int[0];
    private static bool[] _swamp = new bool[0];
    private static bool[] _seen = new bool[0];
    private static byte[] _state = new byte[0];

    private static float[] _heapKey = new float[0];
    private static int[] _heapCell = new int[0];
    private static int[] _pit = new int[0];
    private static int _heaped;

    private static Zone[] _filledFor;
    private static float _filledAt = float.NaN;
    private static WorldWater.Map _filledWith;

    /// <summary>
    ///     How high a basin's water stands now: what its rim lets it hold, raised by a flood as far as the rim,
    ///     or the sea's own height once the sea has come over the rim, whichever is higher. NaN outside any basin.
    /// </summary>
    internal static float Stands(float pond, float rim, float sea, float rise)
    {
        // A flood fills a basin no higher than its rim; past that the water would run off over the land.
        float stands = Math.Min(pond + rise, Math.Max(pond, rim));

        return sea > rim && sea > stands ? sea : stands;
    }

    /// <summary>
    ///     Works out the water over the zones given, with the sea at one level, the average sea at another, and
    ///     a flood's rise. A zone's cells come back only where some of them are still water or left dry.
    /// </summary>
    internal static Answer Solve(Zone[] zones, int side, float scale, float level, float still, float rise, WorldWater.Map world = null)
    {
        Answer answer = new Answer { States = new byte[zones.Length][], Levels = new float[zones.Length][], Rims = new float[zones.Length][] };
        float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;

        foreach (Zone zone in zones)
        {
            minX = Math.Min(minX, zone.X);
            minZ = Math.Min(minZ, zone.Z);
            maxX = Math.Max(maxX, zone.X);
            maxZ = Math.Max(maxZ, zone.Z);
        }

        if (zones.Length == 0)
        {
            return answer;
        }

        int row = side + 1;
        float half = side * scale * 0.5f;
        float left = minX - half;
        float low = minZ - half;
        long wide = (long)Math.Round((maxX - minX) / scale) + row;
        long high = (long)Math.Round((maxZ - minZ) / scale) + row;

        // Zones far apart, as for a moment after a portal, are not one place; the next search has them sorted out.
        if (wide * high > Tuning.HollowCells)
        {
            answer.Skipped = true;

            return answer;
        }

        int width = (int)wide;
        int height = (int)high;
        int cells = width * height;

        if (_ground.Length < cells)
        {
            _ground = new float[cells];
            _fill = new float[cells];
            _pond = new float[cells];
            _brim = new float[cells];
            _body = new int[cells];
            _basin = new int[cells];
            _reach = new int[cells];
            _swamp = new bool[cells];
            _seen = new bool[cells];
            _state = new byte[cells];
            _heapKey = new float[cells];
            _heapCell = new int[cells];
            _pit = new int[cells];
            _filledFor = null;
        }

        // The rims depend on the ground and the average sea alone, so they are only found again when those change.
        bool same = _filledFor != null && _filledFor.Length == zones.Length && _filledAt == still && ReferenceEquals(_filledWith, world);

        for (int z = 0; same && z < zones.Length; z++)
        {
            same = ReferenceEquals(_filledFor[z], zones[z]);
        }

        if (!same)
        {
            for (int i = 0; i < cells; i++)
            {
                _ground[i] = float.NaN;
                _swamp[i] = false;
            }

            foreach (Zone zone in zones)
            {
                if (zone.Heights == null)
                {
                    continue;
                }

                int ox = (int)Math.Round((zone.X - half - left) / scale);
                int oz = (int)Math.Round((zone.Z - half - low) / scale);

                for (int y = 0; y < row; y++)
                {
                    for (int x = 0; x < row; x++)
                    {
                        int at = (oz + y) * width + ox + x;

                        _ground[at] = zone.Heights[y * row + x] + zone.Y;
                        _swamp[at] |= zone.Swamp;
                    }
                }
            }

            Fill(width, height, still, world, left, low, scale);

            // The game's own water level is as high as a pond may stand, however high its rim.
            float most = Math.Max(Tuning.GameSea, still);

            for (int i = 0; i < cells; i++)
            {
                _pond[i] = _fill[i] > still + Tuning.HollowRim ? Math.Min(_fill[i], most) : float.NaN;
                _brim[i] = _pond[i] - Tuning.HollowFilm;
            }

            _filledFor = (Zone[])zones.Clone();
            _filledAt = still;
            _filledWith = world;
        }

        // Only water deeper than a film joins one place to another: the sea where it stands now, and each
        // basin's water where its rim lets it stand.
        WetMap.Bodies(_ground, width, height, level - Tuning.HollowFilm, _body, Bodies, Work);
        WetMap.Bodies(_ground, width, height, _brim, _basin, Basins, Work);

        // Everything one fill covers is one pond, however thin the water between its deeper parts.
        WetMap.Bodies(_ground, width, height, _pond, _reach, Ponds, Work);

        float area = scale * scale;

        // A pond holds still water if its deeper parts together are large or deep enough, and nothing
        // otherwise; every part of it gets the same answer.
        Verdicts.Clear();
        Whole.Clear();
        Judged.Clear();

        for (int i = 0; i < Ponds.Count; i++)
        {
            Whole.Add(new WetMap.Body { Deepest = -1f });
            Judged.Add(0);
        }

        foreach (WetMap.Body found in Basins)
        {
            int deepest = found.DeepY * width + found.DeepX;

            // The swamp keeps the game's water, which is judged below with the sea's own.
            if (_swamp[deepest])
            {
                continue;
            }

            int pond = _reach[deepest] - 1;
            WetMap.Body whole = Whole[pond];

            whole.Cells += found.Cells;

            if (found.Deepest > whole.Deepest)
            {
                whole.Deepest = found.Deepest;
                whole.DeepX = found.DeepX;
                whole.DeepY = found.DeepY;
            }

            Whole[pond] = whole;
        }

        for (int i = 0; i < Whole.Count; i++)
        {
            WetMap.Body whole = Whole[i];

            if (whole.Cells == 0)
            {
                continue;
            }

            answer.Closed++;

            if (Kept(whole, width, area, answer))
            {
                int deepest = whole.DeepY * width + whole.DeepX;
                float stands = Stands(_pond[deepest], _fill[deepest], level, rise);

                Judged[i] = Still;
                answer.Held++;
                answer.StillLow = Math.Min(answer.StillLow, stands);
                answer.StillHigh = Math.Max(answer.StillHigh, stands);
            }
            else
            {
                Judged[i] = Dried;
                Leave(whole, area, left, low, scale, answer);
            }
        }

        foreach (WetMap.Body found in Basins)
        {
            int deepest = found.DeepY * width + found.DeepX;

            Verdicts.Add(_swamp[deepest] ? (byte)0 : Judged[_reach[deepest] - 1]);
        }

        // Water the sea has left behind when the tide went out, or that stands over land only while the sea is high.
        Pools.Clear();

        foreach (WetMap.Body found in Bodies)
        {
            byte verdict = Sea;

            if (!found.Open)
            {
                int deepest = found.DeepY * width + found.DeepX;
                int basin = _basin[deepest];

                if (basin != 0 && Verdicts[basin - 1] == Still)
                {
                    // Around a pond: the pond's own water, and the sea's as soon as the sea stands over the pond's
                    // rim, as the pond is. This water is closed off only while the sea is less than a film over the
                    // rim, so leaving it dry would drain the pond's shore until the sea rose further.
                    verdict = level > _fill[deepest] ? Sea : Still;
                }
                else if (basin != 0 && Verdicts[basin - 1] != 0)
                {
                    // Around a basin already judged dry.
                    verdict = Dried;
                }
                else if (basin != 0 || float.IsNaN(_pond[deepest]))
                {
                    answer.Closed++;

                    if (!Kept(found, width, area, answer))
                    {
                        verdict = Dried;
                        Leave(found, area, left, low, scale, answer);
                    }
                }
                else
                {
                    // In a basin, above what its rim lets it hold, and the sea does not reach it.
                    verdict = Dried;
                    answer.Closed++;
                    Leave(found, area, left, low, scale, answer);
                }
            }

            Pools.Add(verdict);
        }

        for (int i = 0; i < cells; i++)
        {
            float ground = _ground[i];
            bool underSea = ground < level;

            if (!underSea && !(ground < _pond[i]))
            {
                _state[i] = 0;
            }
            else if (_swamp[i])
            {
                _state[i] = underSea ? Sea : (byte)0;
            }
            else if (_basin[i] != 0 && Verdicts[_basin[i] - 1] == Still && !(level > _fill[i]))
            {
                _state[i] = Still;
            }
            else if (_basin[i] != 0 && Verdicts[_basin[i] - 1] == Still)
            {
                // With the sea over its rim a pond stands exactly as high as the sea, and is drawn as the sea's
                // own water, so that no two surfaces lie in one place.
                _state[i] = underSea ? Sea : (byte)0;
            }
            else if (_body[i] != 0 && Bodies[_body[i] - 1].Open)
            {
                _state[i] = Sea;
            }
            else if (_basin[i] != 0 && Verdicts[_basin[i] - 1] != 0)
            {
                _state[i] = Verdicts[_basin[i] - 1];
            }
            else if (_body[i] != 0)
            {
                _state[i] = Pools[_body[i] - 1];
            }
            else
            {
                _state[i] = underSea ? Dried : (byte)0;
            }
        }

        // A film belongs to the water that reaches it: the sea's first, then still water's.
        Lap(width, height, Sea, level, rise);
        Lap(width, height, Still, level, rise);

        for (int i = 0; i < cells; i++)
        {
            if (_state[i] == Dried && _ground[i] < level)
            {
                answer.DriedArea += area;
            }
            else if (_state[i] == Still && _ground[i] < Stands(_pond[i], _fill[i], level, rise))
            {
                answer.StillArea += area;
            }
        }

        for (int z = 0; z < zones.Length; z++)
        {
            Zone zone = zones[z];

            if (zone.Heights == null)
            {
                continue;
            }

            int ox = (int)Math.Round((zone.X - half - left) / scale);
            int oz = (int)Math.Round((zone.Z - half - low) / scale);
            bool any = false;
            bool held = false;

            for (int y = 0; y < row; y++)
            {
                for (int x = 0; x < row; x++)
                {
                    byte state = _state[(oz + y) * width + ox + x];

                    any |= state == Dried || state == Still;
                    held |= state == Still;
                }
            }

            if (!any)
            {
                continue;
            }

            byte[] states = new byte[row * row];
            float[] levels = held ? new float[row * row] : null;
            float[] rims = held ? new float[row * row] : null;

            for (int y = 0; y < row; y++)
            {
                Array.Copy(_state, (oz + y) * width + ox, states, y * row, row);

                if (held)
                {
                    Array.Copy(_pond, (oz + y) * width + ox, levels, y * row, row);
                    Array.Copy(_fill, (oz + y) * width + ox, rims, y * row, row);
                }
            }

            answer.States[z] = states;
            answer.Levels[z] = levels;
            answer.Rims[z] = rims;
        }

        return answer;
    }

    /// <summary>
    ///     Finds, for every cell, how high water would have to stand there to run off to the sea or out of the
    ///     ground that is known: the lowest point of the rim around it. Ground under the average sea counts as
    ///     that sea's surface. Cells are taken lowest first from the edges inward, and a cell lower than the
    ///     one it was reached from lies in a basin behind it.
    /// </summary>
    private static void Fill(int width, int height, float still, WorldWater.Map world, float left, float low, float scale)
    {
        int cells = width * height;
        int pitHead = 0;
        int pitTail = 0;

        _heaped = 0;
        Array.Clear(_seen, 0, cells);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int at = y * width + x;

                if (float.IsNaN(_ground[at]))
                {
                    _fill[at] = float.NaN;

                    continue;
                }

                // A lake the world's map knows the ocean does not reach stands at the map's height wherever it is
                // seen, however little of it is loaded and whatever trickle leaves it.
                int cell = world == null ? -1 : world.Cell(left + x * scale, low + y * scale);
                float holds = cell < 0 ? float.NaN : world.Holds[cell];

                if (_ground[at] < holds)
                {
                    _seen[at] = true;
                    _fill[at] = holds;
                    Push(holds, at);

                    continue;
                }

                // Elsewhere water can leave where the known ground ends.
                bool edge = x == 0 || y == 0 || x == width - 1 || y == height - 1
                    || float.IsNaN(_ground[at - 1]) || float.IsNaN(_ground[at + 1])
                    || float.IsNaN(_ground[at - width]) || float.IsNaN(_ground[at + width]);

                if (edge)
                {
                    _seen[at] = true;
                    _fill[at] = Math.Max(_ground[at], still);
                    Push(_fill[at], at);
                }
            }
        }

        while (pitHead < pitTail || _heaped > 0)
        {
            int at = pitHead < pitTail ? _pit[pitHead++] : Pop();
            float reached = _fill[at];
            int x = at % width;
            int y = at / width;

            for (int side = 0; side < 4; side++)
            {
                int nx = x + (side == 0 ? 1 : side == 1 ? -1 : 0);
                int ny = y + (side == 2 ? 1 : side == 3 ? -1 : 0);

                if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                {
                    continue;
                }

                int next = ny * width + nx;

                if (_seen[next] || float.IsNaN(_ground[next]))
                {
                    continue;
                }

                float stands = Math.Max(_ground[next], still);

                _seen[next] = true;

                if (stands <= reached)
                {
                    _fill[next] = reached;
                    _pit[pitTail++] = next;
                }
                else
                {
                    _fill[next] = stands;
                    Push(stands, next);
                }
            }
        }
    }

    private static void Push(float key, int cell)
    {
        int at = _heaped++;

        while (at > 0)
        {
            int parent = (at - 1) / 2;

            if (_heapKey[parent] <= key)
            {
                break;
            }

            _heapKey[at] = _heapKey[parent];
            _heapCell[at] = _heapCell[parent];
            at = parent;
        }

        _heapKey[at] = key;
        _heapCell[at] = cell;
    }

    private static int Pop()
    {
        int top = _heapCell[0];
        float key = _heapKey[--_heaped];
        int cell = _heapCell[_heaped];
        int at = 0;

        while (true)
        {
            int child = at * 2 + 1;

            if (child >= _heaped)
            {
                break;
            }

            if (child + 1 < _heaped && _heapKey[child + 1] < _heapKey[child])
            {
                child++;
            }

            if (_heapKey[child] >= key)
            {
                break;
            }

            _heapKey[at] = _heapKey[child];
            _heapCell[at] = _heapCell[child];
            at = child;
        }

        _heapKey[at] = key;
        _heapCell[at] = cell;

        return top;
    }

    /// <summary>True for water large or deep enough to keep, or in the swamp; counted by its reason.</summary>
    private static bool Kept(WetMap.Body found, int width, float area, Answer answer)
    {
        if (found.Cells * area >= Tuning.HollowArea)
        {
            answer.Large++;
        }
        else if (found.Deepest + Tuning.HollowFilm >= Tuning.HollowDepth)
        {
            answer.Deep++;
        }
        else if (_swamp[found.DeepY * width + found.DeepX])
        {
            answer.Swamp++;
        }
        else
        {
            return false;
        }

        return true;
    }

    private static void Leave(WetMap.Body found, float area, float left, float low, float scale, Answer answer)
    {
        answer.Left++;
        answer.Spots.Add(new Spot
        {
            Area = found.Cells * area,
            Depth = found.Deepest + Tuning.HollowFilm,
            X = left + found.DeepX * scale,
            Z = low + found.DeepY * scale
        });
    }

    /// <summary>
    ///     Hands the cells of a film to the kept water of one kind that reaches them, however far through the
    ///     film. The sea's film lies under the sea's level, a basin's under what its rim lets it hold.
    /// </summary>
    private static void Lap(int width, int height, byte kind, float level, float rise)
    {
        Lapped.Clear();

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int at = y * width + x;

                if (!Film(at, kind, level, rise))
                {
                    continue;
                }

                if ((x > 0 && _state[at - 1] == kind) || (x < width - 1 && _state[at + 1] == kind)
                    || (y > 0 && _state[at - width] == kind) || (y < height - 1 && _state[at + width] == kind))
                {
                    Lapped.Add(at);
                }
            }
        }

        foreach (int at in Lapped)
        {
            _state[at] = kind;
        }

        while (Lapped.Count > 0)
        {
            Reached.Clear();

            foreach (int at in Lapped)
            {
                int x = at % width;

                Reach(x > 0 ? at - 1 : -1, kind, level, rise);
                Reach(x < width - 1 ? at + 1 : -1, kind, level, rise);
                Reach(at >= width ? at - width : -1, kind, level, rise);
                Reach(at < (height - 1) * width ? at + width : -1, kind, level, rise);
            }

            Lapped.Clear();
            Lapped.AddRange(Reached);
        }
    }

    private static void Reach(int at, byte kind, float level, float rise)
    {
        if (at >= 0 && Film(at, kind, level, rise))
        {
            _state[at] = kind;
            Reached.Add(at);
        }
    }

    /// <summary>Whether a cell holds only a film of water that one kind of kept water may take.</summary>
    private static bool Film(int at, byte kind, float level, float rise)
    {
        if (_state[at] == kind || _state[at] == Sea || _swamp[at] || !(_ground[at] < (kind == Sea ? level : Stands(_pond[at], _fill[at], level, rise))))
        {
            return false;
        }

        // Only a film: deeper water has been judged as a body, and a basin's verdict stands.
        return (kind == Sea ? _body[at] : _basin[at]) == 0 && !(_basin[at] != 0 && Verdicts[_basin[at] - 1] != 0);
    }

    /// <summary>
    ///     Looks around each point of a water mesh, given in cells from the zone's first corner: whether sea
    ///     lies on or beside it or nothing but land does, whether still water does and what basin that is in (what it holds and how high
    ///     its rim is), and how low the ground gets there. A point beside still water is not given to it where
    ///     lower ground outside that water's basin lies around the point too, or the water would show beyond
    ///     its rim.
    /// </summary>
    internal static void Around(float[] cellX, float[] cellZ, int count, byte[] state, float[] levels, float[] rims, float[] heights, float baseY, int side,
        int margin, float level, float rise, bool[] sea, bool[] still, float[] top, float[] rim, float[] lowest)
    {
        for (int i = 0; i < count; i++)
        {
            int minX = Clamp((int)Math.Floor(cellX[i]) - margin, side);
            int maxX = Clamp((int)Math.Ceiling(cellX[i]) + margin, side);
            int minZ = Clamp((int)Math.Floor(cellZ[i]) - margin, side);
            int maxZ = Clamp((int)Math.Ceiling(cellZ[i]) + margin, side);
            bool nearSea = false;
            bool nearCut = false;
            float stands = float.MinValue;
            float low = float.MaxValue;
            int basin = -1;

            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    int at = z * (side + 1) + x;

                    nearSea |= state[at] == Sea;
                    nearCut |= state[at] == Dried || state[at] == Still;
                    low = Math.Min(low, heights[at]);

                    if (state[at] == Still && levels != null)
                    {
                        float here = Stands(levels[at], rims[at], level, rise);

                        if (here > stands)
                        {
                            stands = here;
                            basin = at;
                        }
                    }
                }
            }

            bool nearStill = basin >= 0;

            for (int z = minZ; z <= maxZ && nearStill; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    int at = z * (side + 1) + x;

                    // NaN is no basin at all, and compares as not inside.
                    if (!(Stands(levels[at], rims[at], level, rise) >= stands - Tuning.HollowRim) && heights[at] + baseY < stands - Tuning.HollowRim)
                    {
                        nearStill = false;
                        break;
                    }
                }
            }

            // Over plain land the sea's surface stays as the game has it, so waves still wash over low ground.
            sea[i] = nearSea || !nearCut;
            still[i] = nearStill;
            lowest[i] = low;

            if (nearStill)
            {
                top[i] = levels[basin];
                rim[i] = rims[basin];
            }
        }
    }

    private static int Clamp(int value, int side)
    {
        return value < 0 ? 0 : value > side ? side : value;
    }
}
