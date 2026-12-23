using System;

/// <summary>
/// Rough streaming tempo estimate from an audio stream: onset-flux autocorrelation
/// over a few seconds. No Godot dependency so it can be tested standalone.
/// </summary>
public sealed class TempoEstimator
{
    public const float MinBpm = 60f;
    public const float MaxBpm = 200f;
    public const float DefaultBpm = 120f;

    private const int HopSize = 1024;
    private const int HistoryHops = 256;

    private readonly float[] _flux = new float[HistoryHops];
    private int _head;
    private int _count;
    private float _acc;
    private int _accCount;
    private float _prevRms;
    private int _sinceAnalyze;

    public float Bpm { get; private set; } = DefaultBpm;
    public float Confidence { get; private set; }

    public void Reset()
    {
        Array.Clear(_flux);
        _head = 0;
        _count = 0;
        _acc = 0f;
        _accCount = 0;
        _prevRms = 0f;
        _sinceAnalyze = 0;
        Bpm = DefaultBpm;
        Confidence = 0f;
    }

    public void Push(ReadOnlySpan<float> mono, float sampleRate)
    {
        if (sampleRate <= 0f) return;
        for (var i = 0; i < mono.Length; i++)
        {
            var s = mono[i];
            _acc += s * s;
            _accCount++;
            if (_accCount < HopSize) continue;

            var rms = MathF.Sqrt(_acc / _accCount);
            var flux = MathF.Max(0f, rms - _prevRms);
            _prevRms = _prevRms * 0.55f + rms * 0.45f;
            _flux[_head] = flux;
            _head = (_head + 1) % HistoryHops;
            if (_count < HistoryHops) _count++;
            _acc = 0f;
            _accCount = 0;
            _sinceAnalyze++;

            if (_sinceAnalyze >= 16 && _count >= 48)
            {
                Analyze(sampleRate);
                _sinceAnalyze = 0;
            }
        }
    }

    private float At(int chronologicalIndex)
    {
        var start = (_head - _count + HistoryHops) % HistoryHops;
        return _flux[(start + chronologicalIndex) % HistoryHops];
    }

    private void Analyze(float sampleRate)
    {
        var hopSec = HopSize / sampleRate;
        var minLag = Math.Max(1, (int)MathF.Round(60f / (MaxBpm * hopSec)));
        var maxLag = Math.Min(_count - 1, (int)MathF.Round(60f / (MinBpm * hopSec)));
        if (maxLag <= minLag) return;

        double total = 0;
        for (var i = 0; i < _count; i++)
        {
            var v = At(i);
            total += v * v;
        }
        if (total < 1e-7) { Confidence = 0f; return; }

        double bestScore = 0;
        var bestLag = 0;
        for (var lag = minLag; lag <= maxLag; lag++)
        {
            double score = 0;
            var pairs = _count - lag;
            for (var i = lag; i < _count; i++)
                score += At(i) * At(i - lag);
            if (pairs <= 8) continue;
            score /= pairs;
            var bpm = 60f / (lag * hopSec);
            if (bpm < 75f) score *= 0.72;
            else if (bpm > 165f) score *= 0.78;
            if (score > bestScore)
            {
                bestScore = score;
                bestLag = lag;
            }
        }

        // Autocorrelation ties at lag and 2*lag; prefer the faster pulse when the
        // half-lag peak is comparably strong and stays below 180 BPM.
        var halfLag = (int)MathF.Round(bestLag / 2f);
        if (halfLag >= minLag && bestLag > 0)
        {
            var halfBpm = 60f / (halfLag * hopSec);
            if (halfBpm >= 80f && halfBpm <= 180f)
            {
                var halfScore = LagScore(halfLag);
                if (halfBpm > 165f) halfScore *= 0.78;
                else if (halfBpm < 75f) halfScore *= 0.72;
                if (halfScore >= bestScore * 0.78)
                {
                    bestLag = halfLag;
                    bestScore = halfScore;
                }
            }
        }

        var normalized = (float)(bestScore / (total / _count));
        Confidence = Math.Clamp(normalized, 0f, 1f);
        if (bestLag <= 0 || normalized < 0.1f) return;

        // Parabolic interpolation around the winning lag for a finer period.
        float refined = bestLag;
        if (bestLag > minLag && bestLag < maxLag)
        {
            var left = LagScore(bestLag - 1);
            var mid = bestScore;
            var right = LagScore(bestLag + 1);
            var denom = left - 2 * mid + right;
            if (Math.Abs(denom) > 1e-9) refined = bestLag + (float)((left - right) / (2 * denom));
        }
        var cand = Math.Clamp(60f / (refined * hopSec), MinBpm, MaxBpm);
        Bpm = Bpm + (cand - Bpm) * 0.25f;
    }

    private double LagScore(int lag)
    {
        double score = 0;
        var pairs = _count - lag;
        for (var i = lag; i < _count; i++) score += At(i) * At(i - lag);
        return pairs > 0 ? score / pairs : 0;
    }
}
