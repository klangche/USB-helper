using UsbHelper.Core.Detection;

namespace UsbHelper.Core.Throughput;

/// <summary>
/// A source's cumulative counters as its system reports them. A disk: bytes read, bytes written, read and write
/// operations. A network adapter: bytes received (read), bytes sent (written), packets received and sent (operations).
/// Every backend maps them the same way (owner rule: identical on Windows and macOS).
/// </summary>
public readonly record struct ThroughputCounters(long BytesRead, long BytesWritten, long Operations);

/// <summary>The rates over one second of the grid, ending at <see cref="Second"/> (whole seconds, UTC).</summary>
public readonly record struct ThroughputRate(long Second, double ReadPerSecond, double WrittenPerSecond, double OperationsPerSecond);

/// <summary>
/// Live throughput of USB devices (#584), the same model on every system: each backend records the cumulative counters
/// of a device's disks or network adapters under its USB node id, and this turns them into rates per second on a fixed
/// one-second grid, kept for <see cref="Window"/>. A fact for the reader: it never changes a count or a rating. Nothing
/// samples by itself: the caller records only while a view shows it. Not thread-safe: record and read on one thread
/// (the UI thread); a backend reading counters elsewhere hands them over.
/// </summary>
public sealed class ThroughputHistory(TimeProvider time)
{
    /// <summary>How long rates are kept.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(60);

    /// <summary>Readings closer than this are too short to measure: the later one waits for the next.</summary>
    public static readonly TimeSpan ShortestStep = TimeSpan.FromSeconds(0.5);

    /// <summary>
    /// A longer gap (the view was closed, the computer slept) is not averaged into a rate: the reading after it is a new
    /// baseline.
    /// </summary>
    public static readonly TimeSpan LongestStep = TimeSpan.FromSeconds(5);

    // By source (one disk or adapter, #585): a node can have several, and one that is missed for a moment must not make
    // the node's sum jump.
    private readonly Dictionary<string, (ThroughputCounters Counters, DateTimeOffset At, long Second)> last = [];
    private readonly Dictionary<string, Queue<ThroughputRate>> rates = [];
    private readonly Dictionary<string, string> nodeOf = [];

    /// <summary>
    /// Records a node's counters now. The rate is the change over the exact time since the baseline, written into every
    /// grid second since the last one written, so each measured node has one rate per second and hub sums line up. The
    /// first reading, one after a counter went down (a reset or wrap) and one after a gap longer than
    /// <see cref="LongestStep"/> only set the baseline: no rate is guessed. A reading sooner than
    /// <see cref="ShortestStep"/>, or still in the last second written, is skipped and the baseline kept.
    /// </summary>
    public void Record(string nodeId, ThroughputCounters counters) => Record(nodeId, nodeId, counters);

    /// <summary>
    /// Records one source's counters (a disk or a network adapter, by an id the backend keeps stable) for the node it
    /// belongs to (#585). A node's rates are the sum of its sources. See <see cref="Record(string, ThroughputCounters)"/>.
    /// </summary>
    public void Record(string sourceId, string nodeId, ThroughputCounters counters)
    {
        nodeOf[sourceId] = nodeId;
        var now = time.GetUtcNow();
        var second = now.ToUnixTimeSeconds();
        if (!last.TryGetValue(sourceId, out var before))
        {
            last[sourceId] = (counters, now, second);
            return;
        }
        var elapsed = now - before.At;
        if (elapsed < ShortestStep || (second <= before.Second && elapsed <= LongestStep))
        {
            return;
        }
        var read = counters.BytesRead - before.Counters.BytesRead;
        var written = counters.BytesWritten - before.Counters.BytesWritten;
        var operations = counters.Operations - before.Counters.Operations;
        if (elapsed <= LongestStep && read >= 0 && written >= 0 && operations >= 0)
        {
            var seconds = elapsed.TotalSeconds;
            var kept = rates.TryGetValue(sourceId, out var queue) ? queue : rates[sourceId] = new Queue<ThroughputRate>();
            for (var each = before.Second + 1; each <= second; each++)
            {
                kept.Enqueue(new ThroughputRate(each, read / seconds, written / seconds, operations / seconds));
            }
        }
        last[sourceId] = (counters, now, second);
        Trim(second);
    }

    /// <summary>Forgets a node that left, with all its sources: its rates are gone at once.</summary>
    public void Remove(string nodeId)
    {
        foreach (var source in nodeOf.Where(each => each.Value == nodeId).Select(each => each.Key).ToList())
        {
            last.Remove(source);
            rates.Remove(source);
            nodeOf.Remove(source);
        }
    }

    /// <summary>A node's rates within the window (the sum of its sources), oldest first; empty when it has none.</summary>
    public IReadOnlyList<ThroughputRate> Rates(string nodeId) => Sum([nodeId]);

    /// <summary>
    /// The sum of every node with rates in a hub's subtree, per grid second (#584): what a hub or dock carries. Pass the
    /// hub as the tree shows it, with a USB 3 hub's two halves merged (<see cref="Topology.PortTree"/>), so both halves
    /// count. Seconds that not every measured node has reached yet are left out. Empty when none below it has rates.
    /// </summary>
    public IReadOnlyList<ThroughputRate> HubSum(UsbNode hub) => Sum([.. Below(hub).Select(node => node.Id)]);

    // The rates of every source of these nodes, per grid second.
    private List<ThroughputRate> Sum(HashSet<string> nodeIds)
    {
        Trim(time.GetUtcNow().ToUnixTimeSeconds());
        var now = time.GetUtcNow();
        var sources = nodeOf.Where(each => nodeIds.Contains(each.Value) && rates.TryGetValue(each.Key, out var queue) && queue.Count > 0)
            .Select(each => (Queue: rates[each.Key], Live: now - last[each.Key].At <= LongestStep)).ToList();
        var measured = sources.Select(source => source.Queue).ToList();
        if (measured.Count == 0)
        {
            return [];
        }
        // The newest seconds that not every live source has reached yet would show a part as a dip: they wait. A source
        // that stopped reporting (gone, or failing to read) cannot catch up and does not hold the others back.
        var live = sources.Where(source => source.Live).ToList();
        var complete = live.Count > 0 ? live.Min(source => source.Queue.Last().Second) : measured.Max(queue => queue.Last().Second);
        return [.. measured.SelectMany(queue => queue).Where(rate => rate.Second <= complete)
            .GroupBy(rate => rate.Second)
            .OrderBy(group => group.Key)
            .Select(group => new ThroughputRate(group.Key, group.Sum(rate => rate.ReadPerSecond),
                group.Sum(rate => rate.WrittenPerSecond), group.Sum(rate => rate.OperationsPerSecond)))];
    }

    private static IEnumerable<UsbNode> Below(UsbNode node) => node.Children.SelectMany(child => Below(child).Prepend(child));

    private void Trim(long now)
    {
        var oldest = now - (long)Window.TotalSeconds;
        // A source not read for the whole window is gone: it is forgotten, so nothing builds up.
        foreach (var source in last.Where(each => each.Value.Second <= oldest).Select(each => each.Key).ToList())
        {
            last.Remove(source);
            rates.Remove(source);
            nodeOf.Remove(source);
        }
        foreach (var queue in rates.Values)
        {
            while (queue.Count > 0 && queue.Peek().Second <= oldest)
            {
                queue.Dequeue();
            }
        }
    }

    /// <summary>
    /// A device link's signalling rate in bytes per second, from its link speed (#584), for a line on the chart; null when
    /// unknown. It is the raw rate, not what data can reach: line coding and protocol take a share. 10 Gbps or more is 10
    /// Gbps with <c>AtLeast</c>: the system does not tell 10 from 20 (owner rule, <see cref="UsbLinkSpeed"/>).
    /// </summary>
    public static (double BytesPerSecond, bool AtLeast)? SignallingRate(UsbLinkSpeed? speed) => speed switch
    {
        UsbLinkSpeed.Low => (1.5e6 / 8, false),
        UsbLinkSpeed.Full => (12e6 / 8, false),
        UsbLinkSpeed.High => (480e6 / 8, false),
        UsbLinkSpeed.Super => (5e9 / 8, false),
        UsbLinkSpeed.SuperPlus => (10e9 / 8, true),
        _ => null,
    };
}
