using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Farsight.Rpc.Api.Persistence.Configurations.Rpc;

public sealed class RpcTagAssignmentEFConfiguration : IEntityTypeConfiguration<RpcTagAssignment>
{
    public void Configure(EntityTypeBuilder<RpcTagAssignment> entity)
    {
        entity.HasKey(x => new { x.TagId, x.RpcId });
        entity.HasIndex(x => x.RpcId);

        entity.HasOne(x => x.Rpc)
            .WithMany()
            .HasForeignKey(x => x.RpcId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.ToTable("RpcTagAssignments");
    }
}
