using System.Collections.Immutable;

namespace Farsight.Rpc.Sdk.Evm;

// The endpoints of a fallback transport in order of preference.
internal sealed class FallbackRpcEndpoints : IAsyncDisposable
{
    // One reference belongs to the transport, one to each request including all of its retries.
    private readonly TaskCompletionSource _drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _references = 1;

    public ImmutableArray<FallbackRpcEndpoint> All { get; }

    // Subscriptions live on one connection, so they all stay on the first endpoint that supports them.
    // Moving subscriptions between endpoints is deferred, see doc/evm-subscription-failover.md.
    public FallbackRpcEndpoint? Subscription { get; }

    public FallbackRpcEndpoints(ImmutableArray<FallbackRpcEndpoint> all, FallbackEvmRpcTransport transport)
    {
        if(all.IsDefaultOrEmpty)
        {
            throw new ArgumentException("At least one endpoint is required.", nameof(all));
        }

        All = all;
        Subscription = all.FirstOrDefault(static endpoint => endpoint.Transport.SupportsSubscriptions);
        foreach(var endpoint in all)
        {
            endpoint.Start(endpoint == Subscription ? transport : null);
        }
    }

    public void AddReference()
        => _ = Interlocked.Increment(ref _references);

    public void Release()
    {
        if(Interlocked.Decrement(ref _references) == 0)
        {
            _drained.SetResult();
        }
    }

    public async ValueTask DisposeAsync()
    {
        Release();
        await _drained.Task;
        await Task.WhenAll(All.Select(static endpoint => endpoint.DisposeAsync().AsTask()));
    }
}
