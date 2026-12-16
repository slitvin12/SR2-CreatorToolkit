using System;

namespace CreatorToolkit;

// Pure policy for live FPS / 1% Low / frame-time telemetry. Zero Unity, I/O or native references.
internal readonly record struct FpsTelemetrySnapshot(
    float AvgFps,
    float OnePercentLowFps,
    float AvgMs,
    float P99Ms,
    float MaxMs,
    int Samples)
{
    internal bool Valid => Samples > 0 && float.IsFinite(AvgFps) && AvgFps > 0f;
    internal static FpsTelemetrySnapshot Empty => new(0f, 0f, 0f, 0f, 0f, 0);
}

internal static class FpsTelemetryPolicy
{
    internal const int WindowCapacity = 240;
    internal const float RefreshSeconds = 0.5f;
    internal const float MinSampleMs = 0.1f;
    internal const float MaxSampleMs = 2000f;

    internal static bool AcceptDelta(float unscaledDeltaSeconds, out float ms)
    {
        ms = 0f;
        if (!float.IsFinite(unscaledDeltaSeconds) || unscaledDeltaSeconds <= 0f) return false;
        float candidate = unscaledDeltaSeconds * 1000f;
        if (!float.IsFinite(candidate) || candidate < MinSampleMs || candidate > MaxSampleMs) return false;
        ms = candidate;
        return true;
    }

    // Zero-allocation computation using a caller-owned scratch buffer.
    // Nearest-rank P99: sorted[Clamp(ceil(0.99 * count) - 1, 0, count - 1)].
    // 1% Low FPS = 1000 / P99Ms (industry-standard 99th-percentile frame-time reciprocal).
    internal static FpsTelemetrySnapshot Summarize(float[] samples, int count, float[] scratch)
    {
        if (samples == null || scratch == null || count <= 0 || count > samples.Length || count > scratch.Length)
            return FpsTelemetrySnapshot.Empty;

        int valid = 0;
        double sum = 0d;
        for (int i = 0; i < count; i++)
        {
            float v = samples[i];
            if (!float.IsFinite(v) || v < MinSampleMs || v > MaxSampleMs) continue;
            scratch[valid++] = v;
            sum += v;
        }
        if (valid == 0 || !double.IsFinite(sum) || sum <= 0d)
            return FpsTelemetrySnapshot.Empty;

        Array.Sort(scratch, 0, valid);
        float avgMs = (float)(sum / valid);
        // True 1% Low: mean frame time of the slowest 1% of frames (at least 1 frame).
        int worstCount = Math.Max(1, (int)Math.Ceiling(valid * 0.01));
        double worstSum = 0d;
        for (int i = valid - worstCount; i < valid; i++) worstSum += scratch[i];
        float p99Ms = (float)(worstSum / worstCount);
        float maxMs = scratch[valid - 1];
        float avgFps = 1000f / avgMs;
        float lowFps = p99Ms > 0f ? 1000f / p99Ms : 0f;

        if (!float.IsFinite(avgFps) || !float.IsFinite(lowFps))
            return FpsTelemetrySnapshot.Empty;

        return new FpsTelemetrySnapshot(avgFps, lowFps, avgMs, p99Ms, maxMs, valid);
    }

    internal static float StepEma(float current, float sample, float alpha)
    {
        if (!float.IsFinite(sample) || sample <= 0f) return float.IsFinite(current) ? current : 0f;
        if (!float.IsFinite(current) || current <= 0f) return sample;
        float a = Math.Clamp(float.IsFinite(alpha) ? alpha : 0.2f, 0.01f, 1f);
        return current + (sample - current) * a;
    }
}
