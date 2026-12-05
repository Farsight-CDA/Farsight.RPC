using Farsight.Rpc.Types.Evm;
using System.Collections.Immutable;

namespace Farsight.Rpc.Sdk.Evm;

// The endpoints of a fallback transport in order of preference, and the retry policy for requests to them
internal sealed class FallbackRpcEndpoints
{
    public ImmutableArray<FallbackRpcEndpoint> All { get; }
    public EvmRpcRetryPolicy RetryPolicy { get; }

    // Subscriptions live on one connection, so they all stay on the first endpoint that supports them.
    // Moving subscriptions between endpoints is deferred, see doc/evm-subscription-failover.md.
    public FallbackRpcEndpoint? Subscription { get; }

    public FallbackRpcEndpoints(ImmutableArray<FallbackRpcEndpoint> all, EvmRpcRetryPolicy retryPolicy)
    {
        if(all.IsDefaultOrEmpty)
        {
            throw new ArgumentException("At least one endpoint is required.", nameof(all));
        }

        All = all;
        RetryPolicy = retryPolicy;
        Subscription = all.FirstOrDefault(static endpoint => endpoint.Transport.SupportsSubscriptions);
    }
}
