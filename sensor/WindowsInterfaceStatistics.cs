using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace SourceDump.Sentinel.Sensor;

internal readonly record struct InterfaceCounters(long ReceivedBytes, long SentBytes, long ReceivedPackets, long SentPackets);

internal static class WindowsInterfaceStatistics
{
    public static InterfaceCounters Read(NetworkInterface networkInterface)
    {
        var managed = ReadManaged(networkInterface);
        if (!OperatingSystem.IsWindows()) return managed;

        var index = GetInterfaceIndex(networkInterface);
        if (index == 0) return managed;

        var row = new MibIfRow2 { InterfaceIndex = index };
        if (GetIfEntry2(ref row) != 0) return managed;

        // Some virtual NIC drivers expose packet counters but leave octet counters at zero.
        // Prefer every useful native value independently instead of rejecting the whole row.
        return new InterfaceCounters(
            PositiveOrFallback(row.InOctets, managed.ReceivedBytes),
            PositiveOrFallback(row.OutOctets, managed.SentBytes),
            ToInt64(row.InUcastPkts + row.InNUcastPkts, 0),
            ToInt64(row.OutUcastPkts + row.OutNUcastPkts, 0));
    }

    private static InterfaceCounters ReadManaged(NetworkInterface networkInterface)
    {
        try
        {
            var statistics = networkInterface.GetIPStatistics();
            return new(statistics.BytesReceived, statistics.BytesSent,
                statistics.UnicastPacketsReceived + statistics.NonUnicastPacketsReceived,
                statistics.UnicastPacketsSent + statistics.NonUnicastPacketsSent);
        }
        catch
        {
            return default;
        }
    }

    private static uint GetInterfaceIndex(NetworkInterface networkInterface)
    {
        try { return checked((uint)(networkInterface.GetIPProperties().GetIPv4Properties()?.Index ?? 0)); }
        catch { }
        try { return checked((uint)(networkInterface.GetIPProperties().GetIPv6Properties()?.Index ?? 0)); }
        catch { return 0; }
    }

    private static long PositiveOrFallback(ulong value, long fallback) => value > 0 ? ToInt64(value, fallback) : fallback;
    private static long ToInt64(ulong value, long fallback) => value <= long.MaxValue ? (long)value : fallback;

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    private static extern uint GetIfEntry2(ref MibIfRow2 row);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private unsafe struct MibIfRow2
    {
        public ulong InterfaceLuid;
        public uint InterfaceIndex;
        public Guid InterfaceGuid;
        public fixed char Alias[257];
        public fixed char Description[257];
        public uint PhysicalAddressLength;
        public fixed byte PhysicalAddress[32];
        public fixed byte PermanentPhysicalAddress[32];
        public uint Mtu;
        public uint Type;
        public uint TunnelType;
        public uint MediaType;
        public uint PhysicalMediumType;
        public uint AccessType;
        public uint DirectionType;
        public byte InterfaceAndOperStatusFlags;
        public uint OperStatus;
        public uint AdminStatus;
        public uint MediaConnectState;
        public Guid NetworkGuid;
        public uint ConnectionType;
        public ulong TransmitLinkSpeed;
        public ulong ReceiveLinkSpeed;
        public ulong InOctets;
        public ulong InUcastPkts;
        public ulong InNUcastPkts;
        public ulong InDiscards;
        public ulong InErrors;
        public ulong InUnknownProtos;
        public ulong InUcastOctets;
        public ulong InMulticastOctets;
        public ulong InBroadcastOctets;
        public ulong OutOctets;
        public ulong OutUcastPkts;
        public ulong OutNUcastPkts;
        public ulong OutDiscards;
        public ulong OutErrors;
        public ulong OutUcastOctets;
        public ulong OutMulticastOctets;
        public ulong OutBroadcastOctets;
        public ulong OutQLen;
    }
}
