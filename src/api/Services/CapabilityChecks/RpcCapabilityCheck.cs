using EtherSharp.Client;
using EtherSharp.Types;
using EtherSharp.Wallet;
using Farsight.Rpc.Types;
using System.Buffers.Binary;
using System.Collections.Immutable;

namespace Farsight.Rpc.Api.Services.CapabilityChecks;

/// <summary>
/// Probes a single <see cref="RpcCapability"/>. Run checks with <see cref="RpcCapabilityProbe.RunChecksAsync"/>.
/// </summary>
public abstract class RpcCapabilityCheck(RpcCapability capability)
{
    private static readonly TimeSpan _operationTimeout = TimeSpan.FromSeconds(4);

    protected static readonly Address _probeAddress = Address.Parse("0x000000000000000000000000000000000000fa57");
    protected static readonly IEtherSigner _probeSigner = EtherHdWallet.Create();

    public static RpcCapabilityCheck Archive { get; } = new ArchiveCheck();
    public static RpcCapabilityCheck DebugApi { get; } = new DebugApiCheck();
    public static RpcCapabilityCheck DebugJsTracers { get; } = new DebugJsTracersCheck();
    public static RpcCapabilityCheck TracingApi { get; } = new TracingApiCheck();
    public static RpcCapabilityCheck StateOverrides { get; } = new StateOverridesCheck();
    public static RpcCapabilityCheck BlockOverrides { get; } = new BlockOverridesCheck();
    public static RpcCapabilityCheck GetLogs { get; } = new GetLogsCheck();
    public static RpcCapabilityCheck FeeHistory { get; } = new FeeHistoryCheck();
    public static RpcCapabilityCheck SendRawTransaction { get; } = new SendRawTransactionCheck();
    public static RpcCapabilityCheck CreateAccessList { get; } = new CreateAccessListCheck();
    public static RpcCapabilityCheck SimulateV1 { get; } = new SimulateV1Check();
    public static RpcCapabilityCheck SubscribeNewHeads { get; } = new SubscribeNewHeadsCheck();
    public static RpcCapabilityCheck SubscribeLogs { get; } = new SubscribeLogsCheck();

    public static ImmutableArray<RpcCapabilityCheck> All { get; } =
    [
        Archive,
        DebugApi,
        DebugJsTracers,
        TracingApi,
        StateOverrides,
        BlockOverrides,
        GetLogs,
        FeeHistory,
        SendRawTransaction,
        CreateAccessList,
        SimulateV1,
        SubscribeNewHeads,
        SubscribeLogs,
    ];

    public RpcCapability Capability { get; } = capability;

    public virtual bool RequiresLatestBlockNumber => false;

    public virtual bool AppliesTo(IEtherClient client)
        => true;

    public abstract Task<CapabilityProbeResult> RunAsync(
        IEtherClient client,
        CapabilityCheckContext context,
        CancellationToken cancellationToken
    );

    protected static CapabilityProbeResult Supported()
        => new CapabilityProbeResult.Supported();

    protected static CapabilityProbeResult Unsupported(string error)
        => new CapabilityProbeResult.Unsupported(error);

    protected static bool IsWord(ReadOnlySpan<byte> data, ulong expected)
        => data.Length == 32
            && !data[..24].ContainsAnyExcept((byte) 0)
            && BinaryPrimitives.ReadUInt64BigEndian(data[24..]) == expected;

    protected static async Task<T> WithTimeoutAsync<T>(
        string operation,
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken
    )
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(_operationTimeout);

        try
        {
            return await action(cts.Token);
        }
        catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"{operation} probe timed out after {_operationTimeout.TotalSeconds} seconds.");
        }
    }
}
