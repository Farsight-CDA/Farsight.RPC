using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Farsight.Rpc.Types;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Farsight.Rpc.Api.Persistence.Configurations.Rpc;

public sealed class RpcEFConfiguration : IEntityTypeConfiguration<RpcEndpoint>
{
    public void Configure(EntityTypeBuilder<RpcEndpoint> entity)
    {
        entity.HasKey(x => x.Id);
        entity.HasIndex(x => new { x.ApplicationId, x.EnvironmentId });
        entity.HasIndex(x => x.ProviderId);
        entity.HasIndex(x => x.EnvironmentId);
        entity.HasIndex(x => new { x.ApplicationId, x.EnvironmentId, x.Chain, x.Address }).IsUnique();
        entity.HasIndex(x => new { x.ApplicationId, x.EnvironmentId, x.Chain, x.Order }).IsUnique();

        entity.Property(x => x.Id);

        entity.Property(x => x.EnvironmentId);
        entity.Property(x => x.Chain)
            .HasMaxLength(30);

        entity.Property(x => x.Address);

        entity.Property(x => x.ApplicationId);
        entity.Property(x => x.ProviderId);
        entity.PrimitiveCollection(x => x.Capabilities)
            .HasColumnType("integer[]")
            .HasDefaultValue(Array.Empty<RpcCapability>())
            .Metadata.SetValueComparer(RpcCapabilitiesValueComparer.Instance);
        entity.Property(x => x.EthGetLogsLimit);
        entity.Property(x => x.Order);

        entity.HasOne(x => x.LastProbe)
            .WithOne(x => x.Rpc)
            .HasForeignKey<RpcProbe>(x => x.RpcId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.ToTable("Rpcs");
    }
}
