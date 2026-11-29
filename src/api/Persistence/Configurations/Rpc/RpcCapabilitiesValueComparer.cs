using Farsight.Rpc.Types;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Farsight.Rpc.Api.Persistence.Configurations.Rpc;

public sealed class RpcCapabilitiesValueComparer : ValueComparer<RpcCapability[]>
{
    public static readonly RpcCapabilitiesValueComparer Instance = new();

    private RpcCapabilitiesValueComparer()
        : base(
            (left, right) => left != null && right != null && left.SequenceEqual(right),
            values => values.Aggregate(0, (hash, value) => HashCode.Combine(hash, value)),
            values => values.ToArray())
    {
    }
}
