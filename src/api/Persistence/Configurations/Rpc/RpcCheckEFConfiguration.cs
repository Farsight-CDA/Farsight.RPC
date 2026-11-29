using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Farsight.Rpc.Api.Persistence.Configurations.Rpc;

public sealed class RpcCheckEFConfiguration : IEntityTypeConfiguration<RpcCheck>
{
    public void Configure(EntityTypeBuilder<RpcCheck> entity)
    {
        entity.HasKey(x => x.Id);
        entity.HasIndex(x => x.ApplicationId);

        entity.Property(x => x.Id);
        entity.Property(x => x.ApplicationId);
        entity.Property(x => x.Name);
        entity.Property(x => x.Severity);

        entity.HasMany(x => x.Requirements)
            .WithOne(x => x.Check)
            .HasForeignKey(x => x.CheckId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.ToTable("RpcChecks");
    }
}
