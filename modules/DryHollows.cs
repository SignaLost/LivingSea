using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using LivingSea.Common;
using LivingSea.Core;
using NullSignal.Shared;
using UnityEngine;

namespace LivingSea.Modules;

/// <summary>
///     The game puts one sheet of water, at the sea's level, over every piece of ground below it. Here each point
///     of a water tile's mesh gets a height of its own instead: the sea's where the sea reaches, the level its
///     own rim lets it hold for a pond or lake that land closes in, and below the ground where there is to be no
///     water, in small hollows and under films away from deeper water. The water's edge is then wherever its surface meets
///     the ground. Still water is drawn by a second surface over the same tile, without waves and without the
///     tide. Whatever swims, floats or splashes is answered with the same heights. Changes are eased in, so water
///     drains and fills instead of appearing. The search runs beside the game's thread on copies of the ground;
///     only handing its answer to the tiles is done on the game's own.
/// </summary>
internal static partial class DryHollows
{
    /// <summary>One water tile's ground as last read.</summary>
    private sealed class Land
    {
        internal Heightmap Map;
        internal Hollows.Zone Zone;
    }

    /// <summary>One water tile whose water is not all sea: what each cell of its ground is, and what is drawn for it.</summary>
    private sealed class Shape
    {
        internal byte[] State;

        /// <summary>What each cell's basin holds and how high its rim is, where the tile has still water.</summary>
        internal float[] Levels;
        internal float[] Rims;
        internal Vector3 Land;
        internal long Zone;
        internal MeshFilter Filter;
        internal Mesh Whole;
        internal Mesh Mesh;
        internal GameObject Pond;
        internal Mesh PondMesh;
        internal Material PondMaterial;

        /// <summary>For each point of the mesh: whether it is to stand at the sea's or the still level.</summary>
        internal bool[] SeaWanted;
        internal bool[] StillWanted;

        /// <summary>How far each point has come: 1 at the water's level, 0 sunk under the ground.</summary>
        internal float[] SeaNow;
        internal float[] StillNow;

        /// <summary>The height each point is sunk to.</summary>
        internal float[] Sunk;

        /// <summary>
        ///     Where a point that took over from the other surface starts from: the height the other surface had
        ///     there; NaN for a point that fills from under the ground.
        /// </summary>
        internal float[] SeaFrom;
        internal float[] StillFrom;

        /// <summary>The height each point was last drawn at, NaN before it has been.</summary>
        internal float[] SeaLast;
        internal float[] StillLast;

        /// <summary>What the basin of the still water around each point holds, and how high its rim is.</summary>
        internal float[] Top;
        internal float[] Rim;

        internal bool Moving;
        internal float SeaDrawn = float.NaN;
        internal float StillDrawn = float.NaN;
        internal float RiseDrawn = float.NaN;
    }

    /// <summary>One search, from the copies it was given to its answer.</summary>
    private sealed class Job
    {
        internal WaterVolume[] Tiles;
        internal Hollows.Zone[] Zones;
        internal int Side;
        internal float Scale;
        internal float Level;
        internal float Still;
        internal float Rise;
        internal WorldWater.Map World;
        internal Hollows.Answer Answer;
        internal string Error;
        internal long Ticks;
        internal volatile bool Done;
        internal bool Abandoned;
    }

    private static readonly int DepthProperty = Shader.PropertyToID("_depth");
    private static readonly int WaterTimeProperty = Shader.PropertyToID("_WaterTime");
    private static readonly int GlobalWindProperty = Shader.PropertyToID("_UseGlobalWind");
    private static readonly int RefractionScaleProperty = Shader.PropertyToID("_RefractionScale");
    private static readonly int RefractionMaxProperty = Shader.PropertyToID("_RefractionMax");

    private static readonly Dictionary<WaterVolume, Land> Lands = new Dictionary<WaterVolume, Land>();
    private static readonly HashSet<Heightmap> Rebuilt = new HashSet<Heightmap>();
    private static readonly Dictionary<WaterVolume, Shape> Shapes = new Dictionary<WaterVolume, Shape>();
    private static readonly Dictionary<long, Shape> ByZone = new Dictionary<long, Shape>();
    private static readonly List<WaterVolume> Tiles = new List<WaterVolume>();
    private static readonly List<Hollows.Zone> Zones = new List<Hollows.Zone>();
    private static readonly List<WaterVolume> Gone = new List<WaterVolume>();

    /// <summary>Tiles loaded around the player while the game's loading screen was up, drawn as they are to be until the lakes are known.</summary>
    private static readonly HashSet<WaterVolume> Arrived = new HashSet<WaterVolume>();

    private static bool[] _wasSea = new bool[0];
    private static bool[] _wasStill = new bool[0];
    private static float[] _cellX = new float[0];
    private static float[] _cellZ = new float[0];
    private static Vector3[] _points = new Vector3[0];
    private static int _side;
    private static float _scale;

    private static Job _job;
    private static bool _stale = true;
    private static float _due;
    private static float _still = float.NaN;
    private static float _rise;
    private static float _risen = float.NaN;
    private static float _last = float.NaN;
    private static int _failures;
    private static bool _gaveUp;
    private static bool _cannotDraw;
    private static float _lookNext;
    private static string _found;

    private static Mesh _source;
    private static Mesh _template;
    private static bool _ownTemplate;
    private static Vector3[] _vertices;

    internal static bool Busy => _job != null;

    internal static bool Pending => _stale;

    /// <summary>True while some water is still draining or filling.</summary>
    internal static bool Easing { get; private set; }

    /// <summary>Goes up whenever what is sea, still or dry has changed anywhere.</summary>
    internal static int Version { get; private set; }

    /// <summary>Searches finished, and the stopwatch ticks spent on the game's thread and beside it, in all and at worst.</summary>
    internal static int Runs { get; private set; }

    internal static long ThreadTicks { get; private set; }

    internal static long ThreadWorst { get; private set; }

    internal static long BesideTicks { get; private set; }

    internal static long BesideWorst { get; private set; }

    internal static int Closed { get; private set; }

    internal static int Left { get; private set; }

    internal static int Large { get; private set; }

    internal static int Deep { get; private set; }

    internal static int InSwamp { get; private set; }

    internal static int Held { get; private set; }

    internal static float DriedArea { get; private set; }

    internal static float StillArea { get; private set; }

    /// <summary>The lowest and the highest level any pond or lake stands at.</summary>
    internal static float StillLow { get; private set; }

    internal static float StillHigh { get; private set; }

    internal static int TilesCut => Shapes.Count;

    /// <summary>The bodies of water the last search left dry, largest first.</summary>
    internal static List<Hollows.Spot> Spots { get; private set; } = new List<Hollows.Spot>();

    /// <summary>Asks for the water to be looked over again, after the tiles or the sea have changed.</summary>
    internal static void Stale()
    {
        _stale = true;
    }

    /// <summary>Notes a piece of ground that was built or dug, to be read again.</summary>
    internal static void Changed(Heightmap map)
    {
        Rebuilt.Add(map);
        _stale = true;
    }

    /// <summary>Keeps the water's heights up to date; called each frame once the sea has been moved.</summary>
    internal static void Apply(float level, float still, float rise)
    {
        if (!Cfg.Enabled.Value)
        {
            Clear();

            return;
        }

        if (_gaveUp)
        {
            return;
        }

        if (still != _still)
        {
            _still = still;
            _stale = true;
        }

        _rise = rise;

        // A flood changes which ground a pond's water lies over.
        if (float.IsNaN(_risen) || Mathf.Abs(rise - _risen) >= Tuning.HollowRedraw)
        {
            _risen = rise;
            _stale = true;
        }

        // No player yet: the game's loading screen is up, and what loads now is what the player first sees.
        if (!Player.m_localPlayer)
        {
            foreach (WaterVolume tile in WaterMover.SeaTilesNow)
            {
                if (tile)
                {
                    Arrived.Add(tile);
                }
            }
        }

        Ease();

        if (_job != null)
        {
            if (!_job.Done)
            {
                return;
            }

            Job done = _job;

            _job = null;

            if (!done.Abandoned)
            {
                Finish(done);
            }
        }

        if (!_stale || Time.unscaledTime < _due)
        {
            return;
        }

        _stale = false;
        _due = Time.unscaledTime + Tuning.HollowPause;

        long began = Stopwatch.GetTimestamp();

        try
        {
            Start(level, still, rise);
        }
        catch (Exception e)
        {
            _job = null;
            Fail(e.Message);
        }

        Spent(Stopwatch.GetTimestamp() - began, 0, false);
    }

    /// <summary>What a tile's water is at a point: sea (or untouched), still, or left dry.</summary>
    internal static byte KindAt(WaterVolume tile, Vector3 point)
    {
        return Shapes.Count != 0 && Shapes.TryGetValue(tile, out Shape shape) ? Kind(shape, point) : Hollows.Sea;
    }

    /// <summary>What the water is at a point, whichever tile it lies in.</summary>
    internal static byte KindAt(Vector3 point)
    {
        if (ByZone.Count == 0 || _side <= 0 || _scale <= 0f)
        {
            return Hollows.Sea;
        }

        return ByZone.TryGetValue(Key(point.x, point.z), out Shape shape) ? Kind(shape, point) : Hollows.Sea;
    }

    /// <summary>What the basin of the still water at a point holds and how high its rim is; false where there is no still water.</summary>
    internal static bool Basin(Vector3 point, out float holds, out float rim)
    {
        holds = rim = float.NaN;

        if (ByZone.Count == 0 || _side <= 0 || _scale <= 0f || !ByZone.TryGetValue(Key(point.x, point.z), out Shape shape))
        {
            return false;
        }

        int cell = Cell(shape, point);

        if (cell < 0 || shape.State == null || shape.Levels == null || shape.State[cell] != Hollows.Still)
        {
            return false;
        }

        holds = shape.Levels[cell];
        rim = shape.Rims[cell];

        return true;
    }

    /// <summary>The height still water stands at around a point of a tile now, as the tile itself would give it.</summary>
    internal static float StillSurface(WaterVolume tile, Vector3 point)
    {
        float sea = TideState.VanillaSea + WaterMover.Moved;
        float level = TideState.Still;

        if (Shapes.TryGetValue(tile, out Shape shape) && shape.Levels != null)
        {
            int cell = Cell(shape, point);

            if (cell >= 0 && !float.IsNaN(shape.Levels[cell]))
            {
                level = Hollows.Stands(shape.Levels[cell], shape.Rims[cell], sea, _rise);
            }
        }

        return tile.transform.position.y - WaterMover.Moved + level - TideState.VanillaSea + tile.m_surfaceOffset;
    }

    /// <summary>Returns the game's own mesh of a tile's water surface, or null when the tile still has it.</summary>
    internal static Mesh Whole(WaterVolume tile)
    {
        return Shapes.TryGetValue(tile, out Shape shape) ? shape.Whole : null;
    }

    /// <summary>What each cell of a reshaped tile's ground is (sea, still, dried or land), and its ponds' levels when it has any; false for a tile drawn as the game has it.</summary>
    internal static bool ShapeOn(WaterVolume tile, out Heightmap ground, out byte[] state, out float[] levels, out float[] rims, out int side)
    {
        ground = null;
        state = null;
        levels = rims = null;
        side = _side;

        if (!tile || !Shapes.TryGetValue(tile, out Shape shape) || shape.State == null || !Lands.TryGetValue(tile, out Land land) || !land.Map)
        {
            return false;
        }

        ground = land.Map;
        state = shape.State;
        levels = shape.Levels;
        rims = shape.Rims;

        return true;
    }

    /// <summary>How far a storm's flood has raised still water above where it rests, as the drawn surfaces have it now.</summary>
    internal static float Rise => _rise;

    /// <summary>Forgets the last world's ground and water when another is entered.</summary>
    internal static void Reset()
    {
        Clear();
        Lands.Clear();
        Rebuilt.Clear();

        if (_ownTemplate && _template)
        {
            UnityEngine.Object.Destroy(_template);
        }

        _source = null;
        _template = null;
        _ownTemplate = false;
        _vertices = null;
        _failures = 0;
        _gaveUp = false;
        _cannotDraw = false;
        _due = 0f;
        _last = float.NaN;
        _found = null;
        Runs = 0;
        ThreadTicks = ThreadWorst = BesideTicks = BesideWorst = 0;
    }

    private static byte Kind(Shape shape, Vector3 point)
    {
        int cell = shape.State == null ? -1 : Cell(shape, point);

        if (cell < 0)
        {
            return Hollows.Sea;
        }

        byte state = shape.State[cell];

        return state == 0 ? Hollows.Sea : state;
    }

    /// <summary>The cell of a tile's ground a point lies in, or -1 outside the tile.</summary>
    private static int Cell(Shape shape, Vector3 point)
    {
        int x = Mathf.FloorToInt((point.x - shape.Land.x) / _scale + 0.5f) + _side / 2;
        int z = Mathf.FloorToInt((point.z - shape.Land.z) / _scale + 0.5f) + _side / 2;

        return x < 0 || z < 0 || x > _side || z > _side ? -1 : z * (_side + 1) + x;
    }

    private static long Key(float x, float z)
    {
        float size = _side * _scale;

        return ((long)Mathf.RoundToInt(x / size) << 32) ^ (uint)Mathf.RoundToInt(z / size);
    }

    /// <summary>Copies the ground of the sea's tiles that are new or rebuilt, and sends a search off with the copies.</summary>
    private static void Start(float level, float still, float rise)
    {
        Tiles.Clear();
        Zones.Clear();

        foreach (WaterVolume tile in WaterMover.SeaTilesNow)
        {
            if (!tile || !tile.m_heightmap)
            {
                continue;
            }

            Heightmap map = tile.m_heightmap;

            if (Tiles.Count == 0 && (map.m_scale != _scale || map.m_width != _side))
            {
                // What was worked out for another grid cannot be compared with this one.
                Drop(true);
                Lands.Clear();
                _scale = map.m_scale;
                _side = map.m_width;
            }

            if (map.m_scale != _scale || map.m_width != _side)
            {
                continue;
            }

            if (!Lands.TryGetValue(tile, out Land land) || land.Map != map || land.Zone.Heights == null || Rebuilt.Contains(map))
            {
                land = new Land { Map = map, Zone = Read(map) };
                Lands[tile] = land;
            }

            Tiles.Add(tile);
            Zones.Add(land.Zone);
        }

        Rebuilt.Clear();

        foreach (WaterVolume tile in Lands.Keys)
        {
            if (!tile)
            {
                Gone.Add(tile);
            }
        }

        foreach (WaterVolume tile in Gone)
        {
            Lands.Remove(tile);
        }

        Gone.Clear();

        if (Tiles.Count == 0 || _scale <= 0f || _side <= 0)
        {
            Drop(true);

            return;
        }

        Job job = new Job { Tiles = Tiles.ToArray(), Zones = Zones.ToArray(), Side = _side, Scale = _scale, Level = level, Still = still, Rise = rise, World = WorldSea.Map };

        _job = job;
        ThreadPool.QueueUserWorkItem(Search, job);
    }

    /// <summary>Copies a piece of ground's heights, or none while the game has not built it yet.</summary>
    private static Hollows.Zone Read(Heightmap map)
    {
        Vector3 at = map.transform.position;
        Hollows.Zone zone = new Hollows.Zone { X = at.x, Y = at.y, Z = at.z, Swamp = map.HaveBiome(Heightmap.Biome.Swamp) };
        int cells = (map.m_width + 1) * (map.m_width + 1);

        if (map.m_buildData != null && map.m_heights.Count == cells)
        {
            zone.Heights = new float[cells];
            map.m_heights.CopyTo(zone.Heights);
        }

        return zone;
    }

    /// <summary>Runs beside the game's thread: nothing of the game is touched here.</summary>
    private static void Search(object state)
    {
        Job job = (Job)state;
        long began = Stopwatch.GetTimestamp();

        try
        {
            job.Answer = Hollows.Solve(job.Zones, job.Side, job.Scale, job.Level, job.Still, job.Rise, job.World);
        }
        catch (Exception e)
        {
            job.Error = e.Message;
        }

        job.Ticks = Stopwatch.GetTimestamp() - began;
        job.Done = true;
    }

    /// <summary>Hands a search's answer to the tiles that are still there.</summary>
    private static void Finish(Job job)
    {
        long began = Stopwatch.GetTimestamp();

        if (job.Error != null)
        {
            Fail(job.Error);

            return;
        }

        if (job.Answer.Skipped || job.Side != _side || job.Scale != _scale)
        {
            _stale = true;

            return;
        }

        try
        {
            int cells = (_side + 1) * (_side + 1);
            bool any = false;

            for (int i = 0; i < job.Tiles.Length; i++)
            {
                WaterVolume tile = job.Tiles[i];
                byte[] state = job.Answer.States[i];
                float[] levels = job.Answer.Levels[i];
                float[] rims = job.Answer.Rims[i];

                if (!tile)
                {
                    continue;
                }

                bool changed = false;

                if (!Shapes.TryGetValue(tile, out Shape shape))
                {
                    if (state == null)
                    {
                        continue;
                    }

                    Hollows.Zone zone = job.Zones[i];

                    shape = new Shape { Land = new Vector3(zone.X, zone.Y, zone.Z), Zone = Key(zone.X, zone.Z) };
                    Shapes.Add(tile, shape);
                    WaterSnapshot.Event("tile " + WaterSnapshot.ZoneName(shape.Land) + " is reshaped from now on");
                    ByZone[shape.Zone] = shape;
                    changed = true;
                }
                else if (state == null || shape.State == null)
                {
                    changed = state != shape.State;
                }
                else
                {
                    changed = (levels == null) != (shape.Levels == null);

                    for (int c = 0; c < cells && !changed; c++)
                    {
                        // NaN is the same as NaN here.
                        changed = shape.State[c] != state[c] || (levels != null && !levels[c].Equals(shape.Levels[c]));
                    }
                }

                if (changed)
                {
                    shape.State = state;
                    shape.Levels = levels;
                    shape.Rims = rims;
                    Aim(tile, shape, job.Zones[i], job.Level, job.Rise);

                    // Water around the player as the world loads is drawn where it is to be; water loading later eases there.
                    if (Arrived.Contains(tile) && shape.SeaWanted != null)
                    {
                        for (int p = 0; p < shape.SeaWanted.Length; p++)
                        {
                            shape.SeaNow[p] = shape.SeaWanted[p] ? 1f : 0f;
                            shape.StillNow[p] = shape.StillWanted[p] ? 1f : 0f;
                        }
                    }

                    any = true;
                }
            }

            Arrived.RemoveWhere(old => !old);

            // Once the player is in and an answer made knowing the lakes is drawn, later changes ease as anywhere.
            if (Player.m_localPlayer && (job.World != null || WorldSea.Failed))
            {
                foreach (WaterVolume tile in job.Tiles)
                {
                    Arrived.Remove(tile);
                }
            }

            Drop(false);

            if (any)
            {
                Version++;
                Easing = true;
            }

            Closed = job.Answer.Closed;
            Left = job.Answer.Left;
            Large = job.Answer.Large;
            Deep = job.Answer.Deep;
            InSwamp = job.Answer.Swamp;
            Held = job.Answer.Held;
            DriedArea = job.Answer.DriedArea;
            StillArea = job.Answer.StillArea;
            StillLow = job.Answer.Held > 0 ? job.Answer.StillLow : 0f;
            StillHigh = job.Answer.Held > 0 ? job.Answer.StillHigh : 0f;
            Spots = job.Answer.Spots;
            Spots.Sort((a, b) => b.Area.CompareTo(a.Area));
            _failures = 0;
        }
        catch (Exception e)
        {
            Fail(e.Message);
        }

        Spent(Stopwatch.GetTimestamp() - began, job.Ticks, true);
    }

    /// <summary>Adds up what a search cost, and notes a finished search that found something new.</summary>
    private static void Spent(long thread, long beside, bool finished)
    {
        ThreadTicks += thread;
        ThreadWorst = Math.Max(ThreadWorst, thread);

        if (!finished)
        {
            return;
        }

        Runs++;
        BesideTicks += beside;
        BesideWorst = Math.Max(BesideWorst, beside);

        string found = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0} {1:0} {2} {3} {4} {5:0.00} {6:0.00}", DriedArea, StillArea, TilesCut, Held, Closed, StillLow, StillHigh);

        if (found != _found)
        {
            _found = found;
            WaterSnapshot.Event("the search for hollows and ponds found something new: " + WaterSnapshot.HollowsLine());
        }
    }

    private static void Fail(string reason)
    {
        if (++_failures >= 3)
        {
            _gaveUp = true;
            Clear();
            Log.LogWarning("Water near the shore is left as the game has it: what is sea, pond or dry could not be worked out (" + reason + ").");
        }
        else
        {
            _stale = true;
        }
    }

    /// <summary>Lets go of tiles whose zones have unloaded, or of all of them.</summary>
    private static void Drop(bool all)
    {
        foreach (KeyValuePair<WaterVolume, Shape> pair in Shapes)
        {
            if (all || !pair.Key)
            {
                Gone.Add(pair.Key);
            }
        }

        if (Gone.Count > 0)
        {
            Version++;
        }

        foreach (WaterVolume tile in Gone)
        {
            Release(Shapes[tile]);
            Shapes.Remove(tile);
        }

        Gone.Clear();
    }

    /// <summary>Hands every tile the game's own water back and lets a search still running come to nothing.</summary>
    private static void Clear()
    {
        if (_job != null)
        {
            _job.Abandoned = true;
        }

        if (Shapes.Count > 0)
        {
            Drop(true);
        }

        Arrived.Clear();
        Closed = Left = Large = Deep = InSwamp = Held = 0;
        DriedArea = StillArea = StillLow = StillHigh = 0f;
        Spots = new List<Hollows.Spot>();
        Easing = false;
        _stale = true;
        _last = float.NaN;
    }
}
