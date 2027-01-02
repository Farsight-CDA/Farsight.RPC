using Farsight.Rpc.Api.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Farsight.Rpc.Api.Persistence.Configurations;

public sealed class RpcProviderEFConfiguration : IEntityTypeConfiguration<RpcProvider>
{
    public void Configure(EntityTypeBuilder<RpcProvider> entity)
    {
        entity.HasKey(x => x.Id);
        entity.HasIndex(x => new { x.ApplicationId, x.Name }).IsUnique();
        entity.HasIndex(x => new { x.ApplicationId, x.Order }).IsUnique();

        entity.Property(x => x.Id);
        entity.Property(x => x.ApplicationId);

        entity.Property(x => x.Name)
            .UseCollation(AppDbContext.NAME_CASE_INSENSITIVE_COLLATION);
        entity.Property(x => x.RateLimit);
        entity.Property(x => x.IsFree);
        entity.Property(x => x.AddressPattern);
        entity.Property(x => x.Order);

        entity.ToTable("RpcProviders");
    }
}
