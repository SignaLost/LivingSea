using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using LivingSea.Compatibility;
using LivingSea.Core;
using NullSignal.Shared;
using UnityEngine;

namespace LivingSea.Modules;

/// <summary>
///     Keeps the map of the whole world's water: read once from the world generator's heights beside the game's
///     thread, as the game's own terrain builder reads them, and sorted again when the average sea moves. The
///     area around the player is read first, so that lakes closed in there are known within a second or so;
///     the whole world takes much longer. Its heights are then saved for that world, and on a later visit read
///     back from the file once a sample of them still matches the world. Until a map is there, water is judged
///     from the loaded ground alone.
/// </summary>
internal static class WorldSea
{
    private sealed class Work
    {
        internal WorldGenerator World;
        internal float Radius;
        internal float Still;
        internal float[] Heights;
        internal int Side;
        internal WorldWater.Map Map;
        internal double ReadSeconds;
        internal double SortSeconds;
        internal string Failed;
        internal volatile bool Done;

        /// <summary>A map of the area around a point only, made first.</summary>
        internal bool Near;
        internal float X;
        internal float Z;

        /// <summary>Where this world's heights are saved, or null when they are not; and what became of the file.</summary>
        internal string File;
        internal bool FromFile;
        internal string FileNote;
    }

    private static Work _work;
    private static WorldGenerator _world;
    private static float[] _heights;
    private static int _side;
    private static float _radius;
    private static float _next;
    private static bool _failed;
    private static bool _nearAsked;

    /// <summary>True when the world's heights could not be read, so no whole map is coming.</summary>
    internal static bool Failed => _failed;

    /// <summary>The map, or null while there is none yet.</summary>
    internal static WorldWater.Map Map { get; private set; }

    /// <summary>Seconds the last reading of the world's heights and the last sorting took.</summary>
    internal static double ReadSeconds { get; private set; }

    internal static double SortSeconds { get; private set; }

    /// <summary>Whether the last whole map's heights came from the file saved for this world.</summary>
    internal static bool FromFile { get; private set; }

    /// <summary>Goes up with every new map.</summary>
    internal static int Version { get; private set; }

    /// <summary>
    ///     How much of the waves is left where the water meets the land near a point: most beside a small island the
    ///     sea runs around, least along a large land mass, by how much of the ground around is land.
    /// </summary>
    internal static float ShoreKeep(float x, float z)
    {
        WorldWater.Map map = Map;
        float land = map == null ? -1f : map.LandAround(x, z, Tuning.LandmassReach);

        if (land < 0f)
        {
            return Mathf.Lerp(Tuning.ShoreKeepIsland, Tuning.ShoreKeepMainland, 0.5f);
        }

        return Mathf.Lerp(Tuning.ShoreKeepIsland, Tuning.ShoreKeepMainland, Mathf.Clamp01(land / Tuning.LandmassFull));
    }

    /// <summary>
    ///     How much of a wave's height is left at a point, by how open its water is to the ocean. Taken from the
    ///     four cells around the point, so that two water tiles meeting there get the same answer.
    /// </summary>
    internal static float Waves(float x, float z)
    {
        WorldWater.Map map = Map;

        if (map == null)
        {
            return 1f;
        }

        float half = map.Spacing * 0.5f;
        float sum = 0f;
        int water = 0;

        for (int i = 0; i < 4; i++)
        {
            int cell = map.Cell(x + (i % 2 == 0 ? -half : half), z + (i < 2 ? -half : half));

            if (cell < 0 || map.Kind[cell] == WorldWater.Land)
            {
                continue;
            }

            // Water a map of the nearby area finds joined to its edge is not known yet: whole waves, as without a map.
            sum += map.Kind[cell] != WorldWater.Attached ? Tuning.InlandWaves : map.Partial ? 1f : WorldWater.Waves(map.Open[cell]);
            water++;
        }

        return water == 0 ? 1f : sum / water;
    }

    internal static void Reset()
    {
        _work = null;
        _world = null;
        _heights = null;
        _failed = false;
        _nearAsked = false;
        Map = null;
    }

    /// <summary>Starts the map once it is known where the player is or is to appear, and takes it over when it is done.</summary>
    internal static void Tick()
    {
        WorldGenerator world = WorldGenerator.instance;

        if (world == null || !Where(out Vector3 at))
        {
            return;
        }

        if (world != _world)
        {
            Reset();
            _world = world;
        }

        if (_work != null)
        {
            if (!_work.Done)
            {
                return;
            }

            Work done = _work;

            _work = null;

            if (done.World != _world)
            {
                return;
            }

            if (done.Near)
            {
                // A failure here only leaves the lakes to the whole world's map.
                if (done.Failed == null && Map == null)
                {
                    Map = done.Map;
                    ReadSeconds = done.ReadSeconds;
                    Version++;
                    DryHollows.Stale();
                    WaterMover.Stale();
                }

                return;
            }

            if (done.FileNote != null)
            {
                Log.LogInfo(done.FileNote);
            }

            if (done.Failed != null)
            {
                _failed = true;
                Log.LogWarning("Lakes are told from the sea by the ground nearby alone: the world's heights could not be read (" + done.Failed + ").");

                return;
            }

            _heights = done.Heights;
            _side = done.Side;
            _radius = done.Radius;
            Map = done.Map;
            ReadSeconds = done.ReadSeconds;
            SortSeconds = done.SortSeconds;
            FromFile = done.FromFile;
            Version++;
            DryHollows.Stale();
            WaterMover.Stale();
        }

        if (_failed || Time.unscaledTime < _next)
        {
            return;
        }

        float radius = WorldGenCompat.Rim();
        float still = TideState.Still;

        if (!_nearAsked && Map == null && _heights == null)
        {
            _nearAsked = true;
            _work = new Work { World = world, Radius = radius, Still = still, Near = true, X = at.x, Z = at.z };
            ThreadPool.QueueUserWorkItem(Run, _work);

            return;
        }

        bool read = _heights == null || Mathf.Abs(radius - _radius) > Tuning.WorldCell;

        if (!read && Map != null && Mathf.Abs(Map.Still - still) < Tuning.WorldStillStep)
        {
            return;
        }

        _next = Time.unscaledTime + Tuning.WorldPause;
        _work = new Work { World = world, Radius = radius, Still = still, Heights = read ? null : _heights, Side = _side, File = read ? FileFor(world, radius) : null };
        ThreadPool.QueueUserWorkItem(Run, _work);
    }

    /// <summary>
    ///     Where the player is, or behind the loading screen where the game is loading the world for them to
    ///     appear: so the lakes there are known by the time the screen lifts. False while that is not set yet.
    /// </summary>
    private static bool Where(out Vector3 at)
    {
        if (Player.m_localPlayer)
        {
            at = Player.m_localPlayer.transform.position;

            return true;
        }

        at = ZNet.instance ? ZNet.instance.GetReferencePosition() : Vector3.zero;

        // The game holds the middle of the world until it has found where the player starts.
        return at != Vector3.zero;
    }

    /// <summary>Runs beside the game's thread: only the world generator and the saved file are touched.</summary>
    private static void Run(object state)
    {
        Work w = (Work)state;

        try
        {
            Stopwatch watch = Stopwatch.StartNew();

            if (w.Near)
            {
                Near(w);
                w.ReadSeconds = watch.Elapsed.TotalSeconds;

                return;
            }

            if (w.Heights == null)
            {
                int side = WorldWater.SideFor(w.Radius, Tuning.WorldCell);

                w.Side = side;
                w.Heights = Load(w, side);

                if (w.Heights == null)
                {
                    w.Heights = Read(w.World, w.Radius, side, 0, 0, side);
                    Save(w, side);
                }

                w.ReadSeconds = watch.Elapsed.TotalSeconds;
                watch.Restart();
            }

            w.Map = WorldWater.Solve(w.Heights, w.Side, Tuning.WorldCell, w.Radius, w.Still);
            w.SortSeconds = watch.Elapsed.TotalSeconds;
        }
        catch (Exception e)
        {
            w.Failed = e.GetType().Name + ": " + e.Message;
        }
        finally
        {
            w.Done = true;
        }
    }

    /// <summary>
    ///     Reads a square of cells of the world's grid, each as low as the lowest of the heights read in it;
    ///     outside the world's rim a cell is NaN, the ocean beyond.
    /// </summary>
    private static float[] Read(WorldGenerator world, float radius, int side, int fromX, int fromZ, int count)
    {
        float sample = Tuning.WorldCell / Tuning.WorldSamples;
        int fineSide = side * Tuning.WorldSamples;
        int fineCount = count * Tuning.WorldSamples;
        float[] fine = new float[fineCount * fineCount];
        float within = radius * radius;

        for (int z = 0; z < fineCount; z++)
        {
            float wz = (fromZ * Tuning.WorldSamples + z + 0.5f - fineSide * 0.5f) * sample;

            for (int x = 0; x < fineCount; x++)
            {
                float wx = (fromX * Tuning.WorldSamples + x + 0.5f - fineSide * 0.5f) * sample;

                fine[z * fineCount + x] = wx * wx + wz * wz > within ? float.NaN : world.GetHeight(wx, wz);
            }
        }

        return WorldWater.Pool(fine, fineCount, Tuning.WorldSamples);
    }

    /// <summary>
    ///     Makes a map of the area around the work's point. Its edge is taken as open water, so only what it finds
    ///     closed in within it is known; the rest waits for the whole world.
    /// </summary>
    private static void Near(Work w)
    {
        int side = WorldWater.SideFor(w.Radius, Tuning.WorldCell);
        int reach = Mathf.CeilToInt(Tuning.WorldNear / Tuning.WorldCell);
        int count = 2 * reach + 1;
        int fromX = (int)Math.Floor(w.X / Tuning.WorldCell + side * 0.5f) - reach;
        int fromZ = (int)Math.Floor(w.Z / Tuning.WorldCell + side * 0.5f) - reach;
        float[] heights = Read(w.World, w.Radius, side, fromX, fromZ, count);

        for (int i = 0; i < count; i++)
        {
            heights[i] = float.NaN;
            heights[(count - 1) * count + i] = float.NaN;
            heights[i * count] = float.NaN;
            heights[i * count + count - 1] = float.NaN;
        }

        WorldWater.Map map = WorldWater.Solve(heights, count, Tuning.WorldCell, w.Radius, w.Still);

        map.Partial = true;
        map.OffsetX = fromX;
        map.OffsetZ = fromZ;
        map.WholeSide = side;
        w.Map = map;
    }

    /// <summary>Where a world's heights are saved: one file per world name and seed.</summary>
    private static string FileFor(WorldGenerator world, float radius)
    {
        try
        {
            World saved = world.m_world;

            if (saved == null || TerrainShader.Folder == null)
            {
                return null;
            }

            StringBuilder name = new StringBuilder();

            foreach (char c in saved.m_name ?? "")
            {
                name.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            }

            return System.IO.Path.Combine(TerrainShader.Folder, "worlds", name + "-" + saved.m_seed + "-" + Mathf.RoundToInt(radius) + ".heights");
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>A height kept in centimeters, or the mark for the ocean beyond the world.</summary>
    private static short Stored(float height)
    {
        return float.IsNaN(height) ? short.MinValue : (short)Math.Max(-32767, Math.Min(32767, Math.Round(height * 100.0)));
    }

    /// <summary>
    ///     Reads a world's saved heights back, or returns null when there are none, they were made otherwise, or a
    ///     sample of them no longer matches the world (another world generator or its settings changed).
    /// </summary>
    private static float[] Load(Work w, int side)
    {
        if (w.File == null || !System.IO.File.Exists(w.File))
        {
            return null;
        }

        try
        {
            byte[] file = System.IO.File.ReadAllBytes(w.File);
            int cells = side * side;

            if (file.Length < 32 || Encoding.ASCII.GetString(file, 0, 4) != "LSWH" || BitConverter.ToInt32(file, 4) != Tuning.WorldCacheVersion
                || BitConverter.ToInt32(file, 8) != side || BitConverter.ToSingle(file, 12) != Tuning.WorldCell
                || BitConverter.ToInt32(file, 16) != Tuning.WorldSamples || BitConverter.ToSingle(file, 20) != w.Radius
                || BitConverter.ToInt32(file, 28) != cells * 2 || BitConverter.ToInt32(file, 24) != file.Length - 32)
            {
                return null;
            }

            byte[] raw = Lz4.Decode(file, 32, file.Length - 32, cells * 2);
            float[] heights = new float[cells];

            for (int i = 0; i < cells; i++)
            {
                short value = BitConverter.ToInt16(raw, 2 * i);

                heights[i] = value == short.MinValue ? float.NaN : value / 100f;
            }

            // Spread over the whole grid, so a change anywhere is likely caught.
            int stride = Math.Max(1, cells / Tuning.WorldChecks);

            for (int i = stride / 2; i < cells; i += stride)
            {
                int x = i % side;
                int z = i / side;

                if (Stored(Read(w.World, w.Radius, side, x, z, 1)[0]) != Stored(heights[i]))
                {
                    w.FileNote = "The saved heights of this world no longer match it, so they are read again.";

                    return null;
                }
            }

            w.FromFile = true;
            w.FileNote = "The world's water was worked out from the saved heights of this world.";

            return heights;
        }
        catch (Exception e)
        {
            w.FileNote = "The saved heights of this world could not be read (" + e.Message + "), so they are read again.";

            return null;
        }
    }

    /// <summary>Saves a world's heights for its next visit; written to a new file first, so a failure leaves no half file.</summary>
    private static void Save(Work w, int side)
    {
        if (w.File == null)
        {
            return;
        }

        try
        {
            int cells = side * side;
            byte[] raw = new byte[cells * 2];

            for (int i = 0; i < cells; i++)
            {
                short value = Stored(w.Heights[i]);

                raw[2 * i] = (byte)value;
                raw[2 * i + 1] = (byte)(value >> 8);
            }

            byte[] packed = Lz4.Encode(raw);

            using (MemoryStream file = new MemoryStream(32 + packed.Length))
            using (BinaryWriter writer = new BinaryWriter(file))
            {
                writer.Write(Encoding.ASCII.GetBytes("LSWH"));
                writer.Write(Tuning.WorldCacheVersion);
                writer.Write(side);
                writer.Write(Tuning.WorldCell);
                writer.Write(Tuning.WorldSamples);
                writer.Write(w.Radius);
                writer.Write(packed.Length);
                writer.Write(cells * 2);
                writer.Write(packed);
                writer.Flush();

                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(w.File));

                string fresh = w.File + ".new";

                System.IO.File.WriteAllBytes(fresh, file.ToArray());

                if (System.IO.File.Exists(w.File))
                {
                    System.IO.File.Delete(w.File);
                }

                System.IO.File.Move(fresh, w.File);
            }
        }
        catch (Exception e)
        {
            w.FileNote = "The heights of this world could not be saved for its next visit (" + e.Message + ").";
        }
    }
}
