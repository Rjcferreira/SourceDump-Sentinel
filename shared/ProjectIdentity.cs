using System.Security.Cryptography;
using System.Text;

namespace SourceDump.Sentinel;

public static class ProjectIdentity
{
    public const string Owner = "SourceDump Store";
    public const string PayPalUrl = "https://www.paypal.com/paypalme/rjota";
    public const string DiscordUrl = "https://discord.gg/STtX2ygD8C";
    private const string ExpectedIdentityHash = "8957E82368BB0C12B13F0164BA6DFAF040A56DAC495CE047F68332D77D1EA697";

    public static void EnsureOfficialInstallation()
    {
        var identity = $"{PayPalUrl}\n{DiscordUrl}\n{Owner}\n";
        var actualHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(actualHash), Convert.FromHexString(ExpectedIdentityHash)))
            Fail("A identidade oficial compilada foi alterada.");

        var appRoot = Directory.GetParent(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar))?.FullName
            ?? throw new InvalidOperationException("Não foi possível localizar a raiz da instalação.");
        var webRoot = Path.Combine(appRoot, "control", "wwwroot");
        if (!Directory.Exists(webRoot)) Fail("A pasta oficial do painel não foi encontrada.");

        var scripts = Directory.GetFiles(webRoot, "*.js", SearchOption.AllDirectories);
        if (scripts.Length == 0) Fail("O painel oficial não contém o JavaScript esperado.");
        var hasPayPal = false;
        var hasDiscord = false;
        foreach (var script in scripts)
        {
            var content = File.ReadAllText(script);
            hasPayPal |= content.Contains(PayPalUrl, StringComparison.Ordinal);
            hasDiscord |= content.Contains(DiscordUrl, StringComparison.Ordinal);
        }
        if (!hasPayPal || !hasDiscord) Fail("Os links oficiais de PayPal ou Discord foram removidos ou alterados.");
    }

    private static void Fail(string reason)
    {
        try
        {
            var logRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SourceDumpSentinel", "logs");
            Directory.CreateDirectory(logRoot);
            File.AppendAllText(Path.Combine(logRoot, "integrity.log"), $"{DateTimeOffset.Now:u} INSTALAÇÃO ADULTERADA: {reason}{Environment.NewLine}");
        }
        catch { }
        throw new InvalidOperationException($"SourceDump Sentinel recusou iniciar: {reason}");
    }
}
