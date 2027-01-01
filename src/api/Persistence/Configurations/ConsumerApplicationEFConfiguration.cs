using Farsight.Rpc.Api.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Farsight.Rpc.Api.Persistence.Configurations;

public sealed class ConsumerApplicationEFConfiguration : IEntityTypeConfiguration<ConsumerApplication>
{
    public void Configure(EntityTypeBuilder<ConsumerApplication> entity)
    {
        entity.HasKey(x => x.Id);
        entity.HasIndex(x => x.Name).IsUnique();

        entity.Property(x => x.Id);

        entity.Property(x => x.Name)
            .UseCollation(AppDbContext.NAME_CASE_INSENSITIVE_COLLATION);

        entity.Property(x => x.Color)
            .HasMaxLength(7)
            .HasDefaultValue("#6B7280");

        entity.Property(x => x.RpcConfigurationVersion).HasDefaultValue(0L);

        entity.HasMany(x => x.ApiKeys)
            .WithOne(x => x.Application)
            .HasForeignKey(x => x.ApplicationId);

        entity.HasMany(x => x.Environments)
            .WithOne(x => x.Application)
            .HasForeignKey(x => x.ApplicationId);

        entity.HasMany(x => x.Rpcs)
            .WithOne(x => x.Application)
            .HasForeignKey(x => x.ApplicationId);

        entity.HasMany(x => x.RpcProviders)
            .WithOne(x => x.Application)
            .HasForeignKey(x => x.ApplicationId);

        entity.HasMany(x => x.RpcTags)
            .WithOne(x => x.Application)
            .HasForeignKey(x => x.ApplicationId);

        entity.HasMany(x => x.RpcChecks)
            .WithOne(x => x.Application)
            .HasForeignKey(x => x.ApplicationId);

        entity.ToTable("ConsumerApplications");
    }
}
