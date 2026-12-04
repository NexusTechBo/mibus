using MiBus.Application.Tracking.Live;

namespace MiBus.Application.Tracking.Projection;

public static class AverageSpeed
{
    public const int MaxSamples = 11;

    public static readonly TimeSpan SampleSpacing = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(60);

    public static IReadOnlyList<ProgressSample> Append(IReadOnlyList<ProgressSample> samples, ProgressSample current)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (samples.Count > 0 && current.RecordedAtMs < samples[^1].RecordedAtMs)
        {
            return samples;
        }

        var oldestAllowed = current.RecordedAtMs - (long)Window.TotalMilliseconds;
        var result = new List<ProgressSample>(MaxSamples + 1);
        foreach (var sample in samples)
        {
            if (sample.RecordedAtMs >= oldestAllowed)
            {
                result.Add(sample);
            }
        }

        if (result.Count == 0 || current.RecordedAtMs - result[^1].RecordedAtMs >= (long)SampleSpacing.TotalMilliseconds)
        {
            result.Add(current);
        }

        return result.Count > MaxSamples ? result[^MaxSamples..] : result;
    }

    public static double? AverageKmh(IReadOnlyList<ProgressSample> samples, ProgressSample current)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (samples.Count == 0)
        {
            return null;
        }

        var oldest = samples[0];
        var elapsedMs = current.RecordedAtMs - oldest.RecordedAtMs;
        if (elapsedMs < (long)MinInterval.TotalMilliseconds)
        {
            return null;
        }

        var kmh = (current.ProgressM - oldest.ProgressM) / (elapsedMs / 1000d) * 3.6;
        return Math.Max(0, kmh);
    }
}
