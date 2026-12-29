using EtherSharp.RPC.Middlewares;
using EtherSharp.RPC.Transport;
using Farsight.Rpc.Sdk.Client;

namespace Farsight.Rpc.Sdk.Evm;

internal sealed class FallbackRpcEndpoint(EvmRpcEndpoint rpc, IRPCTransport transport, RatelimitMiddleware rateLimiter) : IAsyncDisposable
{
    private long _unavailableUntil;

    public EvmRpcEndpoint Rpc { get; } = rpc;
    public IRPCTransport Transport { get; } = transport;
    public RatelimitMiddleware RateLimiter { get; } = rateLimiter;
    private bool IsInitialized { get; set; }
    private bool IsConnected { get; set; } = true;

    // Not synchronized: a stale read only sends a request to a different endpoint
    public bool IsAvailable
        => IsInitialized && IsConnected && Environment.TickCount64 >= _unavailableUntil;

    // Not bound to the caller's token so a WebSocket endpoint keeps connecting after startup; disposing stops it.
    public async Task InitializeAsync()
    {
        // Only WebSocket transports raise these. While reconnecting they fail every request without reaching the node.
        Transport.OnConnectionLost += _ => IsConnected = false;
        Transport.OnConnectionEstablished += () => IsConnected = true;

        await Transport.InitializeAsync(CancellationToken.None);
        IsInitialized = true;
    }

    public void MarkUnavailable(TimeSpan duration)
        => _unavailableUntil = Environment.TickCount64 + (long) duration.TotalMilliseconds;

    public async ValueTask DisposeAsync()
    {
        switch(Transport)
        {
            case IAsyncDisposable asyncDisposable:
                await asyncDisposable.DisposeAsync();
                break;
            case IDisposable disposable:
                disposable.Dispose();
                break;
        }
    }
}
