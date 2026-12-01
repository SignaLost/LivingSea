namespace LivingSea.Core;

/// <summary>One train of Living Sea's waves, as <see cref="Tuning.Swell" /> and <see cref="Tuning.WindSea" /> list them.</summary>
internal readonly struct WaveTrain
{
    internal readonly float Length;
    internal readonly float Height;
    internal readonly float Steepness;

    /// <summary>Degrees clockwise off the way the current or the wind runs.</summary>
    internal readonly float Bearing;

    /// <summary>Radians the train is shifted by, so trains do not all crest together at the world's middle.</summary>
    internal readonly float Phase;

    internal WaveTrain(float length, float height, float steepness, float bearing, float phase)
    {
        Length = length;
        Height = height;
        Steepness = steepness;
        Bearing = bearing;
        Phase = phase;
    }
}
