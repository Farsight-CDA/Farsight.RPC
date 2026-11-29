using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Farsight.Rpc.Api.Persistence.Configurations.Rpc;

public sealed class RpcProbeEFConfiguration : IEntityTypeConfiguration<RpcProbe>
{
    public void Configure(EntityTypeBuilder<RpcProbe> entity)
    {
        entity.HasKey(x => x.Id);
        entity.HasIndex(x => x.RpcId).IsUnique();

        entity.Property(x => x.Id)
            .ValueGeneratedNever();
        entity.Property(x => x.RpcId);
        entity.Property(x => x.ProbedAt);
        entity.PrimitiveCollection(x => x.Capabilities)
            .HasColumnType("integer[]")
            .Metadata.SetValueComparer(RpcCapabilitiesValueComparer.Instance);
        entity.Property(x => x.EthGetLogsLimit);

        entity.ToTable("RpcProbes");
    }
}
