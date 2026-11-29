using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Farsight.Rpc.Api.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261129120000_AddRpcRuleName")]
public sealed class AddRpcRuleName : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
        => migrationBuilder.Sql("""
            ALTER TABLE "RpcRules" ADD COLUMN "Name" text;

            UPDATE "RpcRules" AS rule
            SET "Name" = numbered."Color" || ' #' || numbered."Index"
            FROM (
                SELECT
                    "Id",
                    CASE "Severity" WHEN 1 THEN 'Red' ELSE 'Yellow' END AS "Color",
                    ROW_NUMBER() OVER (PARTITION BY "ApplicationId", "EnvironmentId", "Severity" ORDER BY "Id") AS "Index"
                FROM "RpcRules"
            ) AS numbered
            WHERE rule."Id" = numbered."Id";

            ALTER TABLE "RpcRules" ALTER COLUMN "Name" SET NOT NULL;
            """);

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropColumn(
            name: "Name",
            table: "RpcRules"
        );
}
