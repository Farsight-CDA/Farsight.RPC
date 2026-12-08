using EtherSharp.RPC;
using EtherSharp.RPC.Transport;
using EtherSharp.Types;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;

namespace Farsight.Rpc.Sdk.Evm;

// Dispatches each request to the transport returned by the routing function, short-circuiting subscriptions to the configured subscriptions transport.
internal sealed class RoutedEvmRpcTransport(
    IRPCTransport[] transports,
    Func<RpcRequestContext, EvmRpcTag> router,
    IRPCTransport? subscriptionsTransport
) : IRPCTransport, IAsyncDisposable
{
    private readonly IRPCTransport[] _transports = transports;
    private readonly Func<RpcRequestContext, EvmRpcTag> _router = router;
    private readonly IRPCTransport? _subscriptionsTransport = subscriptionsTransport;

    public bool SupportsSubscriptions => _subscriptionsTransport?.SupportsSubscriptions ?? false;

    public event Action? OnConnectionEstablished
    {
        add => _subscriptionsTransport?.OnConnectionEstablished += value;
        remove => _subscriptionsTransport?.OnConnectionEstablished -= value;
    }
    public event Action<Exception>? OnConnectionLost
    {
        add => _subscriptionsTransport?.OnConnectionLost += value;
        remove => _subscriptionsTransport?.OnConnectionLost -= value;
    }
    public event Action<string, ReadOnlySpan<byte>>? OnSubscriptionMessage
    {
        add => _subscriptionsTransport?.OnSubscriptionMessage += value;
        remove => _subscriptionsTransport?.OnSubscriptionMessage -= value;
    }

    public ValueTask InitializeAsync(CancellationToken cancellationToken = default)
        => new ValueTask(Task.WhenAll(_transports.Select(transport => transport.InitializeAsync(cancellationToken).AsTask())));

    public Task<RpcResult<TResult>> SendRpcRequestAsync<TResult>(
        string method,
        TargetHeight requiredBlockNumber,
        RpcRequestOptions requestOptions = default,
        CancellationToken cancellationToken = default
    ) => GetTransport(method, requiredBlockNumber, requestOptions).SendRpcRequestAsync<TResult>(
        method, requiredBlockNumber, requestOptions, cancellationToken
    );

    public Task<RpcResult<TResult>> SendRpcRequestAsync<T1, TResult>(
        string method,
        T1 param1,
        TargetHeight requiredBlockNumber,
        RpcRequestOptions requestOptions = default,
        CancellationToken cancellationToken = default
    ) => GetTransport(method, requiredBlockNumber, requestOptions).SendRpcRequestAsync<T1, TResult>(
        method, param1, requiredBlockNumber, requestOptions, cancellationToken
    );

    public Task<RpcResult<TResult>> SendRpcRequestAsync<T1, T2, TResult>(
        string method,
        T1 param1,
        T2 param2,
        TargetHeight requiredBlockNumber,
        RpcRequestOptions requestOptions = default,
        CancellationToken cancellationToken = default
    ) => GetTransport(method, requiredBlockNumber, requestOptions).SendRpcRequestAsync<T1, T2, TResult>(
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
    ) => GetTransport(method, requiredBlockNumber, requestOptions).SendRpcRequestAsync<T1, T2, T3, TResult>(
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
    ) => GetTransport(method, requiredBlockNumber, requestOptions).SendRpcRequestAsync<T1, T2, T3, T4, TResult>(
        method, param1, param2, param3, param4, requiredBlockNumber, requestOptions, cancellationToken
    );

    public async ValueTask DisposeAsync()
    {
        List<Exception>? exceptions = null;

        foreach(var transport in _transports)
        {
            try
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
            catch(Exception ex)
            {
                exceptions ??= [];
                exceptions.Add(ex);
            }
        }

        if(exceptions is { Count: 1 })
        {
            ExceptionDispatchInfo.Throw(exceptions[0]);
        }
        else if(exceptions is { Count: > 1 })
        {
            throw new AggregateException(exceptions);
        }
    }

    private IRPCTransport GetTransport(string method, TargetHeight requiredBlockNumber, RpcRequestOptions requestOptions)
        => _subscriptionsTransport is not null && method is "eth_subscribe" or "eth_unsubscribe"
            ? _subscriptionsTransport
            : _router(new RpcRequestContext(method, requiredBlockNumber, requestOptions)).Transport
                ?? throw new InvalidOperationException("The EVM RPC routing function returned an uninitialized EvmRpcTag.");
}
