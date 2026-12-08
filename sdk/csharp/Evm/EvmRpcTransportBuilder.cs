using EtherSharp.RPC;
using EtherSharp.RPC.Transport;

namespace Farsight.Rpc.Sdk.Evm;

/// <summary>
/// Configures an EVM RPC transport that routes requests across one or more RPC tags.
/// </summary>
public sealed class EvmRpcTransportBuilder
{
    private readonly Func<string, int?, IRPCTransport> _createTransport;
    private readonly HashSet<string> _tagNames = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly List<IRPCTransport> _transports = [];
    private IRPCTransport? _subscriptionsTransport;
    private Func<RpcRequestContext, EvmRpcTag>? _router;
    private bool _isBuilt;

    internal EvmRpcTransportBuilder(Func<string, int?, IRPCTransport> createTransport)
    {
        _createTransport = createTransport;
    }

    /// <summary>
    /// Registers an RPC tag and returns a handle that can be passed to routing and subscription configuration methods.
    /// </summary>
    /// <param name="tag">The RPC tag that selects endpoints for this transport.</param>
    /// <param name="maxConcurrentRequests">The maximum number of requests sent concurrently for this tag, or <see langword="null"/> for no limit.</param>
    public EvmRpcTag AddTag(string tag, int? maxConcurrentRequests = null)
    {
        ThrowIfBuilt();
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        if(maxConcurrentRequests is int maxConcurrency)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxConcurrency, nameof(maxConcurrentRequests));
        }

        if(!_tagNames.Add(tag))
        {
            throw new ArgumentException($"RPC tag '{tag}' has already been added.", nameof(tag));
        }

        var transport = _createTransport(tag, maxConcurrentRequests);
        _transports.Add(transport);
        return new EvmRpcTag(transport);
    }

    /// <summary>
    /// Designates the tag whose transport handles WebSocket subscriptions, connection events, and <c>eth_subscribe</c>/<c>eth_unsubscribe</c> requests.
    /// </summary>
    public EvmRpcTransportBuilder WithSubscriptionsTag(EvmRpcTag tag)
    {
        ThrowIfBuilt();
        _subscriptionsTransport = tag.Transport ?? throw new ArgumentException("The provided EvmRpcTag is uninitialized.", nameof(tag));
        return this;
    }

    /// <summary>
    /// Routes each non-subscription request using the provided selector function.
    /// </summary>
    public EvmRpcTransportBuilder RouteBy(Func<RpcRequestContext, EvmRpcTag> router)
    {
        ThrowIfBuilt();
        ArgumentNullException.ThrowIfNull(router);
        _router = router;
        return this;
    }

    internal IRPCTransport Build()
    {
        ThrowIfBuilt();
        if(_transports.Count == 0)
        {
            throw new InvalidOperationException("At least one RPC tag must be added.");
        }

        if(_router is null)
        {
            throw new InvalidOperationException("A route must be configured using RouteBy.");
        }

        _isBuilt = true;
        return new RoutedEvmRpcTransport([.. _transports], _router, _subscriptionsTransport);
    }

    private void ThrowIfBuilt()
    {
        if(_isBuilt)
        {
            throw new InvalidOperationException("The EVM RPC transport builder has already been built.");
        }
    }
}
