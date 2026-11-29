using Farsight.Rpc.Types;

namespace Farsight.Rpc.Api.Persistence.Entities.Rpc;

public sealed class RpcProbe
{
    public required Guid Id { get; init; }
    public required Guid RpcId { get; init; }
    public required DateTimeOffset ProbedAt { get; init; }
    public required RpcCapability[] Capabilities { get; init; }
    public required ulong? EthGetLogsLimit { get; init; }

    //Navigation Property
    public RpcEndpoint? Rpc { get; private set; }
}
