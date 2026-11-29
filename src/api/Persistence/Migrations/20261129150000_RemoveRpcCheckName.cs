using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Farsight.Rpc.Api.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261129150000_RemoveRpcCheckName")]
public sealed class RemoveRpcCheckName : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropColumn(
            name: "Name",
            table: "RpcChecks"
        );

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.AddColumn<string>(
            name: "Name",
            table: "RpcChecks",
            type: "text",
            nullable: false,
            defaultValue: ""
        );
}
