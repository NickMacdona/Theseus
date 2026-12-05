using System.Diagnostics;

namespace Theseus.Tests.Performance;

/// <summary>
/// Runs a measure a few times after a warm-up and keeps every sample, and what it allocated. For a budget, each run is
/// paired with a run of the calibration just before it and the median ratio kept: whatever else the machine is doing
/// slows both halves of a pair alike, so the ratio moves when the code does and little otherwise.
/// </summary>
internal sealed class Timing
{
    private static readonly TimeSpan WarmUp = TimeSpan.FromMilliseconds(500);
    private static readonly ThreadCycles Cycles = new();

    private readonly List<double> _milliseconds;

    private Timing(List<double> milliseconds, double units, long allocated)
    {
        _milliseconds = milliseconds;
        _milliseconds.Sort();
        Units = units;
        AllocatedBytes = allocated;
    }

    /// <summary>The fastest run, in milliseconds.</summary>
    public double Fastest => _milliseconds[0];

    /// <summary>The median of each run's CPU cycles over its calibration's, or zero when timed alone.</summary>
    public double Units { get; }

    /// <summary>The fewest bytes one run allocated: unlike time, the same on any machine for the same code and data.</summary>
    public long AllocatedBytes { get; }

    /// <summary>The run below which the given share of runs fell, in milliseconds.</summary>
    public double Percentile(double share) =>
        _milliseconds[Math.Min(_milliseconds.Count - 1, (int)Math.Ceiling(share * _milliseconds.Count) - 1)];

    /// <summary>Every run, fastest first.</summary>
    public IReadOnlyList<double> Samples => _milliseconds;

    /// <summary>Times a measure alone, after a warm-up.</summary>
    public static Timing Of(Measure measure, int runs) => Against(measure, null, runs);

    /// <summary>
    /// Times a measure after an untimed warm-up of at least two runs and half a second, long enough for the JIT to
    /// replace its first, unoptimised code, which otherwise made the first measures of a run look several times slower.
    /// With a calibration, each run follows the fastest of three calibration runs.
    /// </summary>
    public static Timing Against(Measure measure, Measure? calibration, int runs)
    {
        Warm(measure);

        if (calibration is not null)
        {
            Warm(calibration);
        }

        List<double> samples = [];
        List<double> ratios = [];
        long allocated = long.MaxValue;

        for (int run = 0; run < runs; run++)
        {
            double unit = calibration is null ? 0 : Enumerable.Range(0, 3).Min(each => CyclesOf(calibration));
            double took = Once(measure, out long bytes, out long cycles);

            samples.Add(took);
            allocated = Math.Min(allocated, bytes);

            if (unit > 0)
            {
                ratios.Add(cycles / unit);
            }
        }

        ratios.Sort();

        return new Timing(samples, ratios.Count == 0 ? 0 : ratios[ratios.Count / 2], allocated);
    }

    /// <summary>Samples already taken, such as each poller's answers.</summary>
    public static Timing From(IEnumerable<double> milliseconds) => new([.. milliseconds], 0, 0);

    // A run pays only for its own garbage: in the full suite, five thousand tests before it left a heap that doubled the
    // first measures' times against the same measures run alone.
    private static void Settle()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    private static void Warm(Measure measure)
    {
        long warming = Stopwatch.GetTimestamp();

        for (int warm = 0; warm < 2 || Stopwatch.GetElapsedTime(warming) < WarmUp; warm++)
        {
            measure.Before?.Invoke();
            measure.Run();
        }
    }

    private static double CyclesOf(Measure measure)
    {
        measure.Before?.Invoke();
        Settle();

        long start = Cycles.Now();
        measure.Run();

        return Cycles.Now() - start;
    }

    private static double Once(Measure measure, out long allocated, out long cycles)
    {
        measure.Before?.Invoke();
        Settle();

        long before = GC.GetTotalAllocatedBytes(precise: false);
        long startCycles = Cycles.Now();
        long start = Stopwatch.GetTimestamp();
        measure.Run();
        double took = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        cycles = Cycles.Now() - startCycles;
        allocated = GC.GetTotalAllocatedBytes(precise: false) - before;

        return took;
    }
}
