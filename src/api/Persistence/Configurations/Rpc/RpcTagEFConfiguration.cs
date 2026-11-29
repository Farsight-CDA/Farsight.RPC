using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Farsight.Rpc.Types;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Farsight.Rpc.Api.Persistence.Configurations.Rpc;

public sealed class RpcTagEFConfiguration : IEntityTypeConfiguration<RpcTag>
{
    private const string TYPE_DISCRIMINATOR = "TypeDiscriminator";

    public void Configure(EntityTypeBuilder<RpcTag> entity)
    {
        entity.HasKey(x => x.Id);
        entity.HasIndex(x => new { x.ApplicationId, x.Name }).IsUnique();

        entity.Property(x => x.Id);
        entity.Property(x => x.ApplicationId);
        entity.Property(x => x.Name)
            .UseCollation(AppDbContext.NAME_CASE_INSENSITIVE_COLLATION);
        entity.Property(x => x.Description);

        // The shadow discriminator cannot share its name with the computed RpcTag.Type property.
        entity.HasDiscriminator<string>(TYPE_DISCRIMINATOR)
            .HasValue<RpcTag.Manual>(nameof(RpcTagType.Manual))
            .HasValue<RpcTag.Automatic>(nameof(RpcTagType.Automatic));
        entity.Property<string>(TYPE_DISCRIMINATOR)
            .HasColumnName(nameof(RpcTag.Type))
            .HasMaxLength(20);

        entity.HasMany(x => x.RuleAssignments)
            .WithOne(x => x.Tag)
            .HasForeignKey(x => x.TagId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.ToTable("RpcTags");
    }
}
