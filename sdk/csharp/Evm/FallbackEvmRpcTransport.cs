using EtherSharp.RPC;
using EtherSharp.RPC.Transport;
using EtherSharp.Types;
using Farsight.Rpc.Sdk.Common.Extensions;
using Farsight.Rpc.Types.Evm;
using Microsoft.Extensions.Logging;

namespace Farsight.Rpc.Sdk.Evm;

// Sends each attempt to the first available endpoint and retries failures the classifier marks as retryable.
// A failed endpoint is taken out of rotation, so the next attempt goes to the next endpoint.
internal sealed class FallbackEvmRpcTransport(
    Func<CancellationToken, Task<FallbackRpcEndpoints>> loadEndpoints,
    TimeSpan requestTimeout,
    TimeSpan cooldown,
    string chain,
    string tag,
    int? maxConcurrentRequests,
    ILoggerFactory? loggerFactory
) : IRPCTransport, IAsyncDisposable
{
    private readonly Func<CancellationToken, Task<FallbackRpcEndpoints>> _loadEndpoints = loadEndpoints;
    private readonly TimeSpan _requestTimeout = requestTimeout;
    private readonly TimeSpan _cooldown = cooldown;
    private readonly string _chain = chain;
    private readonly string _tag = tag;
    private readonly SemaphoreSlim? _concurrencyLimiter = maxConcurrentRequests is int maxConcurrency
        ? new SemaphoreSlim(maxConcurrency, maxConcurrency)
        : null;
    private readonly ILogger? _logger = loggerFactory?.CreateLogger<FallbackEvmRpcTransport>();
    private bool _isInitialized;

    private FallbackRpcEndpoints Endpoints
    {
        get => field ?? throw new InvalidOperationException("The transport is not initialized.");
        set;
    }

    public bool SupportsSubscriptions => Endpoints.Subscription is not null;

    // EtherSharp attaches its handlers while the client is built, before the endpoints are loaded
    public event Action? OnConnectionEstablished;
    public event Action<Exception>? OnConnectionLost;
    public event Action<string, ReadOnlySpan<byte>>? OnSubscriptionMessage;

    // Returns once any endpoint is ready, so an unreachable WebSocket endpoint does not block startup.
    // Subscribing fails until the subscription endpoint is connected, just as it does while that endpoint reconnects.
    public async ValueTask InitializeAsync(CancellationToken cancellationToken = default)
    {
        if(!_isInitialized)
        {
            Endpoints = await LoadEndpointsAsync(cancellationToken);
            _isInitialized = true;
        }

        var initializations = Endpoints.All.Select(static endpoint => endpoint.InitializeAsync()).ToArray();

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
        if(!_isInitialized)
        {
            return;
        }

        foreach(var endpoint in Endpoints.All)
        {
            await endpoint.DisposeAsync();
        }
    }

    private async Task<FallbackRpcEndpoints> LoadEndpointsAsync(CancellationToken cancellationToken)
    {
        var endpoints = await _loadEndpoints(cancellationToken);
        if(endpoints.Subscription is { Transport: var transport })
        {
            transport.OnConnectionEstablished += () => OnConnectionEstablished?.Invoke();
            transport.OnConnectionLost += exception => OnConnectionLost?.Invoke(exception);
            transport.OnSubscriptionMessage += (subscriptionId, payload) => OnSubscriptionMessage?.Invoke(subscriptionId, payload);
        }

        return endpoints;
    }

    private Task<RpcResult<TResult>> SendAsync<TArgs, TResult>(
        RpcRequestContext context,
        TArgs args,
        Func<IRPCTransport, RpcRequestContext, TArgs, CancellationToken, Task<RpcResult<TResult>>> send,
        CancellationToken cancellationToken
    )
    {
        var endpoints = Endpoints;
        FallbackRpcEndpoint? endpoint = null;

        return endpoints.RetryPolicy.ExecuteAsync(
            context.Method,
            async ct =>
            {
                // Limits attempts instead of requests, so requests waiting to retry do not hold a slot
                if(_concurrencyLimiter is not null)
                {
                    await _concurrencyLimiter.WaitAsync(ct);
                }

                try
                {
                    endpoint = SelectEndpoint(endpoints, context.Method);
                    // The timeout starts after the rate limiter, so waiting on our own limit never counts against the endpoint
                    return await endpoint.RateLimiter.HandleAsync(
                        context,
                        async rateLimitedCt =>
                        {
                            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(rateLimitedCt);
                            timeoutCts.CancelAfter(_requestTimeout);
                            return await send(endpoint.Transport, context, args, timeoutCts.Token);
                        },
                        ct
                    );
                }
                finally
                {
                    _ = _concurrencyLimiter?.Release();
                }
            },
            failure =>
            {
                if(endpoint is not null && IsEndpointFailure(failure))
                {
                    TakeOutOfRotation(endpoint, context.Method, failure);
                }
            },
            cancellationToken
        );
    }

    private static FallbackRpcEndpoint SelectEndpoint(FallbackRpcEndpoints endpoints, string method)
        => method switch
        {
            "eth_subscribe" or "eth_unsubscribe" when endpoints.Subscription is not null => endpoints.Subscription,
            // With every endpoint unavailable the first one is tried anyway, instead of failing without a request
            _ => endpoints.All.FirstOrDefault(static candidate => candidate.IsAvailable) ?? endpoints.All[0],
        };

    // Hard overwhelms mean the request is too large, which another endpoint would not fix
    private static bool IsEndpointFailure(RpcFailure failure)
        => failure.Kind is RpcFailureKind.Transient or RpcFailureKind.SoftOverwhelmed or RpcFailureKind.Timeout;

    private void TakeOutOfRotation(FallbackRpcEndpoint endpoint, string method, RpcFailure failure)
    {
        endpoint.MarkUnavailable(_cooldown);
        _logger?.FallbackTransport.EndpointUnavailable(
            endpoint.Rpc.Provider.Name,
            endpoint.Rpc.Id,
            endpoint.Rpc.Order,
            _tag,
            _chain,
            _cooldown.TotalSeconds,
            method,
            failure.Kind,
            failure.Reason
        );
    }
}
