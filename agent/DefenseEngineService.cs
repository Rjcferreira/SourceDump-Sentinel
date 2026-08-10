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
        if(state.LastReceivedBytes>0){state.ReceivedMbps=Math.Max(0,(snapshot.ReceivedBytes-state.LastReceivedBytes)*8/seconds/1_000_000d);state.SentMbps=Math.Max(0,(snapshot.SentBytes-state.LastSentBytes)*8/seconds/1_000_000d);}
        state.LastReceivedBytes=snapshot.ReceivedBytes;state.LastSentBytes=snapshot.SentBytes;state.LastSampleAt=now;state.LastSensorAt=DateTimeOffset.UtcNow;
        state.ActiveConnections=snapshot.ActiveConnections;state.Interfaces=snapshot.Interfaces;state.Services=snapshot.Services;state.ExposedServices=snapshot.Services.Select(x=>(x.Protocol,x.Port)).Distinct().Count();
        var primary=snapshot.Interfaces.OrderByDescending(x=>x.ReceivedBytes).FirstOrDefault();if(primary is not null){state.InterfaceName=primary.Name;state.LocalAddress=primary.Addresses.FirstOrDefault(x=>IPAddress.TryParse(x,out var ip)&&ip.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork&&!IPAddress.IsLoopback(ip))??"Sem IPv4";foreach(var address in primary.Addresses)state.SafeAddresses.Add(address);}
        state.AddSample(new(now,Math.Round(state.ReceivedMbps,3),Math.Round(state.SentMbps,3),Math.Round(state.BlockedMbps,3),state.ActiveConnections));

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
}
