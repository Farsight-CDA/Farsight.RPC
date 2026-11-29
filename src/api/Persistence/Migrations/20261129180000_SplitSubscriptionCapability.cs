using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Farsight.Rpc.Api.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261129180000_SplitSubscriptionCapability")]
public sealed class SplitSubscriptionCapability : Migration
{
    private static readonly string[] _capabilityTables = ["Rpcs", "RpcProbes", "RpcTagConditions"];

    // The former Subscriptions capability (5) is replaced by SubscribeNewHeads (10) and SubscribeLogs (11). Both are
    // appended, which keeps the arrays sorted. Probes are corrected the next time the RPC is probed.
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach(string table in _capabilityTables)
        {
            migrationBuilder.Sql($"""
                UPDATE "{table}"
                SET "Capabilities" = array_remove("Capabilities", 5) || ARRAY[10, 11]
                WHERE 5 = ANY("Capabilities");
                """);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach(string table in _capabilityTables)
        {
            migrationBuilder.Sql($"""
                UPDATE "{table}"
                SET "Capabilities" = (
                    SELECT array_agg(capability ORDER BY capability)
                    FROM unnest(array_remove(array_remove("Capabilities", 10), 11) || ARRAY[5]) AS capability
                )
                WHERE 10 = ANY("Capabilities") OR 11 = ANY("Capabilities");
                """);
        }
    }
}
