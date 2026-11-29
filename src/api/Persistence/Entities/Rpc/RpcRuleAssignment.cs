namespace Farsight.Rpc.Api.Persistence.Entities.Rpc;

public sealed class RpcRuleAssignment
{
    public required Guid TagId { get; init; }
    public required Guid RuleId { get; init; }

    //Navigation Property
    public RpcTag? Tag { get; private set; }

    //Navigation Property
    public RpcRule? Rule { get; private set; }

    public static RpcRuleAssignment Create(RpcTag tag, RpcRule rule)
        => new()
        {
            TagId = tag.Id,
            RuleId = rule.Id,
            Tag = tag,
            Rule = rule,
        };
}
