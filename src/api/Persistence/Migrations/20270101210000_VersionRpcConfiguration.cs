using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Farsight.Rpc.Api.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20270101210000_VersionRpcConfiguration")]
public sealed class VersionRpcConfiguration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
        => migrationBuilder.AddColumn<long>(
            name: "RpcConfigurationVersion",
            table: "ConsumerApplications",
            type: "bigint",
            nullable: false,
            defaultValue: 0L
        );

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropColumn(name: "RpcConfigurationVersion", table: "ConsumerApplications");
}
