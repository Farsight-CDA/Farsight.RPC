using EtherSharp.RPC;
using EtherSharp.RPC.Transport;
using EtherSharp.Types;
using Farsight.Chains;
using Farsight.Rpc.Sdk.Client;
using Farsight.Rpc.Sdk.Common.Extensions;
using Farsight.Rpc.Types.Evm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Farsight.Rpc.Sdk.Evm;

// Sends each attempt to the first available endpoint and retries failures the classifier marks as retryable.
// A failed endpoint is taken out of rotation, so the next attempt goes to the next endpoint.
internal sealed class FallbackEvmRpcTransport(
    EvmRpcPool pool,
    EvmRpcResiliencyOptions resiliencyOptions,
    IServiceProvider serviceProvider,
    TimeSpan cooldown,
    EvmChainMetadata chain,
    string tag,
    int? maxConcurrentRequests
) : IRPCTransport, IAsyncDisposable
{
    private readonly TimeSpan _cooldown = cooldown;
    private readonly string _tag = tag;
    private readonly SemaphoreSlim? _concurrencyLimiter = maxConcurrentRequests is int maxConcurrency
        ? new SemaphoreSlim(maxConcurrency, maxConcurrency)
        : null;
    private readonly ILogger? _logger = serviceProvider.GetService<ILoggerFactory>()?.CreateLogger<FallbackEvmRpcTransport>();
    private readonly CancellationTokenSource _disposeCts = new CancellationTokenSource();
    private readonly Lock _eventLock = new Lock();
    private (FallbackRpcEndpoint Endpoint, CancellationTokenSource Lifetime)? _connection;
    private TaskCompletionSource<(FallbackRpcEndpoint Endpoint, CancellationToken Lost)>? _waitingForConnection;
    private (EvmRpcErrorClassifier Classifier, EvmRpcRetryPolicy Policy) _retry;

    public EvmChainMetadata Chain { get; } = chain;
    public CancellationToken Disposed => _disposeCts.Token;
    public bool SupportsSubscriptions => pool.GetSubscription(this) is not null;

    public event Action? OnConnectionEstablished;
    public event Action<Exception>? OnConnectionLost;
    public event Action<string, ReadOnlySpan<byte>>? OnSubscriptionMessage;

    public ValueTask InitializeAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Disposed.IsCancellationRequested, this);
        return pool.RegisterAsync(this, resiliencyOptions.RequestTimeout, cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        _disposeCts.Cancel();
        return pool.UnregisterAsync(this);
    }

    public void ValidateTag(ImmutableArray<EvmRpcEndpoint> rpcs)
    {
        if(!rpcs.Any(endpoint => endpoint.HasTag(_tag)))
        {
            throw new InvalidOperationException($"No RPC endpoint of {Chain.Name} carries the tag '{_tag}'.");
        }
    }

    // Called under the pool lock. In-flight requests keep the policy they acquired.
    public EvmRpcRetryPolicy GetRetryPolicy(EvmRpcErrorClassifier classifier)
    {
        if(_retry.Classifier != classifier)
        {
            _retry = (classifier, new EvmRpcRetryPolicy(Chain.Name, classifier, resiliencyOptions, _logger, serviceProvider.GetService<IMeterFactory>()));
        }

        return _retry.Policy;
    }

    public FallbackRpcEndpoints CreateEndpoints(ApiKeyEvmRpcs state, ImmutableArray<EvmRpcEndpoint> rpcs)
    {
        ValidateTag(rpcs);
        var endpoints = rpcs
            .Where(endpoint => endpoint.HasTag(_tag))
            .OrderBy(static endpoint => endpoint.Order)
            .Select(endpoint => new FallbackRpcEndpoint(endpoint, CreateTransport(endpoint), state.GetRateLimiter(endpoint)))
            .ToImmutableArray();

        return new FallbackRpcEndpoints(endpoints, this);
    }

    private IRPCTransport CreateTransport(EvmRpcEndpoint endpoint)
    {
        TagList tags = [
            new KeyValuePair<string, object?>("provider", endpoint.Provider.Name),
            new KeyValuePair<string, object?>("tag", _tag)
        ];

        return endpoint.Address.Scheme is "ws" or "wss"
            ? new WssJsonRpcTransport(endpoint.Address, resiliencyOptions.RequestTimeout, serviceProvider, tags)
            : new HttpJsonRpcTransport(endpoint.Address, serviceProvider, tags);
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

    // Both socket events and configuration changes can change the active connection.
    // Always read it from the same configuration as the next eth_subscribe request.
    public void UpdateConnection(Exception? error = null)
    {
        lock(_eventLock)
        {
            ReportConnection(pool.GetSubscription(this), error);
        }
    }

    private void ReportConnection(FallbackRpcEndpoint? current, Exception? error)
    {
        var connected = current?.IsConnected == true ? current : null;
        if(_connection?.Endpoint == connected)
        {
            return;
        }

        if(_connection is { } previous)
        {
            using var lifetime = previous.Lifetime;
            _connection = null;
            var reason = error ?? new IOException("The RPC subscription endpoint has changed.");
            Notify(OnConnectionLost, handler => handler(reason));
            // EtherSharp must see the loss before its pending installation fails.
            lifetime.Cancel();
        }

        if(connected is not null)
        {
            var lifetime = new CancellationTokenSource();
            _connection = (connected, lifetime);
            _waitingForConnection?.SetResult((connected, lifetime.Token));
            _waitingForConnection = null;
            Notify(OnConnectionEstablished, static handler => handler());
        }
    }

    private ValueTask<(FallbackRpcEndpoint Endpoint, CancellationToken Lost)> GetConnectionAsync(bool wait, CancellationToken ct)
    {
        lock(_eventLock)
        {
            if(_connection is { } current)
            {
                return ValueTask.FromResult((current.Endpoint, current.Lifetime.Token));
            }

            // An unsubscribe id belongs to the old socket and must never be sent on the next one.
            if(!wait || !SupportsSubscriptions)
            {
                throw new InvalidOperationException("No subscription connection is available.");
            }

            _waitingForConnection ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
            return new(_waitingForConnection.Task.WaitAsync(resiliencyOptions.RequestTimeout, ct));
        }
    }

    private void Notify<T>(T? handlers, Action<T> invoke) where T : Delegate
    {
        foreach(var handler in Delegate.EnumerateInvocationList(handlers))
        {
            try
            {
                invoke(handler);
            }
            catch(Exception ex)
            {
                _logger?.FallbackTransport.EventHandlerFailed(ex);
            }
        }
    }

    public void SubscriptionMessage(FallbackRpcEndpoint source, string id, ReadOnlySpan<byte> payload)
    {
        lock(_eventLock)
        {
            if(pool.GetSubscription(this) != source)
            {
                return;
            }

            // A message can arrive after publication but before the pool has notified this tag.
            ReportConnection(source, null);
            foreach(var handler in Delegate.EnumerateInvocationList(OnSubscriptionMessage))
            {
                try
                {
                    handler(id, payload);
                }
                catch(Exception ex)
                {
                    _logger?.FallbackTransport.EventHandlerFailed(ex);
                }
            }
        }
    }

    private async Task<RpcResult<TResult>> SendAsync<TArgs, TResult>(
        RpcRequestContext context,
        TArgs args,
        Func<IRPCTransport, RpcRequestContext, TArgs, CancellationToken, Task<RpcResult<TResult>>> send,
        CancellationToken cancellationToken
    )
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, Disposed, pool.Stopping);
        // Wait before acquiring endpoints so a refresh can replace an unreachable first socket.
        var (subscription, lost) = context.Method is "eth_subscribe" or "eth_unsubscribe"
            ? await GetConnectionAsync(context.Method == "eth_subscribe", cts.Token)
            : default;
        using var registration = subscription is null ? default : lost.Register(cts.Cancel);
        var (endpoints, retryPolicy) = pool.Acquire(this);
        FallbackRpcEndpoint? endpoint = null;
        try
        {
            return subscription is not null && subscription != endpoints.Subscription
                ? throw new InvalidOperationException("The subscription endpoint changed before dispatch.")
                : await retryPolicy.ExecuteAsync(context.Method, AttemptAsync, OnFailure, cts.Token);
        }
        finally
        {
            endpoints.Release();
        }

        async Task<RpcResult<TResult>> AttemptAsync(CancellationToken ct)
        {
            // Limits attempts instead of requests, so requests waiting to retry do not hold a slot
            if(_concurrencyLimiter is not null)
            {
                await _concurrencyLimiter.WaitAsync(ct);
            }

            try
            {
                endpoint = subscription ?? endpoints.All.FirstOrDefault(static candidate => candidate.IsAvailable) ?? endpoints.All[0];
                // The timeout starts after the rate limiter, so waiting on our own limit never counts against the endpoint
                return await endpoint.RateLimiter.HandleAsync(
                    context,
                    async rateLimitedCt =>
                    {
                        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(rateLimitedCt);
                        timeoutCts.CancelAfter(resiliencyOptions.RequestTimeout);
                        return await send(endpoint.Transport, context, args, timeoutCts.Token);
                    },
                    ct
                );
            }
            finally
            {
                _ = _concurrencyLimiter?.Release();
            }
        }

        void OnFailure(RpcFailure failure)
        {
            if(endpoint is not null && IsEndpointFailure(failure))
            {
                TakeOutOfRotation(endpoint, context.Method, failure);
            }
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
            Chain.Name,
            _cooldown.TotalSeconds,
            method,
            failure.Kind,
            failure.Reason
        );
    }
}
