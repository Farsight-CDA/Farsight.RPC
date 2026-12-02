using Farsight.Rpc.Types.Evm;
using System.Collections.Immutable;

namespace Farsight.Rpc.Sdk.Evm;

// The endpoints of a fallback transport in order of preference, and the classifier for their errors
internal sealed class FallbackRpcEndpoints
{
    public ImmutableArray<FallbackRpcEndpoint> All { get; }
    public EvmRpcErrorClassifier Classifier { get; }

    // Subscriptions live on one connection, so they all stay on the first endpoint that supports them.
    // Moving subscriptions between endpoints is deferred, see doc/evm-subscription-failover.md.
    public FallbackRpcEndpoint? Subscription { get; }

    public FallbackRpcEndpoints(ImmutableArray<FallbackRpcEndpoint> all, EvmRpcErrorClassifier classifier)
    {
        if(all.IsDefaultOrEmpty)
        {
            throw new ArgumentException("At least one endpoint is required.", nameof(all));
        }

        All = all;
        Classifier = classifier;
        Subscription = all.FirstOrDefault(static endpoint => endpoint.Transport.SupportsSubscriptions);
    }
}
