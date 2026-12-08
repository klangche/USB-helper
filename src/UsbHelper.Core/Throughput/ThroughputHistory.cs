using UsbHelper.Core.Detection;

namespace UsbHelper.Core.Throughput;

/// <summary>A source's cumulative counters as its system reports them: bytes read and written, operations done.</summary>
public readonly record struct ThroughputCounters(long BytesRead, long BytesWritten, long Operations);

/// <summary>The rates over one second of the grid, ending at <see cref="Second"/> (whole seconds, UTC).</summary>
public readonly record struct ThroughputRate(long Second, double ReadPerSecond, double WrittenPerSecond, double OperationsPerSecond);

/// <summary>
/// Live throughput of USB devices (#584), the same model on every system: each backend records the cumulative counters
/// of a device's disks or network adapters under its USB node id, and this turns them into rates per second on a fixed
/// one-second grid, kept for <see cref="Window"/>. A fact for the reader: it never changes a count or a rating. Nothing
/// samples by itself: the caller records only while a view shows it.
/// </summary>
public sealed class ThroughputHistory(TimeProvider time)
{
    /// <summary>How long rates are kept.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(60);

    private readonly Dictionary<string, (ThroughputCounters Counters, long Second)> last = [];
    private readonly Dictionary<string, Queue<ThroughputRate>> rates = [];

    /// <summary>
    /// Records a node's counters now. The first reading, and one after a counter went down (the device was reset or a
    /// counter wrapped), only sets the baseline: no rate is guessed. A second reading in the same grid second is ignored.
    /// </summary>
    public void Record(string nodeId, ThroughputCounters counters)
    {
        var second = time.GetUtcNow().ToUnixTimeSeconds();
        if (last.TryGetValue(nodeId, out var before))
        {
            if (second <= before.Second)
            {
                return;
            }
            var went = counters with
            {
                BytesRead = counters.BytesRead - before.Counters.BytesRead,
                BytesWritten = counters.BytesWritten - before.Counters.BytesWritten,
                Operations = counters.Operations - before.Counters.Operations,
            };
            if (went.BytesRead >= 0 && went.BytesWritten >= 0 && went.Operations >= 0)
            {
                double seconds = second - before.Second;
                var kept = rates.TryGetValue(nodeId, out var queue) ? queue : rates[nodeId] = new Queue<ThroughputRate>();
                kept.Enqueue(new ThroughputRate(second, went.BytesRead / seconds, went.BytesWritten / seconds, went.Operations / seconds));
            }
        }
        last[nodeId] = (counters, second);
        Trim(second);
    }

    /// <summary>Forgets a node that left: its rates are gone at once.</summary>
    public void Remove(string nodeId)
    {
        last.Remove(nodeId);
        rates.Remove(nodeId);
    }

    /// <summary>A node's rates within the window, oldest first; empty when it has none.</summary>
    public IReadOnlyList<ThroughputRate> Rates(string nodeId)
    {
        Trim(time.GetUtcNow().ToUnixTimeSeconds());
        return rates.TryGetValue(nodeId, out var queue) ? [.. queue] : [];
    }

    /// <summary>
    /// The sum of every node with rates in a hub's subtree, per grid second (#584): what a hub or dock carries. Empty when
    /// none below it has rates.
    /// </summary>
    public IReadOnlyList<ThroughputRate> HubSum(UsbNode hub) =>
        [.. Below(hub).SelectMany(node => Rates(node.Id))
            .GroupBy(rate => rate.Second)
            .OrderBy(group => group.Key)
            .Select(group => new ThroughputRate(group.Key, group.Sum(rate => rate.ReadPerSecond),
                group.Sum(rate => rate.WrittenPerSecond), group.Sum(rate => rate.OperationsPerSecond)))];

    private static IEnumerable<UsbNode> Below(UsbNode node) => node.Children.SelectMany(child => Below(child).Prepend(child));

    private void Trim(long now)
    {
        var oldest = now - (long)Window.TotalSeconds;
        foreach (var queue in rates.Values)
        {
            while (queue.Count > 0 && queue.Peek().Second <= oldest)
            {
                queue.Dequeue();
            }
        }
    }

    /// <summary>
    /// The most a device's link can carry, in bytes per second, from its link speed (#584); null when unknown. 10 Gbps or
    /// more is 10 Gbps with <c>AtLeast</c>: the system does not tell 10 from 20 (owner rule, <see cref="UsbLinkSpeed"/>).
    /// </summary>
    public static (double BytesPerSecond, bool AtLeast)? LinkMaximum(UsbLinkSpeed? speed) => speed switch
    {
        UsbLinkSpeed.Low => (1.5e6 / 8, false),
        UsbLinkSpeed.Full => (12e6 / 8, false),
        UsbLinkSpeed.High => (480e6 / 8, false),
        UsbLinkSpeed.Super => (5e9 / 8, false),
        UsbLinkSpeed.SuperPlus => (10e9 / 8, true),
        _ => null,
    };
}
