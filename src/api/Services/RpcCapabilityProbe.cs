using EtherSharp.Client;
using EtherSharp.Common.Exceptions;
using EtherSharp.Numerics;
using EtherSharp.Query;
using EtherSharp.RPC.Modules.Eth;
using EtherSharp.Tx;
using EtherSharp.Tx.Legacy;
using EtherSharp.Types;
using EtherSharp.Wallet;
using Farsight.Common;
using Farsight.Rpc.Types;
using Farsight.Rpc.Types.Evm;
using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Farsight.Rpc.Api.Services;

public sealed partial class RpcCapabilityProbe : Transient
{
    private const ulong MAXIMUM_LOGS_PROBERANGE = 100_000;
    private static readonly IEtherSigner _transactionProbeSigner = EtherHdWallet.Create();
    private static readonly TimeSpan _tracingApiProbeTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan _subscriptionProbeTimeout = TimeSpan.FromSeconds(3);
    private const string DEBUG_JS_TRACER =
        "{step:function(){},fault:function(){},result:function(){return 1;}}";
    private static readonly ulong[] _ethGetLogsProbeRanges =
    [
        10_000,
        5_000,
        2_000,
        1_000,
        500,
        100
    ];
    private static readonly Address _overrideProbeAddress = Address.Parse("0x000000000000000000000000000000000000fa57");
    private static readonly SearchValues<string> _recognizedJsTracerUnsupportedErrors = SearchValues.Create(
        [
            "unknown variant",
            "custom traces are blocked",
            "JS Tracer is not enabled",
            "Bad request input parameters",
            "runtime error: invalid memory address or nil pointer dereference",
        ],
        StringComparison.OrdinalIgnoreCase
    );
    private static readonly SearchValues<string> _recognizedTracingApiErrors = SearchValues.Create(
        [
            "transaction not found",
            "receipt could not be found",
        ],
        StringComparison.OrdinalIgnoreCase
    );
    private static readonly SearchValues<string> _recognizedSendRawTransactionErrors = SearchValues.Create(
        [
            "insufficient funds",
            "Insufficient balance",
            "insufficient fee",
            "tx fee",
            "exceeds transaction sender account balance",
            "gas price",
            "base fee",
            "already known",
            "transaction underpriced",
            "insufficient to cover the transaction cost",
            "Gas limit too low",
            "the sender account doesn't exist",
            "cannot pay gas",
            "Transaction fee too low",
            "value transfer not allowed",
        ],
        StringComparison.OrdinalIgnoreCase
    );
    private static readonly SearchValues<string> _recognizedCreateAccessListErrors = SearchValues.Create(
        [
            "insufficient funds",
            "header not found",
        ],
        StringComparison.OrdinalIgnoreCase
    );

    public async Task<RpcProbeResult> ProbeAsync(
        Uri address,
        RpcErrorGroupDto[] errorGroups,
        CancellationToken cancellationToken = default
    )
    {
        bool isWebsocket = address.Scheme is "ws" or "wss";
        var clientBuilder = isWebsocket
            ? EtherClientBuilder.CreateForWebsocket(address)
            : EtherClientBuilder.CreateForHttpRpc(address);
        clientBuilder.AddRPCMiddleware(new EvmRpcResiliencyMiddleware(
            address.Host,
            errorGroups.Where(group => group.Action == RpcErrorAction.Transient))
        );

        await using var client = clientBuilder.Build();

        var (latestBlockNumber, latestBlockTime, compatibility) = await client.InitializeAsync(
            IQuery.Combine(
                IQuery.GetBlockNumber(),
                IQuery.GetBlockTimestamp(),
                IQuery.GetCompatibilityReport()),
            cancellationToken: cancellationToken
        );

        var ethRpcModule = client.AsInternal().Provider.GetRequiredService<IEthRpcModule>();

        (bool archive, var archiveError) =
            await ProbeArchiveAsync(ethRpcModule, cancellationToken);
        (bool debugApi, bool debugJsTracers, bool tracingApi, var tracingErrors) =
            await ProbeTracingApisAsync(client, cancellationToken);
        (bool stateOverrides, bool blockOverrides, var overrideError) =
            await ProbeOverridesAsync(ethRpcModule, cancellationToken);
        (ulong? ethGetLogsLimit, var ethGetLogsError) = await ProbeEthGetLogsLimitAsync(
            ethRpcModule,
            latestBlockNumber,
            cancellationToken
        );
        (bool sendRawTransaction, var sendRawTransactionError) =
            await ProbeSendRawTransactionAsync(client.ChainId, ethRpcModule, cancellationToken);
        (bool createAccessList, var createAccessListError) =
            await ProbeCreateAccessListAsync(ethRpcModule, latestBlockNumber, cancellationToken);

        (bool subscribeNewHeads, var subscribeNewHeadsError) = isWebsocket
            ? await ProbeSubscriptionAsync(
                RpcCapability.SubscribeNewHeads,
                ct => ethRpcModule.SubscribeNewHeadsAsync(cancellationToken: ct),
                cancellationToken)
            : (false, null);
        (bool subscribeLogs, var subscribeLogsError) = isWebsocket
            ? await ProbeSubscriptionAsync(
                RpcCapability.SubscribeLogs,
                ct => ethRpcModule.SubscribeLogsAsync(
                    new EventFilter([_overrideProbeAddress], EventTopics.Any),
                    cancellationToken: ct),
                cancellationToken)
            : (false, null);

        var capabilities = new List<RpcCapability>(12);
        if(archive)
        {
            capabilities.Add(RpcCapability.Archive);
        }
        if(debugApi)
        {
            capabilities.Add(RpcCapability.DebugApi);
        }
        if(debugJsTracers)
        {
            capabilities.Add(RpcCapability.DebugJsTracers);
        }
        if(tracingApi)
        {
            capabilities.Add(RpcCapability.TracingApi);
        }
        if(stateOverrides)
        {
            capabilities.Add(RpcCapability.StateOverrides);
        }
        if(blockOverrides)
        {
            capabilities.Add(RpcCapability.BlockOverrides);
        }
        if(subscribeNewHeads)
        {
            capabilities.Add(RpcCapability.SubscribeNewHeads);
        }
        if(subscribeLogs)
        {
            capabilities.Add(RpcCapability.SubscribeLogs);
        }
        if(ethGetLogsLimit is not null)
        {
            capabilities.Add(RpcCapability.GetLogs);
        }
        if(sendRawTransaction)
        {
            capabilities.Add(RpcCapability.SendRawTransaction);
        }
        if(createAccessList)
        {
            capabilities.Add(RpcCapability.CreateAccessList);
        }

        var errors = new List<RpcCapabilityError>(tracingErrors.Length + 7);
        if(archiveError is not null)
        {
            errors.Add(archiveError);
        }
        errors.AddRange(tracingErrors);
        if(overrideError is not null)
        {
            errors.Add(overrideError);
        }
        if(ethGetLogsError is not null)
        {
            errors.Add(ethGetLogsError);
        }
        if(sendRawTransactionError is not null)
        {
            errors.Add(sendRawTransactionError);
        }
        if(createAccessListError is not null)
        {
            errors.Add(createAccessListError);
        }
        if(subscribeNewHeadsError is not null)
        {
            errors.Add(subscribeNewHeadsError);
        }
        if(subscribeLogsError is not null)
        {
            errors.Add(subscribeLogsError);
        }

        return new RpcProbeResult(
            client.ChainId,
            latestBlockNumber,
            latestBlockTime,
            new RpcCompatibilityReport(
                compatibility.SupportsPush0,
                compatibility.SupportsMCopy,
                compatibility.SupportsTStore,
                compatibility.SupportsBaseFee),
            [.. capabilities],
            ethGetLogsLimit,
            errors.Count == 0 ? null : [.. errors]
        );
    }

    public static async Task<(bool Supported, RpcCapabilityError? Error)> ProbeSubscriptionAsync(
        RpcCapability capability,
        Func<CancellationToken, Task<string>> subscribeAsync,
        CancellationToken cancellationToken
    )
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(_subscriptionProbeTimeout);
            string subscriptionId = await subscribeAsync(cts.Token);
            return String.IsNullOrWhiteSpace(subscriptionId)
                ? (false, new RpcCapabilityError(capability, "eth_subscribe returned an empty subscription id."))
                : (true, null);
        }
        catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested)
        {
            return (false, new RpcCapabilityError(
                capability,
                $"eth_subscribe probe timed out after {_subscriptionProbeTimeout.TotalSeconds} seconds."));
        }
        catch(RpcException ex)
        {
            return (false, new RpcCapabilityError(capability, ex.Message));
        }
    }

    public static async Task<(bool Supported, RpcCapabilityError? Error)> ProbeCreateAccessListAsync(
        IEthRpcModule eth,
        ulong latestBlockNumber,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await eth.CreateAccessListAsync(
                _transactionProbeSigner.Address,
                UInt256.Zero,
                ReadOnlyMemory<byte>.Empty,
                new CallOptions
                {
                    From = _transactionProbeSigner.Address,
                    GasLimit = 21_000,
                    TargetHeight = TargetHeight.Height(latestBlockNumber),
                },
                cancellationToken: cancellationToken
            );
            return (true, null);
        }
        catch(RpcErrorException ex) when(ex.Message.ContainsAny(_recognizedCreateAccessListErrors))
        {
            return (true, null);
        }
        catch(RpcException ex)
        {
            return (false, new RpcCapabilityError(RpcCapability.CreateAccessList, ex.Message));
        }
    }

    public static async Task<(bool Supported, RpcCapabilityError? Error)> ProbeSendRawTransactionAsync(
        ulong chainId,
        IEthRpcModule eth,
        CancellationToken cancellationToken
    )
    {
        var transaction = new LegacyTransaction(
            ChainId: chainId,
            Gas: 21_000,
            Nonce: 1,
            Input: ITxInput.ForEthTransfer(_transactionProbeSigner.Address, 1),
            GasPrice: UInt256.Pow(10, 9)
        );
        var signedTx = await _transactionProbeSigner.SignTransactionAsync(transaction, cancellationToken);

        try
        {
            await eth.SendRawTransactionAsync(signedTx.EncodedTx, cancellationToken: cancellationToken);
            return (false, new RpcCapabilityError(
                RpcCapability.SendRawTransaction,
                "RPC unexpectedly accepted the eth_sendRawTransaction probe transaction."));
        }
        catch(RpcErrorException ex) when(ex.Message.ContainsAny(_recognizedSendRawTransactionErrors))
        {
            return (true, null);
        }
        catch(RpcException ex)
        {
            return (false, new RpcCapabilityError(RpcCapability.SendRawTransaction, ex.Message));
        }
    }

    public static async Task<(bool Supported, RpcCapabilityError? Error)> ProbeArchiveAsync(
        IEthRpcModule eth,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await eth.GetBalanceAsync(
                _overrideProbeAddress,
                TargetHeight.Height(1),
                cancellationToken: cancellationToken);
            await eth.GetTransactionCountAsync(
                _overrideProbeAddress,
                TargetHeight.Height(1),
                cancellationToken: cancellationToken);
            return (true, null);
        }
        catch(RpcException ex)
        {
            return (false, new RpcCapabilityError(RpcCapability.Archive, ex.Message));
        }
    }

    public static async Task<(ulong? Limit, RpcCapabilityError? Error)> ProbeEthGetLogsLimitAsync(
        IEthRpcModule eth,
        ulong latestBlockNumber,
        CancellationToken cancellationToken
    )
    {
        Task GetLogsAsync(TargetHeight fromBlock)
            => eth.GetLogsAsync(
                fromBlock,
                TargetHeight.Height(latestBlockNumber),
                new EventFilter([_overrideProbeAddress], EventTopics.Any),
                blockHash: null,
                cancellationToken: cancellationToken
            );

        ulong availableRange = latestBlockNumber + 1;
        ulong maximumRange = Math.Min(MAXIMUM_LOGS_PROBERANGE, availableRange);
        ulong maximumFromBlock = latestBlockNumber - (maximumRange - 1);

        string error;
        try
        {
            await GetLogsAsync(maximumFromBlock == 0
                ? TargetHeight.Earliest
                : TargetHeight.Height(maximumFromBlock));
            return (maximumRange, null);
        }
        catch(RpcException ex)
        {
            var match = EthGetLogsLimitErrorRegex().Match(ex.Message);
            ulong limit = 0;
            bool parsed = match.Success &&
                UInt64.TryParse(
                    match.Groups["limit"].Value,
                    NumberStyles.AllowThousands,
                    CultureInfo.InvariantCulture,
                    out limit
                ) && limit > 0;

            if(parsed)
            {
                return (Math.Min(limit, MAXIMUM_LOGS_PROBERANGE), null);
            }

            error = ex.Message;
        }

        ulong previousRange = maximumRange;

        foreach(ulong configuredRange in _ethGetLogsProbeRanges)
        {
            ulong range = Math.Min(configuredRange, availableRange);
            if(range == previousRange)
            {
                continue;
            }

            previousRange = range;
            ulong fromBlock = latestBlockNumber - (range - 1);
            try
            {
                await GetLogsAsync(fromBlock == 0 ? TargetHeight.Earliest : TargetHeight.Height(fromBlock));
                return (range, new RpcCapabilityError(RpcCapability.GetLogs, error));
            }
            catch(RpcException)
            {
            }
        }

        return (null, new RpcCapabilityError(RpcCapability.GetLogs, error));
    }

    [GeneratedRegex(
        @"(?:limited to [\d,]+\s*-\s*|maximum block range:\s*|maximum \[from,\s*to\] blocks distance:\s*|maximum allowed is\s*|maximum is set to\s*|maximum(?: of)?\s+|limited to (?:a )?|up to (?:a )?|at most\s*|block range limit is\s*|max block range\s*|block range greater than\s*|ranges over\s*|exceeds the limit\s*)(?<limit>[\d,]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
    ]
    private static partial Regex EthGetLogsLimitErrorRegex();

    public static async Task<(bool DebugApi, bool DebugJsTracers, bool TracingApi, RpcCapabilityError[] Errors)> ProbeTracingApisAsync(
        IEtherClient client,
        CancellationToken cancellationToken
    )
    {
        bool debugApi;
        bool debugJsTracers;
        string? debugApiError = null;
        string? debugJsTracersError = null;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(_tracingApiProbeTimeout);
            int result = await client.Debug.TraceCallJavaScriptAsync<object, int>(
                _overrideProbeAddress,
                gasPrice: null,
                UInt256.Zero,
                ReadOnlyMemory<byte>.Empty,
                TargetHeight.Latest,
                new JavaScriptTracer(DEBUG_JS_TRACER),
                new { },
                cancellationToken: cts.Token);
            debugApi = true;
            debugJsTracers = result == 1;

            if(!debugJsTracers)
            {
                debugJsTracersError = "Debug API did not return the expected JavaScript tracer result.";
            }
        }
        catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested)
        {
            debugApi = false;
            debugJsTracers = false;
            debugApiError = $"Debug API probe timed out after {_tracingApiProbeTimeout.TotalSeconds} seconds.";
            debugJsTracersError = debugApiError;
        }
        catch(RpcErrorException ex)
        {
            debugJsTracers = false;
            debugJsTracersError = ex.Message;

            if(ex.Message.ContainsAny(_recognizedJsTracerUnsupportedErrors))
            {
                debugApi = true;
            }
            else
            {
                try
                {
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    cts.CancelAfter(_tracingApiProbeTimeout);
                    await client.Debug.TraceCallCallsAsync(
                        _overrideProbeAddress,
                        gasPrice: null,
                        UInt256.Zero,
                        ReadOnlyMemory<byte>.Empty,
                        TargetHeight.Latest,
                        cancellationToken: cts.Token);
                    debugApi = true;
                    debugApiError = "Debug API fallback probe was required";
                }
                catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested)
                {
                    debugApi = false;
                    debugApiError = $"Debug API fallback probe timed out after {_tracingApiProbeTimeout.TotalSeconds} seconds.";
                }
                catch(RpcException fallbackException)
                {
                    debugApi = false;
                    debugApiError = fallbackException.Message;
                }
            }
        }
        catch(RpcException ex)
        {
            debugApi = false;
            debugJsTracers = false;
            debugApiError = ex.Message;
            debugJsTracersError = ex.Message;
        }

        bool tracingApi;
        string? tracingApiError = null;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(_tracingApiProbeTimeout);
            await client.Trace.TraceTransactionCallsAsync(Bytes32.Zero, cancellationToken: cts.Token);
            tracingApi = true;
        }
        catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested)
        {
            tracingApi = false;
            tracingApiError = $"Tracing API probe timed out after {_tracingApiProbeTimeout.TotalSeconds} seconds.";
        }
        catch(RpcErrorException ex) when(ex.Message.ContainsAny(_recognizedTracingApiErrors))
        {
            tracingApi = true;
        }
        catch(RpcException ex)
        {
            tracingApi = false;
            tracingApiError = ex.Message;
        }

        var errors = new List<RpcCapabilityError>(3);
        if(debugApiError is not null)
        {
            errors.Add(new RpcCapabilityError(RpcCapability.DebugApi, debugApiError));
        }
        if(debugJsTracersError is not null)
        {
            errors.Add(new RpcCapabilityError(RpcCapability.DebugJsTracers, debugJsTracersError));
        }
        if(tracingApiError is not null)
        {
            errors.Add(new RpcCapabilityError(RpcCapability.TracingApi, tracingApiError));
        }

        return (debugApi, debugJsTracers, tracingApi, [.. errors]);
    }

    public static async Task<(bool StateOverrides, bool BlockOverrides, RpcCapabilityError? Error)> ProbeOverridesAsync(
        IEthRpcModule eth, CancellationToken cancellationToken)
    {
        (bool stateOverrides, string? stateOverrideError) = await ExecuteOverrideProbeAsync(
            eth,
            new AccountOverride(code: Convert.FromHexString("602A60005260206000F3")),
            blockOverrides: null,
            expected: 42,
            cancellationToken);

        if(!stateOverrides)
        {
            return (false, false, stateOverrideError is null
                ? null
                : new RpcCapabilityError(RpcCapability.StateOverrides, stateOverrideError));
        }

        const uint BLOCK_OVERRIDE_TIMESTAMP = 4_102_444_800;

        (bool blockOverrides, string? blockOverrideError) = await ExecuteOverrideProbeAsync(
                eth,
                new AccountOverride(code: Convert.FromHexString("4260005260206000F3")),
                new BlockOverride(Time: BLOCK_OVERRIDE_TIMESTAMP),
                BLOCK_OVERRIDE_TIMESTAMP,
                cancellationToken);

        if(blockOverrides)
        {
            (blockOverrides, blockOverrideError) = await ExecuteBlockOverrideGasEstimateProbeAsync(
                eth,
                BLOCK_OVERRIDE_TIMESTAMP,
                cancellationToken);
        }

        return (true, blockOverrides, blockOverrideError is null
            ? null
            : new RpcCapabilityError(RpcCapability.BlockOverrides, blockOverrideError));
    }

    private static async Task<(bool Supported, string? Error)> ExecuteBlockOverrideGasEstimateProbeAsync(
        IEthRpcModule eth,
        uint timestamp,
        CancellationToken cancellationToken
    )
    {
        try
        {
            // Stop only if TIMESTAMP matches the override; otherwise revert.
            var stateOverrides = new Dictionary<Address, AccountOverride>
            {
                [_overrideProbeAddress] = new AccountOverride(
                    code: Convert.FromHexString($"4263{timestamp:X8}14600F5760006000FD5B00")),
            };

            ulong gas = await eth.EstimateGasAsync(
                to: _overrideProbeAddress,
                value: UInt256.Zero,
                data: ReadOnlyMemory<byte>.Empty,
                options: new CallOptions
                {
                    TargetHeight = TargetHeight.Latest,
                    StateOverrides = stateOverrides,
                    BlockOverrides = new BlockOverride(Time: timestamp),
                },
                cancellationToken: cancellationToken);

            return gas > 21_000
                ? (true, null)
                : (false, "eth_estimateGas did not execute the block override probe code.");
        }
        catch(RpcException ex)
        {
            return (false, $"eth_estimateGas block override probe failed: {ex.Message}");
        }
    }

    private static async Task<(bool Supported, string? Error)> ExecuteOverrideProbeAsync(
        IEthRpcModule eth,
        AccountOverride stateOverride,
        BlockOverride? blockOverrides,
        ulong expected,
        CancellationToken cancellationToken)
    {
        try
        {
            var stateOverrides = new Dictionary<Address, AccountOverride>
            {
                [_overrideProbeAddress] = stateOverride,
            };

            var result = await eth.CallAsync(
                to: _overrideProbeAddress,
                gasPrice: null,
                value: UInt256.Zero,
                data: ReadOnlyMemory<byte>.Empty,
                options: new CallOptions
                {
                    TargetHeight = TargetHeight.Latest,
                    StateOverrides = stateOverrides,
                    BlockOverrides = blockOverrides,
                },
                cancellationToken: cancellationToken);

            if(!result.Success || result.Data.Length != 32)
            {
                return (false, null);
            }

            Span<byte> expectedResult = stackalloc byte[32];
            BinaryPrimitives.WriteUInt64BigEndian(expectedResult[24..], expected);
            return (result.Data.Span.SequenceEqual(expectedResult), null);
        }
        catch(RpcException ex)
        {
            return (false, ex.Message);
        }
    }
}
