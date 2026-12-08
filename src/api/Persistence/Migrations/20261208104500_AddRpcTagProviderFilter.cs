using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Farsight.Rpc.Api.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261208104500_AddRpcTagProviderFilter")]
public sealed class AddRpcTagProviderFilter : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ProviderFilterMode",
            table: "RpcTags",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "Any");

        migrationBuilder.AddColumn<Guid[]>(
            name: "ProviderIds",
            table: "RpcTags",
            type: "uuid[]",
            nullable: false,
            defaultValue: Array.Empty<Guid>());
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ProviderFilterMode",
            table: "RpcTags");

        migrationBuilder.DropColumn(
            name: "ProviderIds",
            table: "RpcTags");
    }
}
