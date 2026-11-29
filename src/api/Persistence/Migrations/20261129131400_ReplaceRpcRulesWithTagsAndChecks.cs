using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Farsight.Rpc.Api.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261129131400_ReplaceRpcRulesWithTagsAndChecks")]
public sealed class ReplaceRpcRulesWithTagsAndChecks : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "RpcChecks",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ApplicationId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "text", nullable: false),
                Severity = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RpcChecks", x => x.Id);
                table.ForeignKey(
                    name: "FK_RpcChecks_ConsumerApplications_ApplicationId",
                    column: x => x.ApplicationId,
                    principalTable: "ConsumerApplications",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RpcTags",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ApplicationId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "text", nullable: false, collation: "name_case_insensitive"),
                Description = table.Column<string>(type: "text", nullable: false),
                Type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Selection = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RpcTags", x => x.Id);
                table.ForeignKey(
                    name: "FK_RpcTags_ConsumerApplications_ApplicationId",
                    column: x => x.ApplicationId,
                    principalTable: "ConsumerApplications",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RpcCheckRequirements",
            columns: table => new
            {
                CheckId = table.Column<Guid>(type: "uuid", nullable: false),
                TagId = table.Column<Guid>(type: "uuid", nullable: false),
                MinCount = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RpcCheckRequirements", x => new { x.CheckId, x.TagId });
                table.ForeignKey(
                    name: "FK_RpcCheckRequirements_RpcChecks_CheckId",
                    column: x => x.CheckId,
                    principalTable: "RpcChecks",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_RpcCheckRequirements_RpcTags_TagId",
                    column: x => x.TagId,
                    principalTable: "RpcTags",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "RpcTagAssignments",
            columns: table => new
            {
                TagId = table.Column<Guid>(type: "uuid", nullable: false),
                RpcId = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RpcTagAssignments", x => new { x.TagId, x.RpcId });
                table.ForeignKey(
                    name: "FK_RpcTagAssignments_RpcTags_TagId",
                    column: x => x.TagId,
                    principalTable: "RpcTags",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_RpcTagAssignments_Rpcs_RpcId",
                    column: x => x.RpcId,
                    principalTable: "Rpcs",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RpcRuleAssignments",
            columns: table => new
            {
                TagId = table.Column<Guid>(type: "uuid", nullable: false),
                RuleId = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RpcRuleAssignments", x => new { x.TagId, x.RuleId });
                table.ForeignKey(
                    name: "FK_RpcRuleAssignments_RpcRules_RuleId",
                    column: x => x.RuleId,
                    principalTable: "RpcRules",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_RpcRuleAssignments_RpcTags_TagId",
                    column: x => x.TagId,
                    principalTable: "RpcTags",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        // Rules with the same name and capabilities are merged into one rule, one automatic tag selecting all matching
        // RPCs and one check with the highest severity of the merged rules. Former environment and chain restrictions
        // are dropped. The lowest rule id of each group is kept for the rule and reused for its tag and check.
        // Tag names must be unique per application, so clashes between different rules get a numeric suffix.
        migrationBuilder.Sql("""
            CREATE TEMPORARY TABLE "MigratedRules" AS
            SELECT
                rule."Id",
                rule."ApplicationId",
                rule."Name",
                rule."Severity",
                first_value(rule."Id") OVER (
                    PARTITION BY rule."ApplicationId", rule."Name", rule."AllOf", rule."AnyOf"
                    ORDER BY rule."Id"
                ) AS "TagId"
            FROM "RpcRules" AS rule;

            INSERT INTO "RpcTags" ("Id", "ApplicationId", "Name", "Description", "Type", "Selection")
            SELECT
                numbered."Id",
                numbered."ApplicationId",
                CASE WHEN numbered."Index" = 1 THEN numbered."Name" ELSE numbered."Name" || ' #' || numbered."Index" END,
                '',
                'Automatic',
                'All'
            FROM (
                SELECT
                    tag."Id",
                    tag."ApplicationId",
                    tag."Name",
                    ROW_NUMBER() OVER (PARTITION BY tag."ApplicationId", lower(tag."Name") ORDER BY tag."Id") AS "Index"
                FROM (SELECT DISTINCT "TagId" AS "Id", "ApplicationId", "Name" FROM "MigratedRules") AS tag
            ) AS numbered;

            INSERT INTO "RpcRuleAssignments" ("TagId", "RuleId")
            SELECT DISTINCT "TagId", "TagId" FROM "MigratedRules";

            INSERT INTO "RpcChecks" ("Id", "ApplicationId", "Name", "Severity")
            SELECT "TagId", "ApplicationId", "Name", max("Severity")
            FROM "MigratedRules"
            GROUP BY "TagId", "ApplicationId", "Name";

            INSERT INTO "RpcCheckRequirements" ("CheckId", "TagId", "MinCount")
            SELECT DISTINCT "TagId", "TagId", 1 FROM "MigratedRules";

            DELETE FROM "RpcRules" AS rule
            WHERE NOT EXISTS (SELECT 1 FROM "MigratedRules" AS migrated WHERE migrated."TagId" = rule."Id");

            DROP TABLE "MigratedRules";
            """);

        migrationBuilder.DropForeignKey(
            name: "FK_RpcRules_ApplicationEnvironments_EnvironmentId",
            table: "RpcRules");

        migrationBuilder.DropIndex(
            name: "IX_RpcRules_ApplicationId_EnvironmentId",
            table: "RpcRules");

        migrationBuilder.DropIndex(
            name: "IX_RpcRules_EnvironmentId",
            table: "RpcRules");

        migrationBuilder.DropColumn(
            name: "Chains",
            table: "RpcRules");

        migrationBuilder.DropColumn(
            name: "EnvironmentId",
            table: "RpcRules");

        migrationBuilder.DropColumn(
            name: "Severity",
            table: "RpcRules");

        migrationBuilder.CreateIndex(
            name: "IX_RpcRules_ApplicationId",
            table: "RpcRules",
            column: "ApplicationId");

        migrationBuilder.CreateIndex(
            name: "IX_RpcCheckRequirements_TagId",
            table: "RpcCheckRequirements",
            column: "TagId");

        migrationBuilder.CreateIndex(
            name: "IX_RpcChecks_ApplicationId",
            table: "RpcChecks",
            column: "ApplicationId");

        migrationBuilder.CreateIndex(
            name: "IX_RpcTagAssignments_RpcId",
            table: "RpcTagAssignments",
            column: "RpcId");

        migrationBuilder.CreateIndex(
            name: "IX_RpcRuleAssignments_RuleId",
            table: "RpcRuleAssignments",
            column: "RuleId");

        migrationBuilder.CreateIndex(
            name: "IX_RpcTags_ApplicationId_Name",
            table: "RpcTags",
            columns: ["ApplicationId", "Name"],
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => throw new NotSupportedException("Tags, manual assignments and check requirements cannot be represented as environment rules.");
}
