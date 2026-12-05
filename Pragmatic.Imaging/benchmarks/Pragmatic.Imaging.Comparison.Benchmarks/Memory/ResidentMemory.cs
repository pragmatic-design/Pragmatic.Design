using System.Diagnostics;
using System.Globalization;

namespace Pragmatic.Imaging.Comparison.Benchmarks.Memory;

/// <summary>
///     The process's resident memory as the operating system counts it, native and managed together: what a server holds,
///     which BenchmarkDotNet's managed <c>Allocated</c> column does not see.
/// </summary>
/// <remarks>
///     On Linux the peak is the kernel's high-water mark, <c>VmHWM</c> in <c>/proc/self/status</c>, and
///     <see cref="ResetPeak" /> sets it back to the current resident size by writing 5 to <c>/proc/self/clear_refs</c>,
///     so the peak covers the measure and not the setup before it. Elsewhere the peak is
///     <see cref="Process.PeakWorkingSet64" />, which cannot be reset: it covers the whole process, and
///     <see cref="PeakCoversTheMeasureOnly" /> says so.
/// </remarks>
public static class ResidentMemory
{
    public static bool PeakCoversTheMeasureOnly => OperatingSystem.IsLinux();

    public static long Current()
    {
        if (OperatingSystem.IsLinux())
            return Status("VmRSS:");
        using var process = Process.GetCurrentProcess();
        return process.WorkingSet64;
    }

    public static long Peak()
    {
        if (OperatingSystem.IsLinux())
            return Status("VmHWM:");
        using var process = Process.GetCurrentProcess();
        return process.PeakWorkingSet64;
    }

    public static void ResetPeak()
    {
        if (OperatingSystem.IsLinux())
            File.WriteAllText("/proc/self/clear_refs", "5");
    }

    // A line reads "VmHWM:     123456 kB".
    private static long Status(string field)
    {
        foreach (var line in File.ReadLines("/proc/self/status"))
        {
            if (!line.StartsWith(field, StringComparison.Ordinal))
                continue;
            var value = line[field.Length..].Trim();
            if (!value.EndsWith(" kB", StringComparison.Ordinal))
                throw new InvalidOperationException($"/proc/self/status: {line} is not in kB.");
            return long.Parse(value[..^3].Trim(), CultureInfo.InvariantCulture) * 1024;
        }

        throw new InvalidOperationException($"/proc/self/status has no {field} line.");
    }
}
