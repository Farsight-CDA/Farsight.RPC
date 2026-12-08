using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Farsight.Rpc.Api.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261208101500_AutoDetectRpcProviders")]
public sealed class AutoDetectRpcProviders : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Rpcs_RpcProviders_ProviderId",
            table: "Rpcs");

        migrationBuilder.DropIndex(
            name: "IX_Rpcs_ProviderId",
            table: "Rpcs");

        migrationBuilder.DropColumn(
            name: "ProviderId",
            table: "Rpcs");

        migrationBuilder.AddColumn<string>(
            name: "AddressPattern",
            table: "RpcProviders",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<int>(
            name: "Order",
            table: "RpcProviders",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        // Remove any legacy seeded Public RPC provider row (Public is now a virtual fallback) and initialize
        // remaining providers with an escaped regex of their name and sequential priority order.
        migrationBuilder.Sql("""
            DELETE FROM "RpcProviders"
            WHERE "Id" = '00000000-0000-0000-0000-000000000001';

            WITH ordered AS (
                SELECT
                    "Id",
                    (ROW_NUMBER() OVER (ORDER BY "Name", "Id") - 1)::integer AS "RowOrder"
                FROM "RpcProviders"
            )
            UPDATE "RpcProviders" AS provider
            SET "AddressPattern" = regexp_replace(provider."Name" COLLATE "C", '([.^$*+?()\[\]{}\\|])', '\\\1', 'g'),
                "Order" = ordered."RowOrder"
            FROM ordered
            WHERE provider."Id" = ordered."Id";
            """);

        migrationBuilder.CreateIndex(
            name: "IX_RpcProviders_Order",
            table: "RpcProviders",
            column: "Order",
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_RpcProviders_Order",
            table: "RpcProviders");

        migrationBuilder.DropColumn(
            name: "AddressPattern",
            table: "RpcProviders");

        migrationBuilder.DropColumn(
            name: "Order",
            table: "RpcProviders");

        migrationBuilder.Sql("""
            INSERT INTO "RpcProviders" ("Id", "Name", "RateLimit")
            VALUES ('00000000-0000-0000-0000-000000000001', 'Public RPC', 5)
            ON CONFLICT DO NOTHING;
            """);

        migrationBuilder.AddColumn<Guid>(
            name: "ProviderId",
            table: "Rpcs",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

        migrationBuilder.CreateIndex(
            name: "IX_Rpcs_ProviderId",
            table: "Rpcs",
            column: "ProviderId");

        migrationBuilder.AddForeignKey(
            name: "FK_Rpcs_RpcProviders_ProviderId",
            table: "Rpcs",
            column: "ProviderId",
            principalTable: "RpcProviders",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }
}
