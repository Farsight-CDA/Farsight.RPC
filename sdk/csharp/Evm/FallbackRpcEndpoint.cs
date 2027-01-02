using EtherSharp.RPC.Middlewares;
using EtherSharp.RPC.Transport;
using Farsight.Rpc.Sdk.Client;

namespace Farsight.Rpc.Sdk.Evm;

internal sealed class FallbackRpcEndpoint(EvmRpcEndpoint rpc, IRPCTransport transport, RatelimitMiddleware rateLimiter) : IAsyncDisposable
{
    private long _unavailableUntil;
    private FallbackEvmRpcTransport? _subscriber;

    public EvmRpcEndpoint Rpc { get; } = rpc;
    public IRPCTransport Transport { get; } = transport;
    public RatelimitMiddleware RateLimiter { get; } = rateLimiter;
    public Task Initialization { get; private set; } = Task.CompletedTask;
    public bool IsConnected { get; private set; } = !transport.SupportsSubscriptions;

    // Not synchronized: a stale read only sends a request to a different endpoint
    public bool IsAvailable
        => IsConnected && Environment.TickCount64 >= _unavailableUntil;

    // Not bound to the caller's token so a WebSocket endpoint keeps connecting after startup; disposing stops it.
    public void Start(FallbackEvmRpcTransport? subscriber)
    {
        if(Transport.SupportsSubscriptions)
        {
            _subscriber = subscriber;
            Transport.OnConnectionLost += ConnectionChanged;
            Transport.OnConnectionEstablished += () => ConnectionChanged(null);
            Transport.OnSubscriptionMessage += (id, payload) => _subscriber?.SubscriptionMessage(this, id, payload);
        }

        Initialization = Transport.InitializeAsync(CancellationToken.None).AsTask();
    }

    private void ConnectionChanged(Exception? error)
    {
        IsConnected = error is null;
        _subscriber?.UpdateConnection(error);
    }

    public void MarkUnavailable(TimeSpan duration)
        => _unavailableUntil = Environment.TickCount64 + (long) duration.TotalMilliseconds;

    public async ValueTask DisposeAsync()
    {
        _subscriber = null;
        switch(Transport)
        {
            case IAsyncDisposable asyncDisposable:
                await asyncDisposable.DisposeAsync();
                break;
            case IDisposable disposable:
                disposable.Dispose();
                break;
        }

        await Initialization.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }
}
