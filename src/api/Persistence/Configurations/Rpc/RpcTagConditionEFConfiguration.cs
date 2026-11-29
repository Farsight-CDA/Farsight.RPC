using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Farsight.Rpc.Types;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Farsight.Rpc.Api.Persistence.Configurations.Rpc;

public sealed class RpcTagConditionEFConfiguration : IEntityTypeConfiguration<RpcTagCondition>
{
    private const string MODE_DISCRIMINATOR = "ModeDiscriminator";

    public void Configure(EntityTypeBuilder<RpcTagCondition> entity)
    {
        entity.HasKey(x => x.Id);
        entity.HasIndex(x => x.TagId);

        entity.Property(x => x.Id)
            .ValueGeneratedNever();
        entity.Property(x => x.TagId);
        entity.Property(x => x.Order);
        entity.PrimitiveCollection(x => x.Capabilities)
            .HasColumnType("integer[]")
            .Metadata.SetValueComparer(RpcCapabilitiesValueComparer.Instance);

        // The shadow discriminator cannot share its name with the computed RpcTagCondition.Mode property.
        entity.HasDiscriminator<string>(MODE_DISCRIMINATOR)
            .HasValue<RpcTagCondition.AllOf>(nameof(RpcTagConditionMode.AllOf))
            .HasValue<RpcTagCondition.AnyOf>(nameof(RpcTagConditionMode.AnyOf));
        entity.Property<string>(MODE_DISCRIMINATOR)
            .HasColumnName(nameof(RpcTagCondition.Mode))
            .HasMaxLength(20);

        entity.ToTable("RpcTagConditions");
    }
}
