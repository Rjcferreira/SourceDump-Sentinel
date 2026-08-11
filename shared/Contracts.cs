using System.Text.Json;

namespace SourceDump.Sentinel;

public sealed record ObservedConnection(string Key, string RemoteAddress, int RemotePort, int LocalPort, string State);
public sealed record ObservedInterface(string Id, string Name, string Description, string Status, string Type, double SpeedMbps, string[] Addresses,
    long ReceivedBytes, long SentBytes, long ReceivedPackets = 0, long SentPackets = 0);
public sealed record ObservedService(string Protocol, string Address, int Port);
public sealed record SensorSnapshot(DateTimeOffset At, long ReceivedBytes, long SentBytes, int ActiveConnections,
    ObservedConnection[] NewConnections, ObservedInterface[] Interfaces, ObservedService[] Services,
    long ReceivedPackets = 0, long SentPackets = 0);

public sealed class IpcCredentials
{
    public int InternalPort { get; set; } = 18091;
    public string SensorToken { get; set; } = "";
    public string ControlToken { get; set; } = "";

    public static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SourceDumpSentinel", "ipc.json");

    public static IpcCredentials Load(bool createIfMissing = false)
    {
        if (File.Exists(FilePath))
            return JsonSerializer.Deserialize<IpcCredentials>(File.ReadAllText(FilePath), JsonOptions) ?? throw new InvalidDataException("ipc.json inválido");
        if (!createIfMissing) throw new FileNotFoundException("Credenciais IPC não encontradas. Executa o instalador.", FilePath);
        var value = new IpcCredentials { SensorToken = NewToken(), ControlToken = NewToken() };
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(value, JsonOptions));
        return value;
    }

    private static string NewToken() => Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
}
