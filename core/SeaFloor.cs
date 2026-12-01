using UnityEngine;

namespace LivingSea.Core;

/// <summary>
///     The ground under the sea around the camera, one height a meter, read from the loaded ground. The waves grow
///     smaller where it rises toward the shore, and the shore foam lies where it meets the water, so plants and
///     objects in the water make no foam. The water shader reads the same heights from a texture and everything
///     that floats reads them here; both keep them to the texture's precision, so the two seas stay one.
///     Beside each height the texture carries how open the water there is to the ocean (from <see cref="OpenAt" />),
///     which decides how rough the shore's foam is drawn, and how much of the waves is left at the water's edge there
///     (from <see cref="KeepAt" />), which the waves are kept to the same precision for on both sides.
///     The heights are kept in blocks of one zone each, laid out around the camera's zone. When the camera moves to
///     another zone the blocks still in reach are kept and the new ones read a few at a time; a block whose ground
///     is not loaded yet counts as deep water and is read again later, and ground that is built or dug is read again.
/// </summary>
internal static class SeaFloor
{
    /// <summary>Meters across a zone, and so across a block.</summary>
    internal const int Zone = 64;

    /// <summary>Ground where nothing is loaded yet: deep enough that it changes nothing.</summary>
    private const float Unknown = -1000f;

    private static readonly int GroundProperty = Shader.PropertyToID("_LS_Ground");
    private static readonly int AreaProperty = Shader.PropertyToID("_LS_GroundArea");
    private static readonly int EdgeProperty = Shader.PropertyToID("_LS_GroundEdge");

    /// <summary>Halves per height in the texture: the height, how open the water is, how much of the waves is left at the shore, and nothing.</summary>
    private const int Stride = 4;

    private static float[] _heights;
    private static float[] _spare;
    private static float[] _keeps;
    private static float[] _spareKeeps;
    private static float[] _opens;
    private static float[] _spareOpens;
    private static ushort[] _halves;
    private static ushort[] _spareHalves;
    private static readonly ushort OpenWater = Mathf.FloatToHalf(1f);
    private static readonly ushort WholeWaves = Mathf.FloatToHalf(1f);
    private static byte[] _state;
    private static byte[] _spareState;
    private static Texture2D _texture;
    private static bool _changed;
    private static bool _on;
    private static float _nextUnknown;

    private const byte Wanted = 0;
    private const byte Read = 1;
    private const byte NotLoaded = 2;
    private const byte Guessed = 3;

    /// <summary>How open the water at a point is to the ocean, from 0 (closed in) to 1 (open sea); set by the sea's map.</summary>
    internal static System.Func<float, float, float> OpenAt { get; set; } = (x, z) => 1f;

    /// <summary>The share of the waves left where the water meets the land near a point, from 0 to 1; set by the sea's map.</summary>
    internal static System.Func<float, float, float> KeepAt { get; set; } = (x, z) => 1f;

    /// <summary>Zones across the field.</summary>
    internal static int Zones => Tuning.FloorZones;

    /// <summary>Heights across the field.</summary>
    internal static int Size => Zones * Zone;

    /// <summary>The zone the field is laid around.</summary>
    internal static int CenterX { get; private set; }

    internal static int CenterZ { get; private set; }

    /// <summary>World position of the field's first height.</summary>
    internal static int OriginX => (CenterX - Zones / 2) * Zone - Zone / 2;

    internal static int OriginZ => (CenterZ - Zones / 2) * Zone - Zone / 2;

    /// <summary>Whether the field holds anything yet.</summary>
    internal static bool On => _on;

    /// <summary>Blocks read and blocks still waiting, for the water snapshot.</summary>
    internal static int BlocksRead { get; private set; }

    internal static int BlocksWaiting { get; private set; }

    /// <summary>Zones of the field whose ground is not loaded, filled for now from the world generator's heights.</summary>
    internal static int BlocksGuessed { get; private set; }

    /// <summary>Keeps the field around the camera and sends what changed to the shader; called every frame while Living Sea's water is drawn.</summary>
    internal static void Tick(Vector3 camera)
    {
        int zoneX = ZoneOf(camera.x);
        int zoneZ = ZoneOf(camera.z);

        if (_heights == null || _heights.Length != Size * Size)
        {
            Make();
            CenterX = zoneX;
            CenterZ = zoneZ;
            _on = true;
        }
        else if (zoneX != CenterX || zoneZ != CenterZ)
        {
            Move(zoneX, zoneZ);
        }

        bool retry = Time.unscaledTime >= _nextUnknown;

        if (retry)
        {
            _nextUnknown = Time.unscaledTime + Tuning.FloorRetrySeconds;
        }

        int budget = Tuning.FloorBlocksPerFrame;
        int read = 0;
        int waiting = 0;
        int guessed = 0;

        for (int block = 0; block < _state.Length; block++)
        {
            byte state = _state[block];

            if (state == Read)
            {
                read++;
                continue;
            }

            if (budget > 0 && (state == Wanted || retry))
            {
                budget--;

                if (Fill(block))
                {
                    read++;
                    continue;
                }
            }

            // Until its ground loads, a zone is filled from the world generator's heights, so the water does not
            // treat it as deep sea and stop its shore and foam dead at the zone's straight edge.
            if (_state[block] == NotLoaded && budget > 0 && Guess(block))
            {
                budget--;
            }

            if (_state[block] == Guessed)
            {
                guessed++;
            }

            waiting++;
        }

        BlocksRead = read;
        BlocksWaiting = waiting;
        BlocksGuessed = guessed;
        Send();
    }

    /// <summary>Every zone is read again, a few at a time, when the sea's map has changed what the texture carries beside the heights.</summary>
    internal static void Refresh()
    {
        if (_state == null)
        {
            return;
        }

        for (int i = 0; i < _state.Length; i++)
        {
            _state[i] = Wanted;
        }
    }

    /// <summary>Ground that was built or dug is read again.</summary>
    internal static void Changed(Heightmap ground)
    {
        if (_state == null || !ground)
        {
            return;
        }

        Vector3 middle = ground.transform.position;
        int block = BlockOf(ZoneOf(middle.x), ZoneOf(middle.z));

        if (block >= 0)
        {
            _state[block] = Wanted;
        }
    }

    /// <summary>Forgets the field, when the world is left or Living Sea's water is no longer drawn.</summary>
    internal static void Reset()
    {
        _heights = null;
        _spare = null;
        _halves = null;
        _spareHalves = null;
        _keeps = null;
        _spareKeeps = null;
        _opens = null;
        _spareOpens = null;
        _state = null;
        _spareState = null;
        _on = false;
        BlocksRead = BlocksWaiting = BlocksGuessed = 0;
        Shader.SetGlobalVector(AreaProperty, Vector4.zero);
    }

    /// <summary>
    ///     The ground under a point, by the same blend between heights as the shader's texture, and how much the field
    ///     counts there: 1 well inside it, falling to 0 at its edge and outside it.
    /// </summary>
    internal static void Sample(float x, float z, out float ground, out float weight)
    {
        Sample(x, z, out ground, out float _, out weight);
    }

    /// <summary>As the other, with the share of the waves left at the shore there, blended as the texture does.</summary>
    internal static void Sample(float x, float z, out float ground, out float keep, out float weight)
    {
        Sample(x, z, out ground, out keep, out float _, out weight);
    }

    /// <summary>
    ///     The ground's height as the game's terrain mesh draws it rather than smoothed: its triangles split each meter
    ///     square from the corner along x to the corner along z (Heightmap's collision and render mesh). Must match
    ///     GroundAt in the water shader.
    /// </summary>
    internal static float GroundAt(float x, float z)
    {
        if (!_on)
        {
            return Unknown;
        }

        int size = Size;
        float fx = x - OriginX;
        float fz = z - OriginZ;
        int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, size - 1);
        int z0 = Mathf.Clamp(Mathf.FloorToInt(fz), 0, size - 1);
        int x1 = Mathf.Min(x0 + 1, size - 1);
        int z1 = Mathf.Min(z0 + 1, size - 1);
        float tx = Mathf.Clamp01(fx - x0);
        float tz = Mathf.Clamp01(fz - z0);
        float h00 = _heights[z0 * size + x0];
        float h10 = _heights[z0 * size + x1];
        float h01 = _heights[z1 * size + x0];
        float h11 = _heights[z1 * size + x1];
        return tx + tz <= 1f
            ? h00 + (h10 - h00) * tx + (h01 - h00) * tz
            : h11 + (h01 - h11) * (1f - tx) + (h10 - h11) * (1f - tz);
    }

    /// <summary>As the other, with how open the water there is to the ocean, blended as the texture does.</summary>
    internal static void Sample(float x, float z, out float ground, out float keep, out float open, out float weight)
    {
        keep = 1f;
        open = 1f;

        if (!_on)
        {
            ground = Unknown;
            weight = 0f;
            return;
        }

        int size = Size;
        float fx = x - OriginX;
        float fz = z - OriginZ;
        weight = Weight(fx, fz, size);

        if (weight <= 0f)
        {
            ground = Unknown;
            return;
        }

        int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, size - 1);
        int z0 = Mathf.Clamp(Mathf.FloorToInt(fz), 0, size - 1);
        int x1 = Mathf.Min(x0 + 1, size - 1);
        int z1 = Mathf.Min(z0 + 1, size - 1);
        float tx = Mathf.Clamp01(fx - x0);
        float tz = Mathf.Clamp01(fz - z0);
        float low = Mathf.Lerp(_heights[z0 * size + x0], _heights[z0 * size + x1], tx);
        float high = Mathf.Lerp(_heights[z1 * size + x0], _heights[z1 * size + x1], tx);
        ground = Mathf.Lerp(low, high, tz);
        low = Mathf.Lerp(_keeps[z0 * size + x0], _keeps[z0 * size + x1], tx);
        high = Mathf.Lerp(_keeps[z1 * size + x0], _keeps[z1 * size + x1], tx);
        keep = Mathf.Lerp(low, high, tz);
        low = Mathf.Lerp(_opens[z0 * size + x0], _opens[z0 * size + x1], tx);
        high = Mathf.Lerp(_opens[z1 * size + x0], _opens[z1 * size + x1], tx);
        open = Mathf.Lerp(low, high, tz);
    }

    /// <summary>How much the field counts at a point measured from its first height: it fades out over its last meters, where blocks come and go.</summary>
    internal static float Weight(float fx, float fz, int size)
    {
        float inside = Mathf.Min(Mathf.Min(fx, size - 1 - fx), Mathf.Min(fz, size - 1 - fz));
        return Mathf.Clamp01(inside / Tuning.FloorEdge);
    }

    private static int ZoneOf(float meters)
    {
        return Mathf.FloorToInt((meters + Zone / 2f) / Zone);
    }

    private static int BlockOf(int zoneX, int zoneZ)
    {
        int bx = zoneX - (CenterX - Zones / 2);
        int bz = zoneZ - (CenterZ - Zones / 2);
        return bx < 0 || bz < 0 || bx >= Zones || bz >= Zones ? -1 : bz * Zones + bx;
    }

    private static void Make()
    {
        int count = Size * Size;
        _heights = new float[count];
        _spare = new float[count];
        _halves = new ushort[count * Stride];
        _spareHalves = new ushort[count * Stride];
        _keeps = new float[count];
        _spareKeeps = new float[count];
        _opens = new float[count];
        _spareOpens = new float[count];
        _state = new byte[Zones * Zones];
        _spareState = new byte[Zones * Zones];

        for (int i = 0; i < count; i++)
        {
            _heights[i] = Unknown;
        }

        ushort unknown = Mathf.FloatToHalf(Unknown - TideState.VanillaSea);

        for (int i = 0; i < count; i++)
        {
            _halves[i * Stride] = unknown;
            _halves[i * Stride + 1] = OpenWater;
            _halves[i * Stride + 2] = WholeWaves;
            _keeps[i] = 1f;
            _opens[i] = 1f;
        }

        _changed = true;
    }

    /// <summary>Lays the field around another zone, keeping the blocks still in reach.</summary>
    private static void Move(int zoneX, int zoneZ)
    {
        int size = Size;
        int shiftX = zoneX - CenterX;
        int shiftZ = zoneZ - CenterZ;
        ushort unknown = Mathf.FloatToHalf(Unknown - TideState.VanillaSea);

        for (int bz = 0; bz < Zones; bz++)
        {
            for (int bx = 0; bx < Zones; bx++)
            {
                int fromX = bx + shiftX;
                int fromZ = bz + shiftZ;
                int block = bz * Zones + bx;
                bool kept = fromX >= 0 && fromZ >= 0 && fromX < Zones && fromZ < Zones;
                _spareState[block] = kept ? _state[fromZ * Zones + fromX] : Wanted;

                for (int row = 0; row < Zone; row++)
                {
                    int to = (bz * Zone + row) * size + bx * Zone;

                    if (kept)
                    {
                        int from = (fromZ * Zone + row) * size + fromX * Zone;
                        System.Array.Copy(_heights, from, _spare, to, Zone);
                        System.Array.Copy(_halves, from * Stride, _spareHalves, to * Stride, Zone * Stride);
                        System.Array.Copy(_keeps, from, _spareKeeps, to, Zone);
                        System.Array.Copy(_opens, from, _spareOpens, to, Zone);
                    }
                    else
                    {
                        for (int i = 0; i < Zone; i++)
                        {
                            _spare[to + i] = Unknown;
                            _spareHalves[(to + i) * Stride] = unknown;
                            _spareHalves[(to + i) * Stride + 1] = OpenWater;
                            _spareHalves[(to + i) * Stride + 2] = WholeWaves;
                            _spareKeeps[to + i] = 1f;
                            _spareOpens[to + i] = 1f;
                        }
                    }
                }
            }
        }

        (_heights, _spare) = (_spare, _heights);
        (_halves, _spareHalves) = (_spareHalves, _halves);
        (_keeps, _spareKeeps) = (_spareKeeps, _keeps);
        (_opens, _spareOpens) = (_spareOpens, _opens);
        (_state, _spareState) = (_spareState, _state);
        CenterX = zoneX;
        CenterZ = zoneZ;
        _changed = true;
    }

    /// <summary>Reads one block from its zone's ground; false if that ground is not loaded.</summary>
    // A zone's heights from the world generator, every few meters and blended between, as the game's own ground would
    // stand before any digging or building; kept until the zone's ground loads and is read.
    private static bool Guess(int block)
    {
        WorldGenerator world = WorldGenerator.instance;

        if (world == null)
        {
            return false;
        }

        int bx = block % Zones;
        int bz = block / Zones;
        int size = Size;
        int step = Tuning.FloorGuessStep;
        int points = Zone / step + 1;
        var corners = new float[points * points];
        float fromX = OriginX + bx * Zone;
        float fromZ = OriginZ + bz * Zone;

        try
        {
            for (int pz = 0; pz < points; pz++)
            {
                for (int px = 0; px < points; px++)
                {
                    corners[pz * points + px] = world.GetHeight(fromX + px * step, fromZ + pz * step);
                }
            }
        }
        catch (System.Exception)
        {
            return false;
        }

        for (int row = 0; row < Zone; row++)
        {
            int at = (bz * Zone + row) * size + bx * Zone;
            int pz = row / step;
            float tz = (row - pz * step) / (float)step;

            for (int i = 0; i < Zone; i++)
            {
                int px = i / step;
                float tx = (i - px * step) / (float)step;
                float near = Mathf.Lerp(corners[pz * points + px], corners[pz * points + px + 1], tx);
                float far = Mathf.Lerp(corners[(pz + 1) * points + px], corners[(pz + 1) * points + px + 1], tx);
                float height = Mathf.Lerp(near, far, tz);
                ushort half = Mathf.FloatToHalf(height - TideState.VanillaSea);
                float worldX = fromX + i;
                float worldZ = fromZ + row;
                ushort keep = Mathf.FloatToHalf(Mathf.Clamp01(KeepAt(worldX, worldZ)));
                _halves[(at + i) * Stride] = half;
                ushort open = Mathf.FloatToHalf(Mathf.Clamp01(OpenAt(worldX, worldZ)));
                _halves[(at + i) * Stride + 1] = open;
                _halves[(at + i) * Stride + 2] = keep;
                _keeps[at + i] = Mathf.HalfToFloat(keep);
                _opens[at + i] = Mathf.HalfToFloat(open);
                _heights[at + i] = Mathf.HalfToFloat(half) + TideState.VanillaSea;
            }
        }

        _state[block] = Guessed;
        _changed = true;
        return true;
    }

    private static bool Fill(int block)
    {
        int bx = block % Zones;
        int bz = block / Zones;
        int zoneX = CenterX - Zones / 2 + bx;
        int zoneZ = CenterZ - Zones / 2 + bz;
        Heightmap ground = Heightmap.FindHeightmap(new Vector3(zoneX * Zone, 0f, zoneZ * Zone));

        if (!ground || ground.m_width != Zone || ground.m_scale != 1f)
        {
            _state[block] = NotLoaded;
            return false;
        }

        int size = Size;
        float baseY = ground.transform.position.y;

        try
        {
            for (int row = 0; row < Zone; row++)
            {
                int at = (bz * Zone + row) * size + bx * Zone;

                for (int i = 0; i < Zone; i++)
                {
                    float height = ground.GetHeight(i, row) + baseY;
                    ushort half = Mathf.FloatToHalf(height - TideState.VanillaSea);
                    float worldX = OriginX + bx * Zone + i;
                    float worldZ = OriginZ + bz * Zone + row;
                    ushort keep = Mathf.FloatToHalf(Mathf.Clamp01(KeepAt(worldX, worldZ)));
                    _halves[(at + i) * Stride] = half;
                    ushort open = Mathf.FloatToHalf(Mathf.Clamp01(OpenAt(worldX, worldZ)));
                    _halves[(at + i) * Stride + 1] = open;
                    _halves[(at + i) * Stride + 2] = keep;
                    _keeps[at + i] = Mathf.HalfToFloat(keep);
                    _opens[at + i] = Mathf.HalfToFloat(open);
                    _heights[at + i] = Mathf.HalfToFloat(half) + TideState.VanillaSea;
                }
            }
        }
        catch (System.Exception)
        {
            // Ground whose heights are not made yet; it is read again once it is.
            _state[block] = NotLoaded;
            return false;
        }

        _state[block] = Read;
        _changed = true;
        return true;
    }

    /// <summary>Sends the heights to the shader if they changed, and where they lie.</summary>
    private static void Send()
    {
        int size = Size;

        if (!_texture || _texture.width != size)
        {
            _texture = new Texture2D(size, size, TextureFormat.RGBAHalf, false, true)
            {
                name = "Living Sea sea floor",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            _changed = true;
        }

        if (_changed)
        {
            _texture.SetPixelData(_halves, 0);
            _texture.Apply(false, false);
            Shader.SetGlobalTexture(GroundProperty, _texture);
            _changed = false;
        }

        Shader.SetGlobalVector(AreaProperty, new Vector4(OriginX, OriginZ, size, TideState.VanillaSea));
        Shader.SetGlobalFloat(EdgeProperty, Tuning.FloorEdge);
    }
}
