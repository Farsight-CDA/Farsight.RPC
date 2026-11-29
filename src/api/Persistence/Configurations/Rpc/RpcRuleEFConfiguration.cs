using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Farsight.Rpc.Types;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Farsight.Rpc.Api.Persistence.Configurations.Rpc;

public sealed class RpcRuleEFConfiguration : IEntityTypeConfiguration<RpcRule>
{
    private static readonly ValueComparer<RpcCapability[]> _capabilitiesComparer = new(
        (left, right) => left != null && right != null && left.SequenceEqual(right),
        values => values.Aggregate(0, (hash, value) => HashCode.Combine(hash, value)),
        values => values.ToArray());

    public void Configure(EntityTypeBuilder<RpcRule> entity)
    {
        entity.HasKey(x => x.Id);
        entity.HasIndex(x => x.ApplicationId);

        entity.Property(x => x.Id);
        entity.Property(x => x.ApplicationId);
        entity.Property(x => x.Name);
        entity.PrimitiveCollection(x => x.AllOf)
            .HasColumnType("integer[]")
            .Metadata.SetValueComparer(_capabilitiesComparer);
        entity.PrimitiveCollection(x => x.AnyOf)
            .HasColumnType("integer[]")
            .Metadata.SetValueComparer(_capabilitiesComparer);

        entity.ToTable("RpcRules");
    }
}
