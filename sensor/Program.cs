using System.Net;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using SourceDump.Sentinel;
using SourceDump.Sentinel.Sensor;

if (args.Contains("--probe-counters", StringComparer.OrdinalIgnoreCase))
{
    foreach (var nic in NetworkInterface.GetAllNetworkInterfaces().Where(x => x.NetworkInterfaceType is not NetworkInterfaceType.Loopback))
    {
        var counters = WindowsInterfaceStatistics.Read(nic);
        Console.WriteLine($"{nic.Name} | {nic.OperationalStatus} | RX {counters.ReceivedBytes} bytes / {counters.ReceivedPackets} packets | TX {counters.SentBytes} bytes / {counters.SentPackets} packets");
    }
    return;
}

try { ProjectIdentity.EnsureOfficialInstallation(); }
catch (Exception error) { Console.Error.WriteLine(error.Message); return; }

using var singleInstance = new Mutex(true, @"Global\SourceDumpSentinel.Sensor", out var ownsMutex);
if (!ownsMutex) return;

IpcCredentials credentials;
try { credentials = IpcCredentials.Load(); }
catch (Exception error) { Console.Error.WriteLine(error.Message); return; }

using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{credentials.InternalPort}"), Timeout = TimeSpan.FromSeconds(2) };
http.DefaultRequestHeaders.Add("X-Sentinel-Sensor", credentials.SensorToken);
var seen = new HashSet<string>(StringComparer.Ordinal);
using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };

while (!stop.IsCancellationRequested)
{
    try
    {
        var props = IPGlobalProperties.GetIPGlobalProperties();
        var nics = NetworkInterface.GetAllNetworkInterfaces().Where(x => x.OperationalStatus == OperationalStatus.Up && x.NetworkInterfaceType is not NetworkInterfaceType.Loopback).ToArray();
        var tcp = props.GetActiveTcpConnections();
        var active = tcp.Where(x => x.State is TcpState.Established or TcpState.SynReceived).ToArray();
        var current = new HashSet<string>(StringComparer.Ordinal);
        var fresh = new List<ObservedConnection>();
        foreach (var connection in active.Where(x => !IPAddress.IsLoopback(x.RemoteEndPoint.Address)))
        {
            var key = $"{connection.LocalEndPoint}|{connection.RemoteEndPoint}";
            current.Add(key);
            if (!seen.Contains(key)) fresh.Add(new(key, connection.RemoteEndPoint.Address.ToString(), connection.RemoteEndPoint.Port, connection.LocalEndPoint.Port, connection.State.ToString()));
        }
        seen.RemoveWhere(x => !current.Contains(x)); foreach (var key in current) seen.Add(key);
        var interfaces = nics.Select(n =>
        {
            var counters = WindowsInterfaceStatistics.Read(n);
            return new ObservedInterface(n.Id, n.Name, n.Description, n.OperationalStatus.ToString(), n.NetworkInterfaceType.ToString(),
                Math.Round(n.Speed / 1_000_000d, 1), n.GetIPProperties().UnicastAddresses.Select(a => a.Address.ToString()).ToArray(),
                counters.ReceivedBytes, counters.SentBytes, counters.ReceivedPackets, counters.SentPackets);
        }).ToArray();
        var services = props.GetActiveTcpListeners().Select(x => new ObservedService("TCP", x.Address.ToString(), x.Port))
            .Concat(props.GetActiveUdpListeners().Select(x => new ObservedService("UDP", x.Address.ToString(), x.Port))).Distinct().ToArray();
        var snapshot = new SensorSnapshot(DateTimeOffset.UtcNow, interfaces.Sum(x => x.ReceivedBytes), interfaces.Sum(x => x.SentBytes), active.Length,
            fresh.ToArray(), interfaces, services, interfaces.Sum(x => x.ReceivedPackets), interfaces.Sum(x => x.SentPackets));
        using var response = await http.PostAsJsonAsync("/internal/snapshot", snapshot, stop.Token);
        response.EnsureSuccessStatusCode();
    }
    catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
    catch { }
    try { await Task.Delay(250, stop.Token); } catch (OperationCanceledException) { break; }
}
