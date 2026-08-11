using System.Net;
using System.Security.Principal;
using Microsoft.Win32;

namespace SourceDump.Sentinel;

public sealed class DefenseEngineService(SentinelState state, ConfigStore config, FirewallManager firewall, ILogger<DefenseEngineService> log) : BackgroundService
{
    private bool _firstSnapshot = true;
    private int _rdpPort = 3389;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        state.IsAdministrator = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        state.FirewallReady = await firewall.IsReadyAsync(state, stoppingToken);
        foreach (var item in config.Current.AllowList) state.SafeAddresses.Add(item);
        try { using var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Terminal Server\WinStations\RDP-Tcp"); if(key?.GetValue("PortNumber") is int configured)_rdpPort=configured; } catch { }
        state.AddEvent(new(DateTimeOffset.UtcNow,"BAIXA","Defense Engine iniciado",state.HostName,state.FirewallBackend));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await ExpireBlocksAsync(stoppingToken); } catch (Exception error) { log.LogWarning(error,"Falha ao expirar bloqueios"); }
            await Task.Delay(1000, stoppingToken);
        }
    }

    public async Task IngestAsync(SensorSnapshot snapshot, CancellationToken ct)
    {
        var now=snapshot.At;var seconds=Math.Max(.05,(now-state.LastSampleAt).TotalSeconds);
        if(state.LastReceivedBytes>0){state.ReceivedMbps=Rate(snapshot.ReceivedBytes,state.LastReceivedBytes,seconds)*8/1_000_000d;state.SentMbps=Rate(snapshot.SentBytes,state.LastSentBytes,seconds)*8/1_000_000d;}
        if(state.LastReceivedPackets>0){state.ReceivedPps=Rate(snapshot.ReceivedPackets,state.LastReceivedPackets,seconds);state.SentPps=Rate(snapshot.SentPackets,state.LastSentPackets,seconds);}
        if(snapshot.ReceivedBytes>0||snapshot.SentBytes>0)state.MetricMode="mbps";
        else if(snapshot.ReceivedPackets>0||snapshot.SentPackets>0)state.MetricMode="pps";
        state.LastReceivedBytes=snapshot.ReceivedBytes;state.LastSentBytes=snapshot.SentBytes;state.LastSampleAt=now;state.LastSensorAt=DateTimeOffset.UtcNow;
        state.LastReceivedPackets=snapshot.ReceivedPackets;state.LastSentPackets=snapshot.SentPackets;
        state.ActiveConnections=snapshot.ActiveConnections;state.Interfaces=snapshot.Interfaces;state.Services=snapshot.Services;state.ExposedServices=snapshot.Services.Select(x=>(x.Protocol,x.Port)).Distinct().Count();
        var primary=snapshot.Interfaces.OrderByDescending(x=>x.ReceivedBytes>0?x.ReceivedBytes:x.ReceivedPackets).FirstOrDefault();if(primary is not null){state.InterfaceName=primary.Name;state.LocalAddress=primary.Addresses.FirstOrDefault(x=>IPAddress.TryParse(x,out var ip)&&ip.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork&&!IPAddress.IsLoopback(ip))??"Sem IPv4";foreach(var address in primary.Addresses)state.SafeAddresses.Add(address);}
        state.AddSample(new(now,Math.Round(state.ReceivedMbps,3),Math.Round(state.SentMbps,3),Math.Round(state.BlockedMbps,3),state.ActiveConnections,
            Math.Round(state.ReceivedPps,1),Math.Round(state.SentPps,1),state.MetricMode));

        foreach(var connection in snapshot.NewConnections)
        {
            var address=connection.RemoteAddress;
            if(_firstSnapshot&&config.Current.ProtectRemoteSession&&connection.LocalPort==_rdpPort){state.SafeAddresses.Add(address);state.AddEvent(new(now,"BAIXA","Sessão remota protegida",address,$"allowlist automática / TCP {_rdpPort}"));continue;}
            if(state.SafeAddresses.Contains(address))continue;
            var window=state.Sources.GetOrAdd(address,_=>new());bool spike,scan;
            lock(window){window.LastSeen=now;if((now-window.Started).TotalSeconds>=1){window.Started=now;window.Connections=0;}if((now-window.PortWindowStarted).TotalSeconds>=10){window.PortWindowStarted=now;window.LocalPorts.Clear();}window.Connections++;window.LocalPorts.Add(connection.LocalPort);spike=config.Current.EnableConnectionSpikeProtection&&window.Connections>=config.Current.ConnectionsPerSecond;scan=config.Current.EnablePortScanProtection&&window.LocalPorts.Count>=config.Current.DistinctPortsPerWindow;}
            if(state.ProtectionActive&&config.Current.AutoBlock&&(spike||scan))await firewall.BlockAsync(address,config.Current.BanMinutes,scan?"Varrimento de portas":"Pico de ligações",state,ct);
        }
        _firstSnapshot=false;
        foreach(var stale in state.Sources.Where(x=>now-x.Value.LastSeen>TimeSpan.FromHours(1)).Select(x=>x.Key).ToArray())state.Sources.TryRemove(stale,out _);
    }

    private async Task ExpireBlocksAsync(CancellationToken ct)
    { foreach(var pair in state.Blocked.Where(x=>x.Value.ExpiresAt<=DateTimeOffset.UtcNow).ToArray())if(state.Blocked.TryRemove(pair.Key,out var item)){await firewall.RemoveAsync(item,ct);state.AddEvent(new(DateTimeOffset.UtcNow,"BAIXA","Bloqueio expirado",item.Address,"acesso restaurado"));} }

    private static double Rate(long current,long previous,double seconds) => current>=previous ? Math.Max(0,(current-previous)/seconds) : 0;
}
