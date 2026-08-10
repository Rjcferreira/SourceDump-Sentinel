using System.Text.Json;

namespace SourceDump.Sentinel;

public sealed class ConfigStore
{
    private readonly string _path;
    private readonly JsonSerializerOptions _json = new() { WriteIndented = true };
    public SentinelConfig Current { get; private set; }
    public ConfigStore(IHostEnvironment env)
    {
        var root = Environment.GetEnvironmentVariable("SENTINEL_DATA_ROOT") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SourceDumpSentinel");
        Directory.CreateDirectory(root); _path = Path.Combine(root, "config.json"); Current = Load();
    }
    private SentinelConfig Load()
    {
        try { if (File.Exists(_path)) return JsonSerializer.Deserialize<SentinelConfig>(File.ReadAllText(_path), _json) ?? new(); } catch { }
        var config = new SentinelConfig(); File.WriteAllText(_path, JsonSerializer.Serialize(config, _json)); return config;
    }
    public void Save(SentinelConfig config) { Current = config; File.WriteAllText(_path, JsonSerializer.Serialize(config, _json)); }
}
