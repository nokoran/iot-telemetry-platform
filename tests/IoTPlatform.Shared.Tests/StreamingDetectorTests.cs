using System.Diagnostics;
using FluentAssertions;
using IoTPlatform.Analyzer;

namespace IoTPlatform.Shared.Tests;

public class StreamingDetectorTests
{
    // Box-Muller transform: produces standard normal N(0,1) samples from two uniform randoms.
    private static double NextGaussian(Random rng, double mean, double stddev)
    {
        double u1 = 1.0 - rng.NextDouble();
        double u2 = 1.0 - rng.NextDouble();
        double z  = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        return mean + stddev * z;
    }

    // Feed `warmup` normal values, return detector after warmup (count < 30 guard passed).
    private static StreamingDetector Warmed(int warmup = 50, double mean = 25.0, double stddev = 2.0)
    {
        var det = new StreamingDetector(zThreshold: 3.0);
        var rng = new Random(42);
        for (int i = 0; i < warmup; i++)
            det.IsAnomaly("d1", "temp", NextGaussian(rng, mean, stddev));
        return det;
    }

    // ── 1. Warmup guard ────────────────────────────────────────────────────
    [Fact]
    public void First29Values_NeverFlagged()
    {
        var det = new StreamingDetector();
        var rng = new Random(0);
        for (int i = 0; i < 29; i++)
            det.IsAnomaly("d", "s", NextGaussian(rng, 25, 2)).Should().BeFalse(
                because: $"iteration {i} is below the 30-sample warmup threshold");
    }

    // ── 2. Normal traffic — false-positive rate ────────────────────────────
    [Fact]
    public void NormalTraffic_FalsePositiveRateBelow1Pct()
    {
        // N(25, 2): all values drawn from the same distribution as the warmup.
        // z=3 threshold ⟹ theoretical FP rate for normal dist ≈ 0.27%.
        const int N = 10_000;
        var det = Warmed(warmup: 200);
        var rng = new Random(1);

        int fp = 0;
        for (int i = 0; i < N; i++)
            if (det.IsAnomaly("d1", "temp", NextGaussian(rng, 25, 2)))
                fp++;

        double fpRate = (double)fp / N;
        fpRate.Should().BeLessThan(0.01,
            because: $"FP rate {fpRate:P2} exceeds 1% for normally distributed data");
    }

    // ── 3. Obvious outliers — detection rate (recall) ─────────────────────
    [Fact]
    public void ObviousOutliers_DetectedWithHighRecall()
    {
        // Inject values at ±5σ (z=5): must always be detected after warmup.
        var det  = Warmed(warmup: 200, mean: 25, stddev: 2);
        double[] outliers = [-35, -15, 65, 75]; // z ≈ ±20–25

        foreach (var v in outliers)
            det.IsAnomaly("d1", "temp", v).Should().BeTrue(
                because: $"value {v} is far outside the learned distribution");
    }

    // ── 4. Borderline outliers — z ≈ 3.1 (just above threshold) ──────────
    [Fact]
    public void BorderlineOutlier_DetectedAboveThreshold()
    {
        // After warmup N(25,2), stddev ≈ 2.  3.1σ above mean = 31.2.
        var det = Warmed(warmup: 500, mean: 25, stddev: 2);
        det.IsAnomaly("d1", "temp", 31.5).Should().BeTrue(
            because: "31.5 is ~3.25σ above mean=25 with stddev≈2");
    }

    // ── 5. Constant stream — no spurious detections ────────────────────────
    [Fact]
    public void ConstantStream_NeverFlagged()
    {
        var det = new StreamingDetector();
        for (int i = 0; i < 200; i++)
            det.IsAnomaly("d1", "temp", 25.0).Should().BeFalse(
                because: "stddev of a constant stream is 0, guard must suppress detection");
    }

    // ── 6. Per-device isolation ────────────────────────────────────────────
    [Fact]
    public void PerDeviceState_IsIndependent()
    {
        var det = new StreamingDetector();
        var rng = new Random(7);

        // Warm up device A with N(25,2) — must NOT affect devB's state
        for (int i = 0; i < 200; i++)
            det.IsAnomaly("devA", "temp", NextGaussian(rng, 25, 2));

        // Device B: first 29 normal values → still inside warmup guard
        for (int i = 0; i < 29; i++)
            det.IsAnomaly("devB", "temp", NextGaussian(rng, 25, 2)).Should().BeFalse(
                because: $"devB iteration {i} is below the 30-sample warmup threshold");

        // Feed 171 more normal values so devB has a stable σ, then send 5σ outlier
        for (int i = 0; i < 171; i++)
            det.IsAnomaly("devB", "temp", NextGaussian(rng, 25, 2));

        det.IsAnomaly("devB", "temp", 999.0).Should().BeTrue(
            because: "999.0 is far beyond any σ learned from N(25,2) data");
    }

    // ── 7. Precision/recall over labelled dataset ──────────────────────────
    [Fact]
    public void LabelledDataset_PrecisionAndRecall()
    {
        // Build a labelled sequence:
        //   - 200 warmup normal values (not evaluated)
        //   - 970 normal values  → label = false
        //   -  30 injected 5σ outliers interleaved every ~33 normal values → label = true
        // Then compute TP, FP, FN.

        const double Mean   = 25.0;
        const double Stddev =  2.0;
        const int    NNorm  = 970;
        const int    NOut   =  30;

        var det = new StreamingDetector(zThreshold: 3.0);
        var rng = new Random(99);

        // Warmup
        for (int i = 0; i < 200; i++)
            det.IsAnomaly("d1", "temp", NextGaussian(rng, Mean, Stddev));

        // Build labelled sequence: inject one outlier every 33 normal values
        var sequence = new List<(double Value, bool IsOutlier)>();
        for (int i = 0; i < NNorm; i++)
        {
            sequence.Add((NextGaussian(rng, Mean, Stddev), false));
            if (i % 33 == 32 && sequence.Count(x => x.IsOutlier) < NOut)
                sequence.Add((Mean + 5 * Stddev, true));   // +5σ outlier
        }
        // Ensure exactly NOut outliers
        while (sequence.Count(x => x.IsOutlier) < NOut)
            sequence.Add((Mean + 5 * Stddev, true));

        int tp = 0, fp = 0, fn = 0, tn = 0;
        foreach (var (val, isOutlier) in sequence)
        {
            bool detected = det.IsAnomaly("d1", "temp", val);
            if (isOutlier  &&  detected) tp++;
            if (!isOutlier &&  detected) fp++;
            if (isOutlier  && !detected) fn++;
            if (!isOutlier && !detected) tn++;
        }

        double precision = tp == 0 ? 0 : (double)tp / (tp + fp);
        double recall    = tp == 0 ? 0 : (double)tp / (tp + fn);
        double f1        = (precision + recall) == 0 ? 0
                           : 2 * precision * recall / (precision + recall);

        // Assertions
        recall.Should().BeGreaterThan(0.9,
            because: $"recall {recall:P1} too low (TP={tp}, FN={fn})");
        precision.Should().BeGreaterThan(0.8,
            because: $"precision {precision:P1} too low (TP={tp}, FP={fp})");
        fp.Should().Be(0,
            because: $"expected 0 false positives for 5σ outliers, got {fp}");

        // Output summary to test runner
        Console.WriteLine($"TP={tp} FP={fp} FN={fn} TN={tn} | " +
                          $"Precision={precision:P1} Recall={recall:P1} F1={f1:P1}");
    }

    // ── 8. Throughput and memory benchmark ────────────────────────────────
    [Fact]
    public void Throughput_1M_MessagesUnder3Seconds()
    {
        const int N = 1_000_000;
        var det = new StreamingDetector();
        var rng = new Random(42);

        // Pre-generate values to exclude allocation time from timing
        var values = new double[N];
        for (int i = 0; i < N; i++)
            values[i] = NextGaussian(rng, 25, 2);

        long memBefore = GC.GetTotalMemory(forceFullCollection: true);
        var sw = Stopwatch.StartNew();

        int anomalies = 0;
        for (int i = 0; i < N; i++)
            if (det.IsAnomaly("d1", "temp", values[i]))
                anomalies++;

        sw.Stop();
        long memAfter = GC.GetTotalMemory(forceFullCollection: false);

        double nsPerMsg  = (double)sw.Elapsed.TotalNanoseconds / N;
        long   memDeltaB = memAfter - memBefore;

        Console.WriteLine($"N={N:N0} | elapsed={sw.Elapsed.TotalMilliseconds:F1} ms | " +
                          $"ns/msg={nsPerMsg:F1} | mem_delta={memDeltaB / 1024.0:F1} KB | " +
                          $"anomalies={anomalies}");

        sw.Elapsed.TotalSeconds.Should().BeLessThan(3.0,
            because: $"1M messages must process in under 3s, got {sw.Elapsed.TotalSeconds:F2}s");
    }

    // ── 9. Multi-key throughput: 1 000 devices × 1 000 messages ──────────
    [Fact]
    public void Throughput_1000Devices_1000MsgsEach()
    {
        const int Devices = 1_000;
        const int MsgsPerDevice = 1_000;
        var det = new StreamingDetector();
        var rng = new Random(0);

        long memBefore = GC.GetTotalMemory(forceFullCollection: true);
        var sw = Stopwatch.StartNew();

        int anomalies = 0;
        for (int d = 0; d < Devices; d++)
        {
            string deviceId = $"dev-{d}";
            for (int m = 0; m < MsgsPerDevice; m++)
                if (det.IsAnomaly(deviceId, "temp", NextGaussian(rng, 25, 2)))
                    anomalies++;
        }

        sw.Stop();
        long memAfter   = GC.GetTotalMemory(forceFullCollection: false);
        int  totalMsgs  = Devices * MsgsPerDevice;
        double nsPerMsg = (double)sw.Elapsed.TotalNanoseconds / totalMsgs;
        long memDeltaKB = (memAfter - memBefore) / 1024;

        Console.WriteLine($"Devices={Devices} msgs={totalMsgs:N0} | " +
                          $"elapsed={sw.Elapsed.TotalMilliseconds:F1} ms | " +
                          $"ns/msg={nsPerMsg:F1} | mem_delta={memDeltaKB} KB | " +
                          $"anomalies={anomalies}");

        sw.Elapsed.TotalSeconds.Should().BeLessThan(2.0);
        memDeltaKB.Should().BeLessThan(10_000,
            because: $"1000 WelfordState objects must use < 10 MB, used {memDeltaKB} KB");
    }
}
