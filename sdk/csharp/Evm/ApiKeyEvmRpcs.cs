using EtherSharp.RPC.Middlewares;
using EtherSharp.RPC.Transport;
using Farsight.Chains;
using Farsight.Rpc.Sdk.Client;
using Farsight.Rpc.Types.Evm;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Diagnostics;
using static Farsight.Rpc.Sdk.Client.IFarsightRpcClient;

namespace Farsight.Rpc.Sdk.Evm;

internal sealed class ApiKeyEvmRpcs(GetRpcsResult.Success rpcs) : IDisposable
{
    private readonly FrozenDictionary<ChainMetadata, ImmutableArray<RpcEndpoint>> _rpcs = rpcs.Rpcs.ToFrozenDictionary();
    private readonly FrozenDictionary<Guid, RatelimitMiddleware> _rateLimiters = rpcs.Providers.ToFrozenDictionary(
        static provider => provider.Id,
        static provider => new RatelimitMiddleware(TimeSpan.FromSeconds(1), provider.RateLimit)
    );

    private readonly EvmRpcErrorClassifier _classifier = new EvmRpcErrorClassifier(rpcs.ErrorGroups);

    public FallbackRpcEndpoints CreateEndpoints(ChainMetadata chain, string tag, TimeSpan requestTimeout, IServiceProvider serviceProvider)
    {
        var endpoints = _rpcs.GetValueOrDefault(chain, [])
            .Where(endpoint => endpoint.HasTag(tag))
            .OrderBy(static endpoint => endpoint.Order)
            .Select(endpoint => new FallbackRpcEndpoint(
                endpoint,
                CreateTransport(endpoint, tag, requestTimeout, serviceProvider),
                _rateLimiters[endpoint.Provider.Id]
            ))
            .ToImmutableArray();

        return endpoints.IsEmpty
            ? throw new InvalidOperationException($"No RPC endpoint of {chain.Name} carries the tag '{tag}'.")
            : new FallbackRpcEndpoints(endpoints, _classifier);
    }

    public void Dispose()
    {
        foreach(var rateLimiter in _rateLimiters.Values)
        {
            rateLimiter.Dispose();
        }
    }

    private static IRPCTransport CreateTransport(RpcEndpoint endpoint, string tag, TimeSpan requestTimeout, IServiceProvider serviceProvider)
    {
        TagList tags = [
            new KeyValuePair<string, object?>("provider", endpoint.Provider.Name),
            new KeyValuePair<string, object?>("tag", tag)
        ];

        return endpoint.Address.Scheme is "ws" or "wss"
            ? new WssJsonRpcTransport(endpoint.Address, requestTimeout, serviceProvider, tags)
            : new HttpJsonRpcTransport(endpoint.Address, serviceProvider, tags);
    }
}
