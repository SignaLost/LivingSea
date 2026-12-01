using System.Collections.Generic;
using LivingSea.Core;
using UnityEngine;

namespace LivingSea.Modules;

/// <summary>
///     The wakes creatures and players leave as they move through water. A square of the sea around the camera is
///     kept on the CPU, a value every quarter meter, in two layers:
///     the surface's small ripples, worked out as waves spreading over the square at a fixed speed: whatever moves
///     through the water pushes it down under its body, and the push runs out from there, so something moving faster
///     than the ripples drags a V of waves behind it and something wading slowly sends rings ahead and around;
///     and the churned water right behind the body, a narrow trail that fades over a couple of seconds.
///     The water shader tilts the light by the ripples and draws churned foam on the trail. Only this machine sees
///     its wakes; nothing floats on them. While nothing moves and the ripples have died away, nothing is worked out.
/// </summary>
internal static class Wakes
{
    private static readonly int TextureProperty = Shader.PropertyToID("_LS_Wakes");
    private static readonly int AreaProperty = Shader.PropertyToID("_LS_WakeArea");

    /// <summary>Meters of ripple height the texture's full range stands for, either way.</summary>
    internal const float RippleRange = 0.2f;

    private static readonly Dictionary<Character, Vector3> Last = new Dictionary<Character, Vector3>();
    private static readonly List<Character> Gone = new List<Character>();
    private static readonly List<Mover> Moving = new List<Mover>();

    private struct Mover
    {
        internal float FromX;
        internal float FromZ;
        internal float ToX;
        internal float ToZ;
        internal float Radius;
        internal float Strength;
    }

    private static float[] _height;
    private static float[] _before;
    private static float[] _next;
    private static float[] _trail;
    private static float[] _spare;
    private static byte[] _bytes;
    private static Texture2D _texture;
    private static float _originX;
    private static float _originZ;
    private static float _owed;
    private static float _quiet;
    private static bool _sent;

    /// <summary>Values across the square.</summary>
    internal static int Size => Tuning.WakeTexels;

    /// <summary>Meters between two values.</summary>
    internal static float Step => Tuning.WakeArea / Tuning.WakeTexels;

    /// <summary>Creatures making wakes in the last frame, for the water snapshot.</summary>
    internal static int Making { get; private set; }

    /// <summary>Keeps the square around the camera, moves the ripples on and marks this frame's wakes; called every frame while Living Sea's water is drawn.</summary>
    internal static void Tick(Vector3 camera, float seconds)
    {
        int size = Size;
        float step = Step;

        if (_height == null || _height.Length != size * size)
        {
            _height = new float[size * size];
            _before = new float[size * size];
            _next = new float[size * size];
            _trail = new float[size * size];
            _spare = new float[size * size];
            _bytes = new byte[size * size * 2];
            _originX = Snap(camera.x - Tuning.WakeArea / 2f);
            _originZ = Snap(camera.z - Tuning.WakeArea / 2f);
            _quiet = float.MaxValue;
            _sent = false;
            Last.Clear();
        }

        seconds = Mathf.Clamp(seconds, 0f, 0.25f);
        Follow(camera, size, step);
        Gather(camera, seconds);

        if (Moving.Count > 0)
        {
            _quiet = 0f;
        }
        else
        {
            _quiet += seconds;
        }

        // Ripples and trails are gone a few seconds after the last thing moved; until then they are worked out.
        if (_quiet > Tuning.WakeSettleSeconds)
        {
            _owed = 0f;

            if (!_sent)
            {
                Clear();
                Send(size);
                _sent = true;
            }

            return;
        }

        _owed = Mathf.Min(_owed + seconds, Tuning.WakeRippleStep * Tuning.WakeMostSteps);
        int steps = 0;

        while (_owed >= Tuning.WakeRippleStep)
        {
            _owed -= Tuning.WakeRippleStep;
            float along = (steps + 1f) * Tuning.WakeRippleStep / Mathf.Max(seconds, Tuning.WakeRippleStep);
            Push(Mathf.Clamp01(along), size, step);
            Spread(size, step);
            steps++;
        }

        Fade(Mathf.Exp(-seconds / Tuning.WakeTrailSeconds));
        Trail(size, step);
        Send(size);
        _sent = false;
    }

    /// <summary>Forgets every wake, when the water is no longer drawn or the world is left.</summary>
    internal static void Reset()
    {
        _height = null;
        _before = null;
        _next = null;
        _trail = null;
        _spare = null;
        _bytes = null;
        Last.Clear();
        Moving.Clear();
        Making = 0;
        Shader.SetGlobalVector(AreaProperty, Vector4.zero);
    }

    /// <summary>The ripples' height at a value of the square, in meters; for the checks.</summary>
    internal static float RippleAt(float x, float z)
    {
        return _height == null ? 0f : Sample(_height, x, z);
    }

    /// <summary>How churned the water is at a point, from 0 to 1; 0 outside the square.</summary>
    internal static float TrailAt(float x, float z)
    {
        return _trail == null ? 0f : Sample(_trail, x, z);
    }

    private static float Sample(float[] values, float x, float z)
    {
        int size = Size;
        float fx = (x - _originX) / Step;
        float fz = (z - _originZ) / Step;

        if (fx < 0f || fz < 0f || fx > size - 1 || fz > size - 1)
        {
            return 0f;
        }

        int x0 = Mathf.Min(Mathf.FloorToInt(fx), size - 2);
        int z0 = Mathf.Min(Mathf.FloorToInt(fz), size - 2);
        float tx = fx - x0;
        float tz = fz - z0;
        float low = Mathf.Lerp(values[z0 * size + x0], values[z0 * size + x0 + 1], tx);
        float high = Mathf.Lerp(values[(z0 + 1) * size + x0], values[(z0 + 1) * size + x0 + 1], tx);

        return Mathf.Lerp(low, high, tz);
    }

    private static float Snap(float meters)
    {
        return Mathf.Floor(meters / Step) * Step;
    }

    private static void Clear()
    {
        System.Array.Clear(_height, 0, _height.Length);
        System.Array.Clear(_before, 0, _before.Length);
        System.Array.Clear(_trail, 0, _trail.Length);
    }

    /// <summary>Moves the square with the camera in whole steps, keeping the ripples and trails still inside it.</summary>
    private static void Follow(Vector3 camera, int size, float step)
    {
        float wantedX = Snap(camera.x - Tuning.WakeArea / 2f);
        float wantedZ = Snap(camera.z - Tuning.WakeArea / 2f);

        if (Mathf.Abs(wantedX - _originX) < Tuning.WakeFollow && Mathf.Abs(wantedZ - _originZ) < Tuning.WakeFollow)
        {
            return;
        }

        int shiftX = Mathf.RoundToInt((wantedX - _originX) / step);
        int shiftZ = Mathf.RoundToInt((wantedZ - _originZ) / step);
        Shift(ref _height, shiftX, shiftZ, size);
        Shift(ref _before, shiftX, shiftZ, size);
        Shift(ref _trail, shiftX, shiftZ, size);
        _originX += shiftX * step;
        _originZ += shiftZ * step;
    }

    private static void Shift(ref float[] values, int shiftX, int shiftZ, int size)
    {
        for (int z = 0; z < size; z++)
        {
            for (int x = 0; x < size; x++)
            {
                int fromX = x + shiftX;
                int fromZ = z + shiftZ;
                _spare[z * size + x] = fromX >= 0 && fromZ >= 0 && fromX < size && fromZ < size ? values[fromZ * size + fromX] : 0f;
            }
        }

        (values, _spare) = (_spare, values);
    }

    /// <summary>Finds every creature moving through the water near the camera this frame, and where it went.</summary>
    private static void Gather(Vector3 camera, float seconds)
    {
        Moving.Clear();
        Gone.Clear();

        foreach (KeyValuePair<Character, Vector3> pair in Last)
        {
            if (!pair.Key)
            {
                Gone.Add(pair.Key);
            }
        }

        foreach (Character gone in Gone)
        {
            Last.Remove(gone);
        }

        foreach (Character character in Character.GetAllCharacters())
        {
            if (!character)
            {
                continue;
            }

            Vector3 now = character.transform.position;
            bool had = Last.TryGetValue(character, out Vector3 before);
            Last[character] = now;

            float dx = now.x - camera.x;
            float dz = now.z - camera.z;

            if (!had || seconds <= 0f || dx * dx + dz * dz > Tuning.WakeRange * Tuning.WakeRange || !character.InWater())
            {
                continue;
            }

            float moved = Mathf.Sqrt((now.x - before.x) * (now.x - before.x) + (now.z - before.z) * (now.z - before.z));
            float speed = moved / seconds;

            // A jump of many meters in one frame is a teleport or a respawn, not a swim.
            if (speed < Tuning.WakeSlowest || moved > Tuning.WakeLongestStep)
            {
                continue;
            }

            Moving.Add(new Mover
            {
                FromX = before.x,
                FromZ = before.z,
                ToX = now.x,
                ToZ = now.z,
                Radius = Mathf.Clamp(character.GetRadius(), Tuning.WakeNarrowest, Tuning.WakeWidest),
                Strength = Mathf.Clamp01(speed / Tuning.WakeFastest)
            });
        }

        Making = Moving.Count;
    }

    /// <summary>Pushes the surface down under each moving body, where it is that far through this frame's move.</summary>
    private static void Push(float along, int size, float step)
    {
        foreach (Mover mover in Moving)
        {
            float cx = Mathf.Lerp(mover.FromX, mover.ToX, along);
            float cz = Mathf.Lerp(mover.FromZ, mover.ToZ, along);
            float radius = mover.Radius;
            float push = Tuning.WakePush * mover.Strength * Tuning.WakeRippleStep;
            int minX = Mathf.Max(1, Mathf.FloorToInt((cx - radius - _originX) / step));
            int maxX = Mathf.Min(size - 2, Mathf.CeilToInt((cx + radius - _originX) / step));
            int minZ = Mathf.Max(1, Mathf.FloorToInt((cz - radius - _originZ) / step));
            int maxZ = Mathf.Min(size - 2, Mathf.CeilToInt((cz + radius - _originZ) / step));

            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float ox = _originX + x * step - cx;
                    float oz = _originZ + z * step - cz;
                    float distance = Mathf.Sqrt(ox * ox + oz * oz);

                    if (distance < radius)
                    {
                        float share = 1f - distance / radius;
                        _height[z * size + x] -= push * share * share;
                    }
                }
            }
        }
    }

    /// <summary>One step of the ripples running outward over the square, losing a little as they go; the square's rim stays flat.</summary>
    private static void Spread(int size, float step)
    {
        float speed = Tuning.WakeRippleSpeed * Tuning.WakeRippleStep / step;
        float pull = speed * speed;
        float keep = Tuning.WakeRippleKeep;

        for (int z = 1; z < size - 1; z++)
        {
            int row = z * size;

            for (int x = 1; x < size - 1; x++)
            {
                int i = row + x;
                float here = _height[i];
                float around = _height[i - 1] + _height[i + 1] + _height[i - size] + _height[i + size] - 4f * here;
                float next = (2f * here - _before[i] + pull * around) * keep;
                _next[i] = next > -1e-5f && next < 1e-5f ? 0f : next;
            }
        }

        float[] old = _before;
        _before = _height;
        _height = _next;
        _next = old;
    }

    private static void Fade(float keep)
    {
        for (int i = 0; i < _trail.Length; i++)
        {
            float mark = _trail[i] * keep;
            _trail[i] = mark < Tuning.WakeFaint ? 0f : mark;
        }
    }

    /// <summary>Marks the churned water right behind each moving body, narrower than the body, keeping whatever was stronger.</summary>
    private static void Trail(int size, float step)
    {
        foreach (Mover mover in Moving)
        {
            float radius = mover.Radius * Tuning.WakeTrailWidth;
            float ax = mover.FromX;
            float az = mover.FromZ;
            float lx = mover.ToX - ax;
            float lz = mover.ToZ - az;
            float length2 = Mathf.Max(lx * lx + lz * lz, 1e-6f);
            int minX = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(ax, mover.ToX) - radius - _originX) / step));
            int maxX = Mathf.Min(size - 1, Mathf.CeilToInt((Mathf.Max(ax, mover.ToX) + radius - _originX) / step));
            int minZ = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(az, mover.ToZ) - radius - _originZ) / step));
            int maxZ = Mathf.Min(size - 1, Mathf.CeilToInt((Mathf.Max(az, mover.ToZ) + radius - _originZ) / step));

            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float px = _originX + x * step - ax;
                    float pz = _originZ + z * step - az;
                    float t = Mathf.Clamp01((px * lx + pz * lz) / length2);
                    float ox = px - lx * t;
                    float oz = pz - lz * t;
                    float distance = Mathf.Sqrt(ox * ox + oz * oz);

                    if (distance >= radius)
                    {
                        continue;
                    }

                    float mark = mover.Strength * (1f - distance / radius);
                    int i = z * size + x;

                    if (mark > _trail[i])
                    {
                        _trail[i] = mark;
                    }
                }
            }
        }
    }

    /// <summary>Sends the ripples (red, around the middle value) and the trail (green) to the shader, a byte each.</summary>
    private static void Send(int size)
    {
        if (!_texture || _texture.width != size)
        {
            _texture = new Texture2D(size, size, TextureFormat.RG16, false, true)
            {
                name = "Living Sea wakes",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        for (int i = 0; i < _height.Length; i++)
        {
            _bytes[i * 2] = (byte)Mathf.RoundToInt(Mathf.Clamp01(_height[i] / RippleRange * 0.5f + 0.5f) * 255f);
            _bytes[i * 2 + 1] = (byte)Mathf.RoundToInt(Mathf.Clamp01(_trail[i]) * 255f);
        }

        _texture.SetPixelData(_bytes, 0);
        _texture.Apply(false, false);
        Shader.SetGlobalTexture(TextureProperty, _texture);
        Shader.SetGlobalVector(AreaProperty, new Vector4(_originX, _originZ, Tuning.WakeArea, size));
    }
}
