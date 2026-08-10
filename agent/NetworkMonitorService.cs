using System.Net;
using System.Net.NetworkInformation;
using System.Security.Principal;
using Microsoft.Win32;

namespace SourceDump.Sentinel;

public sealed class NetworkMonitorService(SentinelState state, ConfigStore config, FirewallManager firewall, ILogger<NetworkMonitorService> log) : BackgroundService
{
    private readonly HashSet<string> _seenConnections = new(StringComparer.Ordinal);
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        state.IsAdministrator = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        state.FirewallReady = await firewall.IsReadyAsync(state, stoppingToken);
        DetectHost(); ProtectManagementSession(); state.AddEvent(new(DateTimeOffset.UtcNow,"BAIXA","Agente iniciado",state.HostName,"Aprendizagem segura"));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await SampleAsync(stoppingToken); await ExpireBlocksAsync(stoppingToken); } catch (Exception e) { log.LogWarning(e,"Falha de amostragem"); }
            await Task.Delay(250, stoppingToken);
        }
    }
    private void DetectHost()
    {
        var nic=NetworkInterface.GetAllNetworkInterfaces().Where(x=>x.OperationalStatus==OperationalStatus.Up&&x.NetworkInterfaceType is not NetworkInterfaceType.Loopback).OrderByDescending(x=>x.GetIPStatistics().BytesReceived).FirstOrDefault();
        if(nic is null)return; state.InterfaceName=nic.Name; var ip=nic.GetIPProperties().UnicastAddresses.Select(x=>x.Address).FirstOrDefault(x=>x.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork&&!IPAddress.IsLoopback(x)); state.LocalAddress=ip?.ToString()??"Sem IPv4";
        foreach(var local in nic.GetIPProperties().UnicastAddresses) state.SafeAddresses.Add(local.Address.ToString()); foreach(var item in config.Current.AllowList) state.SafeAddresses.Add(item);
    }
    private void ProtectManagementSession()
    {
        if(!config.Current.ProtectRemoteSession)return;
        var rdpPort=3389;
        try { using var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Terminal Server\WinStations\RDP-Tcp"); if(key?.GetValue("PortNumber") is int configured) rdpPort=configured; } catch { }
        foreach(var c in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections().Where(x=>x.State==TcpState.Established&&x.LocalEndPoint.Port==rdpPort)) { state.SafeAddresses.Add(c.RemoteEndPoint.Address.ToString()); state.AddEvent(new(DateTimeOffset.UtcNow,"BAIXA","Sessão remota protegida",c.RemoteEndPoint.Address.ToString(),$"allowlist automática / TCP {rdpPort}")); }
    }
    private async Task SampleAsync(CancellationToken ct)
    {
        var now=DateTimeOffset.UtcNow; var nics=NetworkInterface.GetAllNetworkInterfaces().Where(x=>x.OperationalStatus==OperationalStatus.Up&&x.NetworkInterfaceType is not NetworkInterfaceType.Loopback).ToArray();
        long rx=nics.Sum(x=>x.GetIPStatistics().BytesReceived), tx=nics.Sum(x=>x.GetIPStatistics().BytesSent); var seconds=Math.Max(.2,(now-state.LastSampleAt).TotalSeconds);
        if(state.LastReceivedBytes>0){state.ReceivedMbps=Math.Max(0,(rx-state.LastReceivedBytes)*8/seconds/1_000_000d);state.SentMbps=Math.Max(0,(tx-state.LastSentBytes)*8/seconds/1_000_000d);} state.LastReceivedBytes=rx;state.LastSentBytes=tx;state.LastSampleAt=now;
        var tcp=IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections(); state.ActiveConnections=tcp.Count(x=>x.State is TcpState.Established or TcpState.SynReceived); state.ExposedServices=IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(x=>x.Port).Concat(IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Select(x=>x.Port)).Distinct().Count();
        state.AddSample(new(now,Math.Round(state.ReceivedMbps,3),Math.Round(state.SentMbps,3),Math.Round(state.BlockedMbps,3),state.ActiveConnections));
        var currentConnections=new HashSet<string>(StringComparer.Ordinal);
        foreach(var c in tcp.Where(x=>!IPAddress.IsLoopback(x.RemoteEndPoint.Address)&&x.State is TcpState.Established or TcpState.SynReceived))
        {
            var key=$"{c.LocalEndPoint}|{c.RemoteEndPoint}"; currentConnections.Add(key);
            if(_seenConnections.Contains(key))continue;
            var addr=c.RemoteEndPoint.Address.ToString(); if(state.SafeAddresses.Contains(addr))continue; var win=state.Sources.GetOrAdd(addr,_=>new());
            lock(win){win.LastSeen=now;if((now-win.Started).TotalSeconds>=1){win.Started=now;win.Connections=0;}if((now-win.PortWindowStarted).TotalSeconds>=10){win.PortWindowStarted=now;win.LocalPorts.Clear();}win.Connections++;win.LocalPorts.Add(c.LocalEndPoint.Port);}
            var spike=config.Current.EnableConnectionSpikeProtection&&win.Connections>=config.Current.ConnectionsPerSecond;
            var scan=config.Current.EnablePortScanProtection&&win.LocalPorts.Count>=config.Current.DistinctPortsPerWindow;
            if(state.ProtectionActive&&config.Current.AutoBlock&&(spike||scan)) await firewall.BlockAsync(addr,config.Current.BanMinutes,scan?"Varrimento de portas":"Pico de ligações",state,ct);
        }
        _seenConnections.RemoveWhere(x=>!currentConnections.Contains(x)); foreach(var key in currentConnections)_seenConnections.Add(key);
        foreach(var stale in state.Sources.Where(x=>now-x.Value.LastSeen>TimeSpan.FromHours(1)).Select(x=>x.Key).ToArray())state.Sources.TryRemove(stale,out _);
    }
    private async Task ExpireBlocksAsync(CancellationToken ct)
    { foreach(var pair in state.Blocked.Where(x=>x.Value.ExpiresAt<=DateTimeOffset.UtcNow).ToArray()) if(state.Blocked.TryRemove(pair.Key,out var item)){await firewall.RemoveAsync(item,ct);state.AddEvent(new(DateTimeOffset.UtcNow,"BAIXA","Bloqueio expirado",item.Address,"acesso restaurado"));} }
}
