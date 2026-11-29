using Farsight.Rpc.Types;
using System.Collections.Immutable;

namespace Farsight.Rpc.Api.Services;

public closed record PublicRpcRegistryState
{
    public PublicRpcsStatus Status => this switch
    {
        Disabled => PublicRpcsStatus.Disabled,
        NotReady => PublicRpcsStatus.NotReady,
        Ready => PublicRpcsStatus.Ready
    };

    public sealed record Disabled : PublicRpcRegistryState
    {
        public static Disabled Instance { get; } = new();
    }

    public sealed record NotReady : PublicRpcRegistryState
    {
        public static NotReady Instance { get; } = new();
    }

    public sealed record Ready(
        ImmutableDictionary<string, ImmutableArray<Uri>> Rpcs,
        DateTimeOffset UpdatedAt
    ) : PublicRpcRegistryState
    {
        public ImmutableArray<Uri> GetRpcs(string chain)
            => Rpcs.TryGetValue(chain, out var endpoints) ? endpoints : [];
    }
}
