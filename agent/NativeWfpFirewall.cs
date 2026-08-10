using System.Buffers.Binary;
using System.ComponentModel;
using System.Net;
using System.Runtime.InteropServices;

namespace SourceDump.Sentinel;

/// <summary>
/// Owns one dynamic Windows Filtering Platform session. Filters created in this
/// session are removed by Windows if the process exits, preventing orphan rules.
/// </summary>
public sealed class NativeWfpFirewall : IDisposable
{
    private const uint RpcCAuthnWinnt = 10;
    private const uint FwpmSessionFlagDynamic = 0x00000001;
    private const uint FwpActionBlock = 0x00001001;
    private const uint FwpEmpty = 0;
    private const uint FwpV4AddrMask = 0x00000100;
    private const uint FwpV6AddrMask = 0x00000101;
    private const uint FwpMatchEqual = 0;

    private static readonly Guid LayerInboundTransportV4 = new("5926dfc8-e3cf-4426-a283-dc393f5d0f9d");
    private static readonly Guid LayerInboundTransportV6 = new("634a869f-fc23-4b90-b0c1-bf620a36ae6f");
    private static readonly Guid ConditionRemoteAddress = new("b235ae9a-1d64-49b8-a44c-5ff3d9095045");
    private readonly Guid _subLayerKey = new("f31857a9-10b8-45e0-b3ee-7c273fd99435");
    private readonly Dictionary<string, Guid> _filters = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _sync = new();
    private IntPtr _engine;

    public string LastError { get; private set; } = "";
    public bool IsOpen => _engine != IntPtr.Zero;

    public bool TryOpen()
    {
        if (!OperatingSystem.IsWindows()) { LastError = "Windows required"; return false; }
        lock (_sync)
        {
            if (IsOpen) return true;
            var session = new FwpmSession0
            {
                SessionKey = Guid.NewGuid(),
                DisplayData = new FwpmDisplayData0 { Name = "SourceDump Sentinel", Description = "Dynamic host protection session" },
                Flags = FwpmSessionFlagDynamic,
                TxnWaitTimeoutInMs = 5000
            };
            var result = FwpmEngineOpen0(null, RpcCAuthnWinnt, IntPtr.Zero, ref session, out _engine);
            if (result != 0) return Fail("FwpmEngineOpen0", result);

            var subLayer = new FwpmSubLayer0
            {
                SubLayerKey = _subLayerKey,
                DisplayData = new FwpmDisplayData0 { Name = "SourceDump Sentinel", Description = "Temporary automatic mitigations" },
                Weight = 0x7f00
            };
            result = FwpmSubLayerAdd0(_engine, ref subLayer, IntPtr.Zero);
            if (result != 0 && result != 0x80320009) // FWP_E_ALREADY_EXISTS
            {
                FwpmEngineClose0(_engine); _engine = IntPtr.Zero;
                return Fail("FwpmSubLayerAdd0", result);
            }
            LastError = "";
            return true;
        }
    }

    public bool TryBlock(IPAddress address, out Guid filterKey)
    {
        filterKey = Guid.Empty;
        if (!TryOpen()) return false;
        lock (_sync)
        {
            if (_filters.TryGetValue(address.ToString(), out filterKey)) return true;
            filterKey = Guid.NewGuid();
            var conditionMemory = IntPtr.Zero;
            try
            {
                var condition = BuildAddressCondition(address, out conditionMemory);
                var conditionPtr = Marshal.AllocHGlobal(Marshal.SizeOf<FwpmFilterCondition0>());
                try
                {
                    Marshal.StructureToPtr(condition, conditionPtr, false);
                    var filter = new FwpmFilter0
                    {
                        FilterKey = filterKey,
                        DisplayData = new FwpmDisplayData0 { Name = $"SourceDump Sentinel - {address}", Description = "Dynamic hostile source block" },
                        LayerKey = address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? LayerInboundTransportV4 : LayerInboundTransportV6,
                        SubLayerKey = _subLayerKey,
                        Weight = new FwpValue0 { Type = FwpEmpty },
                        NumFilterConditions = 1,
                        FilterCondition = conditionPtr,
                        Action = new FwpmAction0 { Type = FwpActionBlock }
                    };
                    var result = FwpmTransactionBegin0(_engine, 0);
                    if (result != 0) return Fail("FwpmTransactionBegin0", result);
                    result = FwpmFilterAdd0(_engine, ref filter, IntPtr.Zero, out _);
                    if (result != 0) { FwpmTransactionAbort0(_engine); return Fail("FwpmFilterAdd0", result); }
                    result = FwpmTransactionCommit0(_engine);
                    if (result != 0) { FwpmTransactionAbort0(_engine); return Fail("FwpmTransactionCommit0", result); }
                    _filters[address.ToString()] = filterKey;
                    LastError = "";
                    return true;
                }
                finally { Marshal.FreeHGlobal(conditionPtr); }
            }
            finally { if (conditionMemory != IntPtr.Zero) Marshal.FreeHGlobal(conditionMemory); }
        }
    }

    public bool TryRemove(string address)
    {
        lock (_sync)
        {
            if (!IsOpen || !_filters.Remove(address, out var key)) return true;
            var result = FwpmTransactionBegin0(_engine, 0);
            if(result!=0)return Fail("FwpmTransactionBegin0",result);
            result = FwpmFilterDeleteByKey0(_engine, ref key);
            if(result!=0){FwpmTransactionAbort0(_engine);return Fail("FwpmFilterDeleteByKey0",result);}
            result=FwpmTransactionCommit0(_engine);
            return result == 0 || Fail("FwpmTransactionCommit0", result);
        }
    }

    private static FwpmFilterCondition0 BuildAddressCondition(IPAddress address, out IntPtr conditionMemory)
    {
        if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            var mask = new FwpV4AddrAndMask { Address = BinaryPrimitives.ReadUInt32BigEndian(bytes), Mask = uint.MaxValue };
            conditionMemory = Marshal.AllocHGlobal(Marshal.SizeOf<FwpV4AddrAndMask>());
            Marshal.StructureToPtr(mask, conditionMemory, false);
            return new FwpmFilterCondition0 { FieldKey = ConditionRemoteAddress, MatchType = FwpMatchEqual, ConditionValue = new FwpConditionValue0 { Type = FwpV4AddrMask, Value = conditionMemory } };
        }
        var v6 = new FwpV6AddrAndMask { Address = address.GetAddressBytes(), PrefixLength = 128 };
        conditionMemory = Marshal.AllocHGlobal(Marshal.SizeOf<FwpV6AddrAndMask>());
        Marshal.StructureToPtr(v6, conditionMemory, false);
        return new FwpmFilterCondition0 { FieldKey = ConditionRemoteAddress, MatchType = FwpMatchEqual, ConditionValue = new FwpConditionValue0 { Type = FwpV6AddrMask, Value = conditionMemory } };
    }

    private bool Fail(string operation, uint code)
    {
        LastError = $"{operation}: 0x{code:X8} ({new Win32Exception(unchecked((int)code)).Message})";
        return false;
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_engine == IntPtr.Zero) return;
            FwpmEngineClose0(_engine);
            _engine = IntPtr.Zero;
            _filters.Clear();
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct FwpmDisplayData0 { [MarshalAs(UnmanagedType.LPWStr)] public string? Name; [MarshalAs(UnmanagedType.LPWStr)] public string? Description; }
    [StructLayout(LayoutKind.Sequential)] private struct FwpByteBlob { public uint Size; public IntPtr Data; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct FwpmSession0 { public Guid SessionKey; public FwpmDisplayData0 DisplayData; public uint Flags; public uint TxnWaitTimeoutInMs; public uint ProcessId; public IntPtr Sid; [MarshalAs(UnmanagedType.LPWStr)] public string? Username; [MarshalAs(UnmanagedType.Bool)] public bool KernelMode; }
    [StructLayout(LayoutKind.Sequential)] private struct FwpmSubLayer0 { public Guid SubLayerKey; public FwpmDisplayData0 DisplayData; public uint Flags; public IntPtr ProviderKey; public FwpByteBlob ProviderData; public ushort Weight; }
    [StructLayout(LayoutKind.Sequential)] private struct FwpValue0 { public uint Type; public IntPtr Value; }
    [StructLayout(LayoutKind.Sequential)] private struct FwpConditionValue0 { public uint Type; public IntPtr Value; }
    [StructLayout(LayoutKind.Sequential)] private struct FwpmFilterCondition0 { public Guid FieldKey; public uint MatchType; public FwpConditionValue0 ConditionValue; }
    [StructLayout(LayoutKind.Sequential)] private struct FwpmAction0 { public uint Type; public Guid FilterType; }
    [StructLayout(LayoutKind.Explicit, Size = 16)] private struct FwpmFilterContext0 { [FieldOffset(0)] public ulong RawContext; [FieldOffset(0)] public Guid ProviderContextKey; }
    [StructLayout(LayoutKind.Sequential)] private struct FwpmFilter0
    {
        public Guid FilterKey; public FwpmDisplayData0 DisplayData; public uint Flags; public IntPtr ProviderKey; public FwpByteBlob ProviderData;
        public Guid LayerKey; public Guid SubLayerKey; public FwpValue0 Weight; public uint NumFilterConditions; public IntPtr FilterCondition;
        public FwpmAction0 Action; public FwpmFilterContext0 Context; public IntPtr Reserved; public ulong FilterId; public FwpValue0 EffectiveWeight;
    }
    [StructLayout(LayoutKind.Sequential)] private struct FwpV4AddrAndMask { public uint Address; public uint Mask; }
    [StructLayout(LayoutKind.Sequential)] private struct FwpV6AddrAndMask { [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] Address; public byte PrefixLength; }

    [DllImport("fwpuclnt.dll", CharSet = CharSet.Unicode)] private static extern uint FwpmEngineOpen0(string? serverName, uint authnService, IntPtr authIdentity, ref FwpmSession0 session, out IntPtr engineHandle);
    [DllImport("fwpuclnt.dll")] private static extern uint FwpmEngineClose0(IntPtr engineHandle);
    [DllImport("fwpuclnt.dll")] private static extern uint FwpmSubLayerAdd0(IntPtr engineHandle, ref FwpmSubLayer0 subLayer, IntPtr securityDescriptor);
    [DllImport("fwpuclnt.dll")] private static extern uint FwpmFilterAdd0(IntPtr engineHandle, ref FwpmFilter0 filter, IntPtr securityDescriptor, out ulong id);
    [DllImport("fwpuclnt.dll")] private static extern uint FwpmFilterDeleteByKey0(IntPtr engineHandle, ref Guid key);
    [DllImport("fwpuclnt.dll")] private static extern uint FwpmTransactionBegin0(IntPtr engineHandle, uint flags);
    [DllImport("fwpuclnt.dll")] private static extern uint FwpmTransactionCommit0(IntPtr engineHandle);
    [DllImport("fwpuclnt.dll")] private static extern uint FwpmTransactionAbort0(IntPtr engineHandle);
}
