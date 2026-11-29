using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Farsight.Rpc.Api.Persistence.Configurations.Rpc;

public sealed class RpcRuleAssignmentEFConfiguration : IEntityTypeConfiguration<RpcRuleAssignment>
{
    public void Configure(EntityTypeBuilder<RpcRuleAssignment> entity)
    {
        entity.HasKey(x => new { x.TagId, x.RuleId });
        entity.HasIndex(x => x.RuleId);

        entity.HasOne(x => x.Rule)
            .WithMany()
            .HasForeignKey(x => x.RuleId)
            .OnDelete(DeleteBehavior.NoAction);

        entity.ToTable("RpcRuleAssignments");
    }
}
