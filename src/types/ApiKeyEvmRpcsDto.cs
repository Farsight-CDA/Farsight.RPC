using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace Farsight.Rpc.Types;

public sealed record ApiKeyEvmRpcsDto
{
    public Dictionary<string, ImmutableArray<EvmRpcEndpointDto>> Rpcs { get; init; }
    public Dictionary<string, ImmutableArray<Uri>> PublicRpcs { get; init; }
    public PublicRpcsStatus PublicRpcsStatus { get; init; }
    public DateTimeOffset? PublicRpcsUpdatedAt { get; init; }
    public ImmutableArray<RpcProviderDto> Providers { get; init; }
    public ImmutableArray<RpcErrorGroupDto> ErrorGroups { get; init; }

    [JsonConstructor]
    public ApiKeyEvmRpcsDto(
        Dictionary<string, ImmutableArray<EvmRpcEndpointDto>> rpcs,
        Dictionary<string, ImmutableArray<Uri>> publicRpcs,
        PublicRpcsStatus publicRpcsStatus,
        DateTimeOffset? publicRpcsUpdatedAt,
        ImmutableArray<RpcProviderDto> providers,
        ImmutableArray<RpcErrorGroupDto> errorGroups)
    {
        Rpcs = rpcs;
        PublicRpcs = publicRpcs;
        PublicRpcsStatus = publicRpcsStatus;
        PublicRpcsUpdatedAt = publicRpcsUpdatedAt;
        Providers = providers;
        ErrorGroups = errorGroups;
    }
}
