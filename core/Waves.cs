using UnityEngine;

namespace LivingSea.Core;

/// <summary>
///     Living Sea's own waves: a sum of Gerstner trains, which round the troughs and pinch the crests, moving the
///     surface sideways as well as up and down. Each frame the trains are laid out and packed into the lists the
///     water shader reads, and the same lists answer everything that floats, so what is drawn and what is ridden are
///     one surface.
///     Two kinds of train make the sea: the swell (<see cref="Tuning.Swell" />), which runs with the sea's current and
///     is there in a calm, and the wind's waves (<see cref="Tuning.WindSea" />), which run around the wind and grow
///     with it. The game eases between an old and a new wind over a few seconds by blending two whole wave fields,
///     and the current turns at the start of each day in the same way; a wave sum is linear in its heights, so each
///     train is listed once for the old way and once for the new, with its height shared out by the blend.
///     Toward the shore every train shrinks with the water under it (<see cref="SeaFloor" />), the longest first,
///     down to the share kept at that shore, which runs on up the beach.
///     Whatever changes here must change in Shaders/LivingSeaWater.cginc (Gerstner) in the same way and order.
/// </summary>
internal static class Waves
{
    /// <summary>Trains the shader's lists hold; the lists are always sent this long.</summary>
    internal const int Max = 24;

    private const float Gravity = 9.81f;

    /// <summary>Per train: the way it runs (x and z), its wave number (radians per meter) and its angular speed (radians per second).</summary>
    internal static readonly Vector4[] Runs = new Vector4[Max];

    /// <summary>Per train: its height, its sideways reach (steepness times height), its phase, and 1 if it is a big wave.</summary>
    internal static readonly Vector4[] Shapes = new Vector4[Max];

    /// <summary>Per train: meters of water under it below which it starts to shrink toward the shore.</summary>
    internal static readonly float[] Shores = new float[Max];

    /// <summary>Trains in use.</summary>
    internal static int Count { get; private set; }

    /// <summary>The train standing tallest, whose crests break on the shore and as whitecaps; -1 with no waves.</summary>
    internal static int Tallest { get; private set; } = -1;

    /// <summary>The tallest of the trains the wind raises, whose crests break as whitecaps; -1 with none.</summary>
    internal static int TallestWind { get; private set; } = -1;

    /// <summary>Meters of all the trains' heights together over deep water.</summary>
    internal static float Total { get; private set; }

    /// <summary>The height the sea's surface stands at, from which the water under the waves is measured.</summary>
    internal static float SeaLevel { get; set; } = TideState.VanillaSea;

    /// <summary>
    ///     Lays out the trains for the game's two winds and the blend between them (xyz way, w strength), and the
    ///     current's way before and after its daily turn (degrees clockwise from north) and how far it has turned.
    /// </summary>
    internal static void Update(Vector4 wind1, Vector4 wind2, float alpha, float currentFrom, float currentTo, float turned)
    {
        alpha = Mathf.Clamp01(alpha);
        turned = Mathf.Clamp01(turned);
        float strength = Mathf.Clamp01(Mathf.Lerp(wind1.w, wind2.w, alpha));
        float swell = 1f + Tuning.SwellStorm * strength;
        int count = 0;

        foreach (WaveTrain train in Tuning.Swell)
        {
            count = Add(count, train, currentFrom, train.Height * swell * (1f - turned), train.Steepness);
            count = Add(count, train, currentTo, train.Height * swell * turned, train.Steepness);
        }

        int swellCount = count;
        count = AddWind(count, wind1, 1f - alpha);
        count = AddWind(count, wind2, alpha);

        // Pinched too far, the surface folds over itself and the floating can no longer find a single height.
        float fold = 0f;

        for (int i = 0; i < count; i++)
        {
            fold += Runs[i].z * Shapes[i].y;
        }

        if (fold > Tuning.WaveFold)
        {
            float scale = Tuning.WaveFold / fold;

            for (int i = 0; i < count; i++)
            {
                Shapes[i].y *= scale;
            }
        }

        for (int i = count; i < Max; i++)
        {
            Runs[i] = Vector4.zero;
            Shapes[i] = Vector4.zero;
            Shores[i] = 0f;
        }

        Count = count;
        Tallest = -1;
        TallestWind = -1;
        Total = 0f;

        for (int i = 0; i < count; i++)
        {
            Total += Shapes[i].x;

            if (Tallest < 0 || Shapes[i].x > Shapes[Tallest].x)
            {
                Tallest = i;
            }

            if (i >= swellCount && (TallestWind < 0 || Shapes[i].x > Shapes[TallestWind].x))
            {
                TallestWind = i;
            }
        }
    }

    /// <summary>The wind's waves for one of the game's two winds, with their share of the blend.</summary>
    private static int AddWind(int count, Vector4 wind, float share)
    {
        float length = Mathf.Sqrt(wind.x * wind.x + wind.z * wind.z);

        if (share <= 0f || length < 1e-4f)
        {
            return count;
        }

        float strength = Mathf.Clamp01(wind.w);
        float grown = Mathf.Pow(strength, Tuning.WindSeaPower) * share;
        float steep = Mathf.Lerp(Tuning.WindSeaCalmSteepness, 1f, strength);
        float bearing = Mathf.Atan2(wind.x, wind.z) / Mathf.Deg2Rad;

        foreach (WaveTrain train in Tuning.WindSea)
        {
            count = Add(count, train, bearing, train.Height * grown, train.Steepness * steep);
        }

        return count;
    }

    private static int Add(int count, WaveTrain train, float way, float height, float steepness)
    {
        height *= Tuning.WaveHeight;

        if (count >= Max || height <= 0f || train.Length <= 0f)
        {
            return count;
        }

        float bearing = (way + train.Bearing) * Mathf.Deg2Rad;
        float k = 2f * Mathf.PI / train.Length;

        Runs[count] = new Vector4(Mathf.Sin(bearing), Mathf.Cos(bearing), k, Mathf.Sqrt(Gravity * k) * Tuning.WaveSpeed);
        Shapes[count] = new Vector4(height, steepness * height, train.Phase, train.Length >= Tuning.BigWave ? 1f : 0f);
        Shores[count] = Mathf.Clamp(train.Length * Tuning.ShoreTaper, Tuning.ShoreTaperShallowest, Tuning.ShoreTaperDeepest);

        return count + 1;
    }

    /// <summary>
    ///     How much of a train is left over water this deep: all of it in deep water, shrinking toward the shore down
    ///     to the share kept there, which is also what runs up onto the land; only where the sea floor counts.
    /// </summary>
    internal static float Taper(float water, float shore, float keep, float weight)
    {
        float t = Mathf.Clamp01(water / shore);
        t = t * t * (3f - 2f * t);
        return 1f - weight + weight * (keep + (1f - keep) * t);
    }

    /// <summary>
    ///     How far the surface that starts over a point is moved, at a time in seconds: sideways in x and z, and up.
    ///     <paramref name="depth" /> is the game's depth share at the tile (0 on still water) and <paramref name="wind" />
    ///     1 where the water takes the world's wind; near the camera, where the sea floor is known, the floor shapes the
    ///     waves instead of the tile. <paramref name="small" /> and <paramref name="big" /> scale the short and the long
    ///     trains. No wave stands taller than the water under it allows (0.78 of the depth): all are held to that
    ///     together. Must match Gerstner in the water shader.
    /// </summary>
    internal static void Displace(float x, float z, float time, float depth, float wind, float small, float big, out float dx, out float dy, out float dz)
    {
        dx = dy = dz = 0f;
        SeaFloor.Sample(x, z, out float ground, out float keep, out float weight);
        float water = SeaLevel - ground;
        float counts = Mathf.Lerp(depth, wind, weight);
        float total = 0f;

        for (int i = 0; i < Count; i++)
        {
            total += counts * (Shapes[i].w > 0.5f ? big : small) * Taper(water, Shores[i], keep, weight) * Shapes[i].x;
        }

        float allowed = Tuning.BreakerIndex * 0.5f * Mathf.Max(water, 0f);
        float held = Mathf.Lerp(1f, Mathf.Clamp01(allowed / Mathf.Max(total, 1e-4f)), weight);

        for (int i = 0; i < Count; i++)
        {
            Vector4 run = Runs[i];
            Vector4 shape = Shapes[i];
            float share = counts * (shape.w > 0.5f ? big : small) * Taper(water, Shores[i], keep, weight) * held;
            float angle = run.z * (run.x * x + run.y * z) - run.w * time + shape.z;
            float sin = Mathf.Sin(angle);
            float cos = Mathf.Cos(angle);

            dx += share * shape.y * run.x * cos;
            dz += share * shape.y * run.y * cos;
            dy += share * shape.x * sin;
        }
    }

    /// <summary>As the other, for water that takes the world's wind wherever the game's depth share is above nothing.</summary>
    internal static void Displace(float x, float z, float time, float depth, float small, float big, out float dx, out float dy, out float dz)
    {
        Displace(x, z, time, depth, depth > 0f ? 1f : 0f, small, big, out dx, out dy, out dz);
    }

    /// <summary>
    ///     The height of the surface over a point, from the water's own level. The surface moves sideways, so the
    ///     part of it lying over the point is found first, a few steps each closer to it.
    /// </summary>
    internal static float Height(float x, float z, float time, float depth, float small, float big)
    {
        return Height(x, z, time, depth, depth > 0f ? 1f : 0f, small, big);
    }

    /// <summary>As the other, saying whether the water takes the world's wind where the game's depth share is nothing.</summary>
    internal static float Height(float x, float z, float time, float depth, float wind, float small, float big)
    {
        if (Count == 0)
        {
            return 0f;
        }

        float fromX = x;
        float fromZ = z;
        float dy = 0f;

        if (depth > 0f || wind > 0f)
        {
            float dx, dz;

            for (int step = 0; step < Tuning.WaveSearchSteps; step++)
            {
                Displace(fromX, fromZ, time, depth, wind, small, big, out dx, out dy, out dz);
                fromX = x - dx;
                fromZ = z - dz;
            }

            Displace(fromX, fromZ, time, depth, wind, small, big, out dx, out dy, out dz);
        }

        return Blend(fromX, fromZ, time, dy);
    }

    /// <summary>
    ///     The height of the water's surface over the point where it rests, from the waves' height there, with the
    ///     swash: each crest of the tallest train that faces the shore breaks at the surf's outer edge, runs in and up
    ///     the sand as a thin sheet, slowing as it climbs, and drains back down below the still water; sand it has just
    ///     left keeps a film for a moment. Where no wave faces the shore the waves alone stand. Must match SwashAt,
    ///     SwashUncovered and SwashSurface in the water shader.
    /// </summary>
    internal static float Blend(float x, float z, float time, float waves)
    {
        if (Tallest < 0 || Tallest >= Count)
        {
            return waves;
        }

        SeaFloor.Sample(x, z, out float ground, out float keep, out float open, out float weight);
        SeaFloor.Sample(x + 0.5f, z, out float east, out float unused);
        SeaFloor.Sample(x - 0.5f, z, out float west, out unused);
        SeaFloor.Sample(x, z + 0.5f, out float north, out unused);
        SeaFloor.Sample(x, z - 0.5f, out float south, out unused);
        float slopeX = east - west;
        float slopeZ = north - south;
        float steep = Mathf.Max(Mathf.Sqrt(slopeX * slopeX + slopeZ * slopeZ), 0.02f);
        float groundAbove = SeaFloor.GroundAt(x, z) - SeaLevel;
        Vector4 run = Runs[Tallest];
        float facing = (run.x * slopeX + run.y * slopeZ) / steep;
        float crashes = Mathf.Lerp(Tuning.ShoreGlideShare, 1f, Smooth(Tuning.ShoreGlide, Mathf.Max(Tuning.ShoreCrash, Tuning.ShoreGlide + 0.01f), facing))
            * Smooth(0.05f, 0.25f, open) * weight;
        float heavy = Smooth(0.1f, Mathf.Max(Tuning.SurfHeavy, 0.2f), Total * keep * open);
        float runUp = Mathf.Min(Mathf.Lerp(Tuning.RunUpCalm, Tuning.RunUpHeavy, heavy), steep * Mathf.Lerp(Tuning.RunUpReachCalm, Tuning.RunUpReachHeavy, heavy)) * crashes;
        float surf = Mathf.Lerp(Tuning.SurfWidthCalm, Tuning.SurfWidth, heavy) * steep * crashes;
        float backwash = runUp * Tuning.SwashBackwash;
        float period = 2f * Mathf.PI / Mathf.Max(run.w, 1e-3f);
        float turn = run.w * time;
        float cycle = turn / (2f * Mathf.PI);
        cycle -= Mathf.Floor(cycle);
        float rising = Mathf.Clamp(Tuning.SwashRising, 0.05f, 0.95f);
        float front;

        if (cycle < rising)
        {
            float u = 1f - cycle / rising;
            front = -surf + (runUp + surf) * (1f - u * u);
        }
        else
        {
            float v = (cycle - rising) / (1f - rising);
            front = runUp - (runUp + backwash) * v * v;
        }

        float crest = Mathf.Floor(turn / (2f * Mathf.PI));
        float drained = cycle < rising ? 0f : (cycle - rising) / (1f - rising);
        float swing = Smooth(0f, 0.1f, cycle) * (1f - Smooth(0.9f, 1f, cycle)) * Mathf.Lerp(Tuning.SwashWarbleIn, 1f, drained);
        float lobe = Mathf.Max(Tuning.SwashLobe, 0.1f);
        float warble = (Noise(x / lobe + crest * 7.31f + cycle * 0.8f, z / lobe + crest * 3.17f + cycle * 0.8f) - 0.5f) * 2f;
        float above = groundAbove - warble * swing * Mathf.Lerp(Tuning.SwashWarbleCalm, Tuning.SwashWarbleHeavy, heavy) * steep * crashes;

        float edge = Mathf.Max(front, -backwash);
        float active = Mathf.Clamp01((runUp + surf) / 0.02f);
        float low = Mathf.Min(edge, 0f);
        float holds = Smooth(low - (runUp + surf + 0.05f), low, above) * active;
        float level = low * Smooth(low - Mathf.Max(backwash * 2f, 0.02f), low, above);
        float sheet = Mathf.Lerp(Tuning.SwashSheetCalm, Tuning.SwashSheetHeavy, heavy);
        float rise = above < edge
            ? Mathf.Max(level, groundAbove + Mathf.Max(sheet * Mathf.Clamp01((edge - above) / Mathf.Max(sheet, 1e-3f)), Tuning.SwashLip))
            : Mathf.Min(groundAbove - Mathf.Min(above - edge, Tuning.SwashUnder), edge + 0.25f);

        if (above > -backwash && above < runUp && front <= above)
        {
            float left = rising + (1f - rising) * Mathf.Sqrt(Mathf.Clamp01((runUp - above) / Mathf.Max(runUp + backwash, 1e-4f)));
            float since = Mathf.Max((cycle < rising ? cycle + 1f : cycle) - left, 0f) * period;

            if (since < Tuning.SwashFilmSeconds)
            {
                rise = Mathf.Max(rise, groundAbove + Tuning.SwashFilm);
            }
        }

        return waves * (1f - holds) + rise * active;
    }

    /// <summary>The shader's smoothstep.</summary>
    private static float Smooth(float from, float to, float value)
    {
        float t = Mathf.Clamp01((value - from) / (to - from));
        return t * t * (3f - 2f * t);
    }

    /// <summary>The shader's Hash: repeats every 289 cells.</summary>
    private static float Hash(float x, float z)
    {
        x -= 289f * Mathf.Floor(x / 289f);
        z -= 289f * Mathf.Floor(z / 289f);
        x *= 123.34f;
        z *= 456.21f;
        x -= Mathf.Floor(x);
        z -= Mathf.Floor(z);
        float d = x * (x + 45.32f) + z * (z + 45.32f);
        x += d;
        z += d;
        float h = x * z;
        return h - Mathf.Floor(h);
    }

    /// <summary>The shader's Noise: smoothly blended Hash.</summary>
    private static float Noise(float x, float z)
    {
        float ix = Mathf.Floor(x);
        float iz = Mathf.Floor(z);
        float fx = x - ix;
        float fz = z - iz;
        float ux = fx * fx * (3f - 2f * fx);
        float uz = fz * fz * (3f - 2f * fz);
        float a = Hash(ix, iz);
        float b = Hash(ix + 1f, iz);
        float c = Hash(ix, iz + 1f);
        float d = Hash(ix + 1f, iz + 1f);
        return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uz);
    }
}
