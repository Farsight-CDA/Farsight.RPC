using EtherSharp.RPC.Middlewares;
using EtherSharp.RPC.Transport;

namespace Farsight.Rpc.Sdk.Evm;

internal sealed class FallbackRpcEndpoint(IRPCTransport transport, RatelimitMiddleware rateLimiter) : IAsyncDisposable
{
    private long _unavailableUntil;

    public IRPCTransport Transport { get; } = transport;
    public RatelimitMiddleware RateLimiter { get; } = rateLimiter;
    private bool IsInitialized { get; set; }

    // Not synchronized: a stale read only sends a request to a different endpoint
    public bool IsAvailable
        => IsInitialized && Environment.TickCount64 >= _unavailableUntil;

    // Not bound to the caller's token so a WebSocket endpoint keeps connecting after startup; disposing stops it.
    public async Task InitializeAsync()
    {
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
