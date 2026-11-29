using Farsight.Rpc.Api.Persistence.Entities.Rpc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Farsight.Rpc.Api.Persistence.Configurations.Rpc;

public sealed class ManualRpcTagEFConfiguration : IEntityTypeConfiguration<RpcTag.Manual>
{
    public void Configure(EntityTypeBuilder<RpcTag.Manual> entity)
        => entity.HasMany(x => x.RpcAssignments)
            .WithOne(x => x.Tag)
            .HasForeignKey(x => x.TagId)
            .OnDelete(DeleteBehavior.Cascade);
}
