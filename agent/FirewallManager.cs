using System.Diagnostics;
using System.Net;

namespace SourceDump.Sentinel;

public sealed class FirewallManager(ILogger<FirewallManager> log, NativeWfpFirewall wfp)
{
    public async Task<bool> IsReadyAsync(SentinelState state, CancellationToken ct)
    {
        if (wfp.TryOpen()) { state.FirewallBackend="WFP nativo"; state.FirewallDetail="Sessão dinâmica ativa"; return true; }
        var fallback=(await RunAsync("advfirewall show allprofiles state",ct)).ExitCode==0;
        state.FirewallBackend=fallback?"Firewall Windows (compatibilidade)":"Indisponível";
        state.FirewallDetail=fallback?$"WFP indisponível; fallback netsh ativo ({wfp.LastError})":wfp.LastError;
        return fallback;
    }
    public async Task<bool> BlockAsync(string address, int minutes, string reason, SentinelState state, CancellationToken ct)
    {
        if (!IPAddress.TryParse(address, out var ip) || IsUnsafeTarget(ip) || state.SafeAddresses.Contains(address)) return false;
        if (state.Blocked.ContainsKey(address)) return true;
        var rule = $"SourceDump Sentinel - {address}";
        if (wfp.TryBlock(ip,out var filterKey)) { rule=$"WFP:{filterKey:D}"; state.FirewallBackend="WFP nativo"; state.FirewallDetail="Sessão dinâmica ativa"; state.NativeFiltersApplied++; }
        else
        {
            var result = await RunAsync($"advfirewall firewall add rule name=\"{rule}\" dir=in action=block remoteip={address} profile=any", ct);
            if (result.ExitCode != 0) { log.LogWarning("Falha ao bloquear {Address}: WFP={Wfp}; fallback={Error}", address, wfp.LastError, result.Error); return false; }
            state.FirewallBackend="Firewall Windows (compatibilidade)"; state.FirewallDetail=$"WFP indisponível; fallback netsh ativo ({wfp.LastError})";
        }
        state.Blocked[address] = new(address, reason, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(Math.Max(5, minutes)), rule);
        state.AddEvent(new(DateTimeOffset.UtcNow, "ALTA", "Origem bloqueada", address, reason)); return true;
    }
    public async Task RemoveAsync(BlockedHost item, CancellationToken ct)
    {
        if(item.RuleName.StartsWith("WFP:",StringComparison.OrdinalIgnoreCase)){wfp.TryRemove(item.Address);return;}
        await RunAsync($"advfirewall firewall delete rule name=\"{item.RuleName}\"", ct);
    }
    private static bool IsUnsafeTarget(IPAddress ip) => IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.IsIPv6LinkLocal || (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && (ip.GetAddressBytes()[0] == 10 || ip.GetAddressBytes()[0] == 127 || (ip.GetAddressBytes()[0] == 169 && ip.GetAddressBytes()[1] == 254) || (ip.GetAddressBytes()[0] == 192 && ip.GetAddressBytes()[1] == 168) || (ip.GetAddressBytes()[0] == 172 && ip.GetAddressBytes()[1] is >= 16 and <= 31)));
    private static async Task<(int ExitCode,string Error)> RunAsync(string args, CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) return (-1,"Windows required");
        using var p = Process.Start(new ProcessStartInfo("netsh", args) { UseShellExecute=false, RedirectStandardError=true, RedirectStandardOutput=true, CreateNoWindow=true });
        if (p is null) return (-1,"Unable to start netsh"); var errorTask=p.StandardError.ReadToEndAsync(ct); await p.WaitForExitAsync(ct); return (p.ExitCode,await errorTask);
    }
}
