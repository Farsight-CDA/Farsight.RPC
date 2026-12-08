using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Farsight.Rpc.Api.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261208111500_ScopeRpcProvidersToApplication")]
public sealed class ScopeRpcProvidersToApplication : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Clear existing global providers and any tag provider filters referencing them; providers are now
        // configured per application while unmatched RPCs safely fall back to Public.
        migrationBuilder.Sql("""
            UPDATE "RpcTags"
            SET "ProviderFilterMode" = 'Any',
                "ProviderIds" = '{}'
            WHERE "ProviderFilterMode" <> 'Any'
               OR cardinality("ProviderIds") > 0;

            DELETE FROM "RpcProviders";
            """);

        migrationBuilder.DropIndex(
            name: "IX_RpcProviders_Name",
            table: "RpcProviders");

        migrationBuilder.DropIndex(
            name: "IX_RpcProviders_Order",
            table: "RpcProviders");

        migrationBuilder.AddColumn<Guid>(
            name: "ApplicationId",
            table: "RpcProviders",
            type: "uuid",
            nullable: false);

        migrationBuilder.CreateIndex(
            name: "IX_RpcProviders_ApplicationId_Name",
            table: "RpcProviders",
            columns: ["ApplicationId", "Name"],
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RpcProviders_ApplicationId_Order",
            table: "RpcProviders",
            columns: ["ApplicationId", "Order"],
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_RpcProviders_ConsumerApplications_ApplicationId",
            table: "RpcProviders",
            column: "ApplicationId",
            principalTable: "ConsumerApplications",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE "RpcTags"
            SET "ProviderFilterMode" = 'Any',
                "ProviderIds" = '{}'
            WHERE "ProviderFilterMode" <> 'Any'
               OR cardinality("ProviderIds") > 0;

            DELETE FROM "RpcProviders";
            """);

        migrationBuilder.DropForeignKey(
            name: "FK_RpcProviders_ConsumerApplications_ApplicationId",
            table: "RpcProviders");

        migrationBuilder.DropIndex(
            name: "IX_RpcProviders_ApplicationId_Name",
            table: "RpcProviders");

        migrationBuilder.DropIndex(
            name: "IX_RpcProviders_ApplicationId_Order",
            table: "RpcProviders");

        migrationBuilder.DropColumn(
            name: "ApplicationId",
            table: "RpcProviders");

        migrationBuilder.CreateIndex(
            name: "IX_RpcProviders_Name",
            table: "RpcProviders",
            column: "Name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RpcProviders_Order",
            table: "RpcProviders",
            column: "Order",
            unique: true);
    }
}
