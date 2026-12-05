using EtherSharp.RPC;
using EtherSharp.RPC.Transport;
using EtherSharp.Types;

namespace Farsight.Rpc.Sdk.Evm;

// Sends each request to the transport of its EvmRpcRole. Subscriptions and connection events come from the realtime transport.
internal sealed class RealtimeArchiveEvmRpcTransport(IRPCTransport realtimeTransport, IRPCTransport archiveTransport) : IRPCTransport, IAsyncDisposable
{
    private readonly IRPCTransport _realtimeTransport = realtimeTransport;
    private readonly IRPCTransport _archiveTransport = archiveTransport;

    public bool SupportsSubscriptions => _realtimeTransport.SupportsSubscriptions;

    public event Action? OnConnectionEstablished
    {
        add => _realtimeTransport.OnConnectionEstablished += value;
        remove => _realtimeTransport.OnConnectionEstablished -= value;
    }
    public event Action<Exception>? OnConnectionLost
    {
        add => _realtimeTransport.OnConnectionLost += value;
        remove => _realtimeTransport.OnConnectionLost -= value;
    }
    public event Action<string, ReadOnlySpan<byte>>? OnSubscriptionMessage
    {
        add => _realtimeTransport.OnSubscriptionMessage += value;
        remove => _realtimeTransport.OnSubscriptionMessage -= value;
    }

    public async ValueTask InitializeAsync(CancellationToken cancellationToken = default)
        => await Task.WhenAll(
            _realtimeTransport.InitializeAsync(cancellationToken).AsTask(),
            _archiveTransport.InitializeAsync(cancellationToken).AsTask()
        );

    public Task<RpcResult<TResult>> SendRpcRequestAsync<TResult>(
        string method,
        TargetHeight requiredBlockNumber,
        RpcRequestOptions requestOptions = default,
        CancellationToken cancellationToken = default
    ) => GetTransport(requestOptions).SendRpcRequestAsync<TResult>(method, requiredBlockNumber, requestOptions, cancellationToken);

    public Task<RpcResult<TResult>> SendRpcRequestAsync<T1, TResult>(
        string method,
        T1 param1,
        TargetHeight requiredBlockNumber,
        RpcRequestOptions requestOptions = default,
        CancellationToken cancellationToken = default
    ) => GetTransport(requestOptions).SendRpcRequestAsync<T1, TResult>(method, param1, requiredBlockNumber, requestOptions, cancellationToken);

    public Task<RpcResult<TResult>> SendRpcRequestAsync<T1, T2, TResult>(
        string method,
        T1 param1,
        T2 param2,
        TargetHeight requiredBlockNumber,
        RpcRequestOptions requestOptions = default,
        CancellationToken cancellationToken = default
    ) => GetTransport(requestOptions).SendRpcRequestAsync<T1, T2, TResult>(
        method, param1, param2, requiredBlockNumber, requestOptions, cancellationToken
    );

    public Task<RpcResult<TResult>> SendRpcRequestAsync<T1, T2, T3, TResult>(
        string method,
        T1 param1,
        T2 param2,
        T3 param3,
        TargetHeight requiredBlockNumber,
        RpcRequestOptions requestOptions = default,
        CancellationToken cancellationToken = default
    ) => GetTransport(requestOptions).SendRpcRequestAsync<T1, T2, T3, TResult>(
        method, param1, param2, param3, requiredBlockNumber, requestOptions, cancellationToken
    );

    public Task<RpcResult<TResult>> SendRpcRequestAsync<T1, T2, T3, T4, TResult>(
        string method,
        T1 param1,
        T2 param2,
        T3 param3,
        T4 param4,
        TargetHeight requiredBlockNumber,
        RpcRequestOptions requestOptions = default,
        CancellationToken cancellationToken = default
    ) => GetTransport(requestOptions).SendRpcRequestAsync<T1, T2, T3, T4, TResult>(
        method, param1, param2, param3, param4, requiredBlockNumber, requestOptions, cancellationToken
    );

    public async ValueTask DisposeAsync()
    {
        try
        {
            await DisposeTransportAsync(_realtimeTransport);
        }
        finally
        {
            await DisposeTransportAsync(_archiveTransport);
        }
    }

    private IRPCTransport GetTransport(RpcRequestOptions requestOptions)
        => requestOptions.GetEvmRole() switch
        {
            EvmRpcRole.Realtime => _realtimeTransport,
            EvmRpcRole.Archive => _archiveTransport,
            var role => throw new ArgumentOutOfRangeException(nameof(requestOptions), role, "Unknown EVM RPC role.")
        };

    private static async ValueTask DisposeTransportAsync(IRPCTransport transport)
    {
        if(transport is IAsyncDisposable asyncDisposable)
        {
            await asyncDisposable.DisposeAsync();
        }
        else if(transport is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }
}
