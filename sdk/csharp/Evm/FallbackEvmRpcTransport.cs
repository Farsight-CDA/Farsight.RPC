using EtherSharp.RPC;
using EtherSharp.RPC.Transport;
using EtherSharp.Types;
using Farsight.Rpc.Types.Evm;
using System.Collections.Immutable;

namespace Farsight.Rpc.Sdk.Evm;

// Sends every request once, to the first available endpoint. Retries are left to EvmRpcResiliencyMiddleware,
// whose next attempt goes to the next endpoint because the failure marked this one unavailable.
internal sealed class FallbackEvmRpcTransport(
    ImmutableArray<FallbackRpcEndpoint> endpoints,
    EvmRpcErrorClassifier classifier,
    TimeSpan requestTimeout,
    TimeSpan cooldown
) : IRPCTransport, IAsyncDisposable
{
    private readonly ImmutableArray<FallbackRpcEndpoint> _endpoints = endpoints.IsDefaultOrEmpty
        ? throw new ArgumentException("At least one endpoint is required.", nameof(endpoints))
        : endpoints;
    private readonly EvmRpcErrorClassifier _classifier = classifier;
    private readonly TimeSpan _requestTimeout = requestTimeout;
    private readonly TimeSpan _cooldown = cooldown;

    // Subscriptions live on one connection, so they all stay on the first endpoint that supports them.
    // Moving subscriptions between endpoints is deferred, see doc/evm-subscription-failover.md.
    private readonly FallbackRpcEndpoint? _subscriptionEndpoint = endpoints.FirstOrDefault(static endpoint => endpoint.Transport.SupportsSubscriptions);

    public bool SupportsSubscriptions => _subscriptionEndpoint is not null;

    public event Action? OnConnectionEstablished
    {
        add => _subscriptionEndpoint?.Transport.OnConnectionEstablished += value;
        remove => _subscriptionEndpoint?.Transport.OnConnectionEstablished -= value;
    }

    public event Action<Exception>? OnConnectionLost
    {
        add => _subscriptionEndpoint?.Transport.OnConnectionLost += value;
        remove => _subscriptionEndpoint?.Transport.OnConnectionLost -= value;
    }

    public event Action<string, ReadOnlySpan<byte>>? OnSubscriptionMessage
    {
        add => _subscriptionEndpoint?.Transport.OnSubscriptionMessage += value;
        remove => _subscriptionEndpoint?.Transport.OnSubscriptionMessage -= value;
    }

    // Returns once any endpoint is ready, so an unreachable WebSocket endpoint does not block startup.
    // Subscribing fails until the subscription endpoint is connected, just as it does while that endpoint reconnects.
    public async ValueTask InitializeAsync(CancellationToken cancellationToken = default)
    {
        var initializations = _endpoints.Select(static endpoint => endpoint.InitializeAsync()).ToArray();

        await foreach(var initialization in Task.WhenEach(initializations).WithCancellation(cancellationToken))
        {
            if(initialization.IsCompletedSuccessfully)
            {
                return;
            }
        }

        throw new AggregateException(
            "Every RPC endpoint failed to initialize.",
            initializations.Select(static initialization => initialization.Exception?.InnerException ?? new TaskCanceledException(initialization))
        );
    }

    public Task<RpcResult<TResult>> SendRpcRequestAsync<TResult>(
        string method,
        TargetHeight requiredBlockNumber,
        RpcRequestOptions requestOptions = default,
        CancellationToken cancellationToken = default
    ) => SendAsync(
        new RpcRequestContext(method, requiredBlockNumber, requestOptions),
        default(ValueTuple),
        static (transport, context, _, ct) => transport.SendRpcRequestAsync<TResult>(
            context.Method, context.RequiredBlockNumber, context.RequestOptions, ct
        ),
        cancellationToken
    );

    public Task<RpcResult<TResult>> SendRpcRequestAsync<T1, TResult>(
        string method,
        T1 t1,
        TargetHeight requiredBlockNumber,
        RpcRequestOptions requestOptions = default,
        CancellationToken cancellationToken = default
    ) => SendAsync(
        new RpcRequestContext(method, requiredBlockNumber, requestOptions),
        t1,
        static (transport, context, args, ct) => transport.SendRpcRequestAsync<T1, TResult>(
            context.Method, args, context.RequiredBlockNumber, context.RequestOptions, ct
        ),
        cancellationToken
    );

    public Task<RpcResult<TResult>> SendRpcRequestAsync<T1, T2, TResult>(
        string method,
        T1 t1,
        T2 t2,
        TargetHeight requiredBlockNumber,
        RpcRequestOptions requestOptions = default,
        CancellationToken cancellationToken = default
    ) => SendAsync(
        new RpcRequestContext(method, requiredBlockNumber, requestOptions),
        (t1, t2),
        static (transport, context, args, ct) => transport.SendRpcRequestAsync<T1, T2, TResult>(
            context.Method, args.t1, args.t2, context.RequiredBlockNumber, context.RequestOptions, ct
        ),
        cancellationToken
    );

    public Task<RpcResult<TResult>> SendRpcRequestAsync<T1, T2, T3, TResult>(
        string method,
        T1 t1,
        T2 t2,
        T3 t3,
        TargetHeight requiredBlockNumber,
        RpcRequestOptions requestOptions = default,
        CancellationToken cancellationToken = default
    ) => SendAsync(
        new RpcRequestContext(method, requiredBlockNumber, requestOptions),
        (t1, t2, t3),
        static (transport, context, args, ct) => transport.SendRpcRequestAsync<T1, T2, T3, TResult>(
            context.Method, args.t1, args.t2, args.t3, context.RequiredBlockNumber, context.RequestOptions, ct
        ),
        cancellationToken
    );

    public Task<RpcResult<TResult>> SendRpcRequestAsync<T1, T2, T3, T4, TResult>(
        string method,
        T1 t1,
        T2 t2,
        T3 t3,
        T4 t4,
        TargetHeight requiredBlockNumber,
        RpcRequestOptions requestOptions = default,
        CancellationToken cancellationToken = default
    ) => SendAsync(
        new RpcRequestContext(method, requiredBlockNumber, requestOptions),
        (t1, t2, t3, t4),
        static (transport, context, args, ct) => transport.SendRpcRequestAsync<T1, T2, T3, T4, TResult>(
            context.Method, args.t1, args.t2, args.t3, args.t4, context.RequiredBlockNumber, context.RequestOptions, ct
        ),
        cancellationToken
    );

    public async ValueTask DisposeAsync()
    {
        foreach(var endpoint in _endpoints)
        {
            await endpoint.DisposeAsync();
        }
    }

    private Task<RpcResult<TResult>> SendAsync<TArgs, TResult>(
        RpcRequestContext context,
        TArgs args,
        Func<IRPCTransport, RpcRequestContext, TArgs, CancellationToken, Task<RpcResult<TResult>>> send,
        CancellationToken cancellationToken
    )
    {
        var endpoint = context.Method switch
        {
            "eth_subscribe" or "eth_unsubscribe" when _subscriptionEndpoint is not null => _subscriptionEndpoint,
            // With every endpoint unavailable the first one is tried anyway, instead of failing without a request
            _ => _endpoints.FirstOrDefault(static candidate => candidate.IsAvailable) ?? _endpoints[0],
        };
        return endpoint.RateLimiter.HandleAsync(context, ct => SendToEndpointAsync(endpoint, context, args, send, ct), cancellationToken);
    }

    // The timeout starts after the rate limiter, so waiting on our own limit never counts against the endpoint.
    // It is needed because the middleware's attempt timeout reaches the transport as a plain cancellation.
    private async Task<RpcResult<TResult>> SendToEndpointAsync<TArgs, TResult>(
        FallbackRpcEndpoint endpoint,
        RpcRequestContext context,
        TArgs args,
        Func<IRPCTransport, RpcRequestContext, TArgs, CancellationToken, Task<RpcResult<TResult>>> send,
        CancellationToken cancellationToken
    )
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_requestTimeout);

        try
        {
            var result = await send(endpoint.Transport, context, args, timeoutCts.Token);
            if(result is RpcResult<TResult>.Error error
                && IsEndpointFailure(_classifier.Classify(error)))
            {
                endpoint.MarkUnavailable(_cooldown);
            }

            return result;
        }
        catch(OperationCanceledException) when(timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            endpoint.MarkUnavailable(_cooldown);
            throw new TimeoutException($"No response within {_requestTimeout.TotalSeconds:0.###}s");
        }
        catch(Exception ex) when(IsEndpointFailure(_classifier.Classify(ex)))
        {
            endpoint.MarkUnavailable(_cooldown);
            throw;
        }
    }

    // Hard overwhelms mean the request is too large, which another endpoint would not fix
    private static bool IsEndpointFailure(RpcFailure? failure)
        => failure?.Kind is RpcFailureKind.Transient or RpcFailureKind.SoftOverwhelmed or RpcFailureKind.Timeout;
}
