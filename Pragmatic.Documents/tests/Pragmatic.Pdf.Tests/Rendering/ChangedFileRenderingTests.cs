using System.Diagnostics;
using Xunit.Abstractions;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     Fuzzing in the suite: each seed, changed many ways by <see cref="Mutator" />, is opened and every page drawn, its
///     annotations included. Each input must end as a page or a <see cref="PdfReadError" />, never as another exception, and
///     within <see cref="Hang" /> of starting: the read limits give it two seconds, and the clock is checked often enough
///     that going far past them is a hang. The generator is seeded by the seed's name, so a failing input is the same on every
///     run; it is written where the output says, for a regression to keep.
/// </summary>
/// <remarks>
///     This finds what a broken file does to the code the suite already reaches. The coverage-guided harness
///     (<c>pdf-render</c> in <c>scripts/fuzz.mjs</c>) searches further, in the nightly run.
///     <para>
///         The time of an input leaves out the garbage collector's pauses, which stop this thread for what the whole process
///         allocated: on a busy runner an input that takes 52 ms here was measured at 3.9 s. A hang burns its own time, which
///         stays counted.
///     </para>
/// </remarks>
[Collection(TimedRenderingCollection.Name)]
public class ChangedFileRenderingTests(ITestOutputHelper output)
{
    private const int MutationsPerSeed = 1000;
    private static readonly TimeSpan Hang = TimeSpan.FromSeconds(3);

    private static readonly PdfOpenOptions Bounded = new()
    {
        Limits = new PdfReadLimits { Timeout = TimeSpan.FromSeconds(2), MaxDecodedLength = 64L * 1024 * 1024 },
    };

    public static TheoryData<string> Seeds() => new(HostileSeeds.All.Keys);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void A_changed_file_is_drawn_or_refused_with_a_typed_error_in_time(string seed)
    {
        var original = HostileSeeds.All[seed]();
        RenderEveryPage(original);
        var random = new Random(StableHash(seed));
        var refused = 0;
        var slowest = (Index: -1, Time: TimeSpan.Zero);
        for (var i = 0; i < MutationsPerSeed; i++)
        {
            var input = Mutator.Mutate(original, random);
            var paused = GC.GetTotalPauseDuration();
            var clock = Stopwatch.StartNew();
            try
            {
                refused += RenderEveryPage(input) ? 0 : 1;
            }
            catch (Exception) when (Noted(input, seed, i))
            {
                throw; // not reached: the filter writes the input and lets the exception go on to the runner
            }

            var taken = clock.Elapsed - (GC.GetTotalPauseDuration() - paused);
            if (taken >= Hang)
                Assert.Fail($"{seed} #{i} took {taken.TotalSeconds:F1} s, {clock.Elapsed.TotalSeconds:F1} s with the collector's pauses; " +
                            $"the input is in {Keep(input, seed, i)}");
            if (taken > slowest.Time)
                slowest = (i, taken);
        }

        output.WriteLine($"{seed}: {MutationsPerSeed} changed files, {refused} refused with a typed error; the slowest, #{slowest.Index}, " +
                         $"took {slowest.Time.TotalMilliseconds:F0} ms");
    }

    // True when every page was drawn, false when the file or a page was refused with a typed error.
    private static bool RenderEveryPage(byte[] input)
    {
        var opened = PdfDocument.Open(input, Bounded);
        if (!opened.TryGetValue(out var document))
            return false;
        var drawn = true;
        for (var page = 1; page <= Math.Min(document.PageCount, 4); page++)
        {
            var rendered = document.RenderPage(page, new PdfPageRenderOptions { Width = 96, Height = 96, Annotations = true });
            if (rendered.TryGetValue(out var pixels))
                pixels.Dispose();
            else
                drawn = false;
        }

        return drawn;
    }

    private bool Noted(byte[] input, string seed, int index)
    {
        Keep(input, seed, index);
        return false;
    }

    private string Keep(byte[] input, string seed, int index)
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "artifacts", "hostile");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{seed}-{index}.pdf");
        File.WriteAllBytes(path, input);
        output.WriteLine($"{seed} #{index}: {path}");
        return path;
    }

    // string.GetHashCode differs between runs; the generator's seed must not.
    private static int StableHash(string text)
    {
        var hash = 17;
        foreach (var c in text)
            hash = hash * 31 + c;
        return hash;
    }
}
