using EtherSharp.RPC;
using EtherSharp.RPC.Transport;
using EtherSharp.Types;
using Farsight.Rpc.Sdk.Common.Extensions;
using Farsight.Rpc.Types.Evm;
using Microsoft.Extensions.Logging;

namespace Farsight.Rpc.Sdk.Evm;

// Sends every request once, to the first available endpoint. Retries are left to EvmRpcResiliencyMiddleware,
// whose next attempt goes to the next endpoint because the failure marked this one unavailable.
internal sealed class FallbackEvmRpcTransport(
    Func<CancellationToken, Task<FallbackRpcEndpoints>> loadEndpoints,
    TimeSpan requestTimeout,
    TimeSpan cooldown,
    string chain,
    string tag,
    ILoggerFactory? loggerFactory
) : IRPCTransport, IAsyncDisposable
{
    private readonly Func<CancellationToken, Task<FallbackRpcEndpoints>> _loadEndpoints = loadEndpoints;
    private readonly TimeSpan _requestTimeout = requestTimeout;
    private readonly TimeSpan _cooldown = cooldown;
    private readonly string _chain = chain;
    private readonly string _tag = tag;
    private readonly ILogger? _logger = loggerFactory?.CreateLogger<FallbackEvmRpcTransport>();
    private FallbackRpcEndpoints? _endpoints;

    private FallbackRpcEndpoints Endpoints
        => _endpoints ?? throw new InvalidOperationException("The transport is not initialized.");

    public bool SupportsSubscriptions => Endpoints.Subscription is not null;

    // EtherSharp attaches its handlers while the client is built, before the endpoints are loaded
    public event Action? OnConnectionEstablished;
    public event Action<Exception>? OnConnectionLost;
    public event Action<string, ReadOnlySpan<byte>>? OnSubscriptionMessage;

    // Returns once any endpoint is ready, so an unreachable WebSocket endpoint does not block startup.
    // Subscribing fails until the subscription endpoint is connected, just as it does while that endpoint reconnects.
    public async ValueTask InitializeAsync(CancellationToken cancellationToken = default)
    {
        _endpoints ??= await LoadEndpointsAsync(cancellationToken);
        var initializations = _endpoints.All.Select(static endpoint => endpoint.InitializeAsync()).ToArray();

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
        foreach(var endpoint in _endpoints?.All ?? [])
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
        var endpoint = context.Method switch
        {
            "eth_subscribe" or "eth_unsubscribe" when endpoints.Subscription is not null => endpoints.Subscription,
            // With every endpoint unavailable the first one is tried anyway, instead of failing without a request
            _ => endpoints.All.FirstOrDefault(static candidate => candidate.IsAvailable) ?? endpoints.All[0],
        };
        return endpoint.RateLimiter.HandleAsync(
            context,
            ct => SendToEndpointAsync(endpoint, endpoints.Classifier, context, args, send, ct),
            cancellationToken
        );
    }

    // The timeout starts after the rate limiter, so waiting on our own limit never counts against the endpoint.
    // It is needed because the middleware's attempt timeout reaches the transport as a plain cancellation.
    private async Task<RpcResult<TResult>> SendToEndpointAsync<TArgs, TResult>(
        FallbackRpcEndpoint endpoint,
        EvmRpcErrorClassifier classifier,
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
                && classifier.Classify(error) is { } failure
                && IsEndpointFailure(failure))
            {
                TakeOutOfRotation(endpoint, context.Method, failure);
            }

            return result;
        }
        catch(OperationCanceledException) when(timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            var timeout = new TimeoutException($"No response within {_requestTimeout.TotalSeconds:0.###}s");
            TakeOutOfRotation(endpoint, context.Method, new RpcFailure(RpcFailureKind.Timeout, timeout.Message));
            throw timeout;
        }
        catch(Exception ex) when(classifier.Classify(ex) is { } failure && IsEndpointFailure(failure))
        {
            TakeOutOfRotation(endpoint, context.Method, failure);
            throw;
        }
    }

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
