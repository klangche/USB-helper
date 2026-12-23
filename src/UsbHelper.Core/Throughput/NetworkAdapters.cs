using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace UsbHelper.Core.Throughput;

/// <summary>A network adapter that is up, as the system lists it.</summary>
/// <param name="LinkBitsPerSecond">The speed the system reports for the link; 0 when it does not say.</param>
public sealed record NetworkAdapterInfo(string Id, string Name, long LinkBitsPerSecond)
{
    public override string ToString() => Name;
}

/// <summary>
/// The system's own numbers for a network adapter: what it received and sent, and the answer time of its gateway. Read-only:
/// no packets are captured or listened to; the ping is one small echo a second to the adapter's own gateway.
/// </summary>
public static class NetworkAdapters
{
    /// <summary>The adapters that are up and carry traffic, not loopback or tunnels.</summary>
    public static IReadOnlyList<NetworkAdapterInfo> List()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up
                    && adapter.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
                .Select(adapter => new NetworkAdapterInfo(adapter.Id, adapter.Name, adapter.Speed))
                .ToList();
        }
        catch (Exception)
        {
            return [];
        }
    }

    /// <summary>Bytes received and sent so far; null when the adapter is gone or cannot be read.</summary>
    public static (long Received, long Sent)? Counters(string id)
    {
        try
        {
            var adapter = Find(id);
            if (adapter == null)
            {
                return null;
            }
            var stats = adapter.GetIPStatistics();
            return (stats.BytesReceived, stats.BytesSent);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Milliseconds a small echo to the adapter's IPv4 gateway took; null when there is no gateway or no answer.</summary>
    public static async Task<double?> PingAsync(string id)
    {
        try
        {
            var gateway = Find(id)?.GetIPProperties().GatewayAddresses
                .Select(address => address.Address)
                .FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork && !address.Equals(IPAddress.Any));
            if (gateway == null)
            {
                return null;
            }
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(gateway, 1000).ConfigureAwait(false);
            return reply.Status == IPStatus.Success ? reply.RoundtripTime : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static NetworkInterface? Find(string id) =>
        NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(adapter => adapter.Id == id);
}
