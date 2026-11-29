using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Farsight.Rpc.Api.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261129152420_ReplaceRpcRulesWithTagConditions")]
public sealed class ReplaceRpcRulesWithTagConditions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "RpcProbes",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                RpcId = table.Column<Guid>(type: "uuid", nullable: false),
                ProbedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Capabilities = table.Column<int[]>(type: "integer[]", nullable: false),
                EthGetLogsLimit = table.Column<decimal>(type: "numeric(20,0)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RpcProbes", x => x.Id);
                table.ForeignKey(
                    name: "FK_RpcProbes_Rpcs_RpcId",
                    column: x => x.RpcId,
                    principalTable: "Rpcs",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RpcTagConditions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TagId = table.Column<Guid>(type: "uuid", nullable: false),
                Order = table.Column<int>(type: "integer", nullable: false),
                Capabilities = table.Column<int[]>(type: "integer[]", nullable: false),
                Mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RpcTagConditions", x => x.Id);
                table.ForeignKey(
                    name: "FK_RpcTagConditions_RpcTags_TagId",
                    column: x => x.TagId,
                    principalTable: "RpcTags",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        // Every rule assigned to a tag becomes up to two conditions on that tag: one for its AllOf and one for its AnyOf
        // capabilities. Conditions keep the order of the former rule names. Unassigned rules are dropped.
        migrationBuilder.Sql("""
            INSERT INTO "RpcTagConditions" ("Id", "TagId", "Order", "Capabilities", "Mode")
            SELECT
                gen_random_uuid(),
                condition."TagId",
                (ROW_NUMBER() OVER (
                    PARTITION BY condition."TagId"
                    ORDER BY condition."RuleName", condition."RuleId", condition."Mode"
                ) - 1)::integer,
                condition."Capabilities",
                condition."Mode"
            FROM (
                SELECT assignment."TagId", rule."Id" AS "RuleId", rule."Name" AS "RuleName", rule."AllOf" AS "Capabilities", 'AllOf' AS "Mode"
                FROM "RpcRuleAssignments" AS assignment
                JOIN "RpcRules" AS rule ON rule."Id" = assignment."RuleId"
                WHERE cardinality(rule."AllOf") > 0
                UNION ALL
                SELECT assignment."TagId", rule."Id", rule."Name", rule."AnyOf", 'AnyOf'
                FROM "RpcRuleAssignments" AS assignment
                JOIN "RpcRules" AS rule ON rule."Id" = assignment."RuleId"
                WHERE cardinality(rule."AnyOf") > 0
            ) AS condition;
            """);

        migrationBuilder.DropTable(
            name: "RpcRuleAssignments");

        migrationBuilder.DropTable(
            name: "RpcRules");

        migrationBuilder.CreateIndex(
            name: "IX_RpcProbes_RpcId",
            table: "RpcProbes",
            column: "RpcId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RpcTagConditions_TagId",
            table: "RpcTagConditions",
            column: "TagId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => throw new NotSupportedException("Tag conditions cannot be converted back into named rules.");
}
