using UnityEngine;

namespace LivingSea.Core;

/// <summary>
///     The fine moving detail on the water's surface, worked out the way ocean renderers do it (Tessendorf's sum of
///     waves through an FFT): a square of short wind waves, from two of the water's pixels up to the square's own size,
///     drawn from a wind spectrum, each moving at its own speed under gravity and surface tension, the square repeating
///     seamlessly. It is kept as the surface's slopes, one value per pixel of the water's pixel grid. How rough it is
///     follows measurements of real sea slopes against wind speed (Cox and Munk, 1954), so a stronger wind spreads the
///     sun into more glitter. It is only drawn; nothing floats on it.
/// </summary>
internal static class SurfaceDetail
{
    private const float Gravity = 9.81f;

    // Surface tension over density for water, in m³/s², which makes the shortest ripples run faster.
    private const float Tension = 7.28e-5f;

    private static int _texels;
    private static float[] _noiseRe;
    private static float[] _noiseIm;
    private static float[] _k;
    private static float[] _kx;
    private static float[] _kz;
    private static float[] _omega;
    private static float[] _weight;
    private static float[] _re;
    private static float[] _im;
    private static double _time;
    private static float _windAngle = float.NaN;
    private static float _windStrength = -1f;

    /// <summary>The surface's slope along x at each pixel of the square, rows running along z.</summary>
    internal static float[] SlopeX { get; private set; }

    /// <summary>The surface's slope along z at each pixel of the square, rows running along z.</summary>
    internal static float[] SlopeZ { get; private set; }

    /// <summary>Pixels along each side of the square.</summary>
    internal static int Texels => _texels;

    /// <summary>The root-mean-square slope the square is sized to, from the wind.</summary>
    internal static float TargetSlope { get; private set; }

    /// <summary>Sets the square up afresh: its size and the fixed random numbers its waves are drawn from.</summary>
    internal static void Reset()
    {
        _texels = Tuning.DetailTexels;
        int count = _texels * _texels;
        _noiseRe = new float[count];
        _noiseIm = new float[count];
        _k = new float[count];
        _kx = new float[count];
        _kz = new float[count];
        _omega = new float[count];
        _weight = new float[count];
        _re = new float[count];
        _im = new float[count];
        SlopeX = new float[count];
        SlopeZ = new float[count];
        _time = 0.0;
        _windAngle = float.NaN;
        _windStrength = -1f;

        var random = new System.Random(Tuning.DetailSeed);
        float step = 2f * Mathf.PI / Tuning.DetailSize;

        for (int row = 0; row < _texels; row++)
        {
            for (int column = 0; column < _texels; column++)
            {
                int i = row * _texels + column;
                float kx = (column < _texels / 2 ? column : column - _texels) * step;
                float kz = (row < _texels / 2 ? row : row - _texels) * step;
                float k = Mathf.Sqrt(kx * kx + kz * kz);
                _kx[i] = kx;
                _kz[i] = kz;
                _k[i] = k;
                _omega[i] = Mathf.Sqrt(Gravity * k + Tension * k * k * k);
                _noiseRe[i] = Gaussian(random);
                _noiseIm[i] = Gaussian(random);
            }
        }
    }

    /// <summary>Moves the square on by a frame of real time and sizes its waves for the game's two winds and the blend between them.</summary>
    internal static void Update(Vector4 wind1, Vector4 wind2, float alpha, float seconds)
    {
        if (_texels != Tuning.DetailTexels || SlopeX == null)
        {
            Reset();
        }

        alpha = Mathf.Clamp01(alpha);
        _time += Mathf.Clamp(seconds, 0f, 0.1f);
        float strength = Mathf.Clamp01(Mathf.Lerp(wind1.w, wind2.w, alpha));
        float windX = Mathf.Lerp(wind1.x, wind2.x, alpha);
        float windZ = Mathf.Lerp(wind1.z, wind2.z, alpha);
        float angle = windX * windX + windZ * windZ > 1e-8f ? Mathf.Atan2(windX, windZ) : 0f;

        if (float.IsNaN(_windAngle) || Mathf.Abs(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, _windAngle * Mathf.Rad2Deg)) > Tuning.DetailTurn
            || Mathf.Abs(strength - _windStrength) > Tuning.DetailChange)
        {
            Weigh(angle, strength);
        }

        Evolve();
        Transform();
    }

    /// <summary>The root-mean-square slope a wind of this strength (0 to 1, as the game gives it) gives the square.</summary>
    internal static float SlopeFor(float strength)
    {
        float meters = Mathf.Clamp01(strength) * Tuning.WindSpeedMost;
        return Mathf.Sqrt((0.003f + 0.00512f * meters) * Tuning.DetailShare);
    }

    // Each wave's size: Phillips' wind-wave spectrum (a little more weight on the shortest waves, which scatters the
    // sun's glints the way real ripples do), longer waves only as the wind rises, spread around the wind with
    // some running across it, fewer running against it, and none shorter than two of the water's pixels. The whole is
    // then scaled so the slopes it gives have the roughness measured on real seas for this wind.
    private static void Weigh(float angle, float strength)
    {
        _windAngle = angle;
        _windStrength = strength;
        float meters = Mathf.Max(strength * Tuning.WindSpeedMost, Tuning.DetailLeastWind);
        float largest = meters * meters / Gravity;
        float pixel = Tuning.DetailSize / _texels;
        float shortest = pixel * 0.7f;
        float wx = Mathf.Sin(angle);
        float wz = Mathf.Cos(angle);
        double total = 0.0;

        for (int i = 0; i < _weight.Length; i++)
        {
            float k = _k[i];

            if (k <= 0f)
            {
                _weight[i] = 0f;
                continue;
            }

            float along = (_kx[i] * wx + _kz[i] * wz) / k;
            float spread = Tuning.DetailAcross + (1f - Tuning.DetailAcross) * along * along;

            if (along < 0f)
            {
                spread *= Tuning.DetailAgainst;
            }

            float kl = k * largest;
            float spectrum = Mathf.Exp(-1f / Mathf.Max(kl * kl, 1e-6f)) / Mathf.Pow(k, Tuning.DetailSpectrumPower) * spread * Mathf.Exp(-k * k * shortest * shortest);
            _weight[i] = Mathf.Sqrt(spectrum * 0.5f);
            total += 2.0 * k * k * _weight[i] * _weight[i] * (_noiseRe[i] * _noiseRe[i] + _noiseIm[i] * _noiseIm[i]);
        }

        TargetSlope = SlopeFor(strength);
        float scale = total > 0.0 ? (float)(TargetSlope / System.Math.Sqrt(total)) : 0f;

        for (int i = 0; i < _weight.Length; i++)
        {
            _weight[i] *= scale;
        }
    }

    // The slopes' spectrum at this moment: each wave and its mirror turned by their own speed, then the x and z
    // slopes packed as one complex field (they are both real), so one inverse transform gives both.
    private static void Evolve()
    {
        int n = _texels;

        for (int row = 0; row < n; row++)
        {
            for (int column = 0; column < n; column++)
            {
                int i = row * n + column;
                int mirror = ((n - row) % n) * n + (n - column) % n;
                double turn = _omega[i] * _time;
                turn -= 2.0 * System.Math.PI * System.Math.Floor(turn / (2.0 * System.Math.PI));
                float c = (float)System.Math.Cos(turn);
                float s = (float)System.Math.Sin(turn);

                float aRe = _weight[i] * _noiseRe[i];
                float aIm = _weight[i] * _noiseIm[i];
                float bRe = _weight[mirror] * _noiseRe[mirror];
                float bIm = -_weight[mirror] * _noiseIm[mirror];

                float hRe = aRe * c - aIm * s + bRe * c + bIm * s;
                float hIm = aRe * s + aIm * c - bRe * s + bIm * c;

                // i·kx·h − kz·h
                _re[i] = -_kx[i] * hIm - _kz[i] * hRe;
                _im[i] = _kx[i] * hRe - _kz[i] * hIm;
            }
        }
    }

    private static void Transform()
    {
        int n = _texels;
        var lineRe = new float[n];
        var lineIm = new float[n];

        for (int row = 0; row < n; row++)
        {
            for (int column = 0; column < n; column++)
            {
                lineRe[column] = _re[row * n + column];
                lineIm[column] = _im[row * n + column];
            }

            Inverse(lineRe, lineIm);

            for (int column = 0; column < n; column++)
            {
                _re[row * n + column] = lineRe[column];
                _im[row * n + column] = lineIm[column];
            }
        }

        for (int column = 0; column < n; column++)
        {
            for (int row = 0; row < n; row++)
            {
                lineRe[row] = _re[row * n + column];
                lineIm[row] = _im[row * n + column];
            }

            Inverse(lineRe, lineIm);

            for (int row = 0; row < n; row++)
            {
                SlopeX[row * n + column] = lineRe[row];
                SlopeZ[row * n + column] = lineIm[row];
            }
        }
    }

    /// <summary>The unnormalized inverse discrete Fourier transform of a line whose length is a power of two, in place.</summary>
    internal static void Inverse(float[] re, float[] im)
    {
        int n = re.Length;

        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;

            for (; (j & bit) != 0; bit >>= 1)
            {
                j ^= bit;
            }

            j ^= bit;

            if (i < j)
            {
                float swapRe = re[i];
                re[i] = re[j];
                re[j] = swapRe;
                float swapIm = im[i];
                im[i] = im[j];
                im[j] = swapIm;
            }
        }

        for (int length = 2; length <= n; length <<= 1)
        {
            double angle = 2.0 * System.Math.PI / length;
            float stepRe = (float)System.Math.Cos(angle);
            float stepIm = (float)System.Math.Sin(angle);

            for (int start = 0; start < n; start += length)
            {
                float turnRe = 1f;
                float turnIm = 0f;

                for (int j = 0; j < length / 2; j++)
                {
                    int a = start + j;
                    int b = a + length / 2;
                    float tRe = re[b] * turnRe - im[b] * turnIm;
                    float tIm = re[b] * turnIm + im[b] * turnRe;
                    re[b] = re[a] - tRe;
                    im[b] = im[a] - tIm;
                    re[a] += tRe;
                    im[a] += tIm;
                    float nextRe = turnRe * stepRe - turnIm * stepIm;
                    turnIm = turnRe * stepIm + turnIm * stepRe;
                    turnRe = nextRe;
                }
            }
        }
    }

    private static float Gaussian(System.Random random)
    {
        double u = 1.0 - random.NextDouble();
        double v = random.NextDouble();
        return (float)(System.Math.Sqrt(-2.0 * System.Math.Log(u)) * System.Math.Cos(2.0 * System.Math.PI * v));
    }
}
