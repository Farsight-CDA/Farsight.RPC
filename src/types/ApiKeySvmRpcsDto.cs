using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace Farsight.Rpc.Types;

public sealed record ApiKeySvmRpcsDto
{
    public Dictionary<string, ImmutableArray<SvmRpcEndpointDto>> Rpcs { get; init; }
    public ImmutableArray<RpcProviderDto> Providers { get; init; }

    [JsonConstructor]
    public ApiKeySvmRpcsDto(
        Dictionary<string, ImmutableArray<SvmRpcEndpointDto>> rpcs,
        ImmutableArray<RpcProviderDto> providers)
    {
        Rpcs = rpcs;
        Providers = providers;
    }
}
