namespace Farsight.Rpc.Types;

public sealed record SvmRpcEndpointDto
{
    public required Guid Id { get; init; }
    public required Uri Address { get; init; }
    public required Guid ProviderId { get; init; }
    public required int Order { get; init; }
}
