using System.Diagnostics.Tracing;

namespace Pragmatic.Documents.Benchmarks;

/// <summary>
///     Counts the bytes rented from the shared array pool and not yet returned, and the most there were since
///     <see cref="Reset" />: memory an operation holds that no allocation counter sees once the pool has the arrays.
/// </summary>
internal sealed class ArrayPoolRentals : EventListener
{
    private long _live;
    private long _peak;

    public long Peak => Interlocked.Read(ref _peak);

    public void Reset()
    {
        Interlocked.Exchange(ref _live, 0);
        Interlocked.Exchange(ref _peak, 0);
    }

    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == "System.Buffers.ArrayPoolEventSource")
            EnableEvents(source, EventLevel.Verbose);
    }

    protected override void OnEventWritten(EventWrittenEventArgs data)
    {
        // Both events carry the buffer's size as their second field, "bufferSize".
        var rented = data.EventName == "BufferRented";
        if (!(rented || data.EventName == "BufferReturned") || data.Payload is not { Count: > 1 } payload)
            return;
        var size = Convert.ToInt64(payload[1], System.Globalization.CultureInfo.InvariantCulture);
        var live = Interlocked.Add(ref _live, rented ? size : -size);
        var peak = Interlocked.Read(ref _peak);
        while (live > peak)
        {
            var seen = Interlocked.CompareExchange(ref _peak, live, peak);
            if (seen == peak)
                break;
            peak = seen;
        }
    }
}
