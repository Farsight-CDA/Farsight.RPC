using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Farsight.Rpc.Api.Persistence.Configurations.Rpc;

public sealed class RpcCheckRequirementEFConfiguration : IEntityTypeConfiguration<RpcCheckRequirement>
{
    public void Configure(EntityTypeBuilder<RpcCheckRequirement> entity)
    {
        entity.HasKey(x => new { x.CheckId, x.TagId });
        entity.HasIndex(x => x.TagId);

        entity.Property(x => x.MinCount);

        entity.HasOne(x => x.Tag)
            .WithMany()
            .HasForeignKey(x => x.TagId)
            .OnDelete(DeleteBehavior.NoAction);

        entity.ToTable("RpcCheckRequirements");
    }
}
