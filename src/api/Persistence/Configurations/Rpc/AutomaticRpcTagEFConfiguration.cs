using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Farsight.Rpc.Api.Persistence.Configurations.Rpc;

public sealed class AutomaticRpcTagEFConfiguration : IEntityTypeConfiguration<RpcTag.Automatic>
{
    public void Configure(EntityTypeBuilder<RpcTag.Automatic> entity)
        => entity.Property(x => x.Selection)
            .HasConversion<string>()
            .HasMaxLength(20);
}
