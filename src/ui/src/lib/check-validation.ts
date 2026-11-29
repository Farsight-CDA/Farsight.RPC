import type {
  ApplicationRpc,
  ApplicationRpcCheck,
  ApplicationRpcRule,
  RpcCheckSeverity,
} from "./application-data";

export type CheckRequirementResult = {
  tagId: string;
  minCount: number;
  count: number;
};

export type CheckFailure = {
  check: ApplicationRpcCheck;
  unmetRequirements: CheckRequirementResult[];
};

export function ruleMatchesCapabilities(
  rule: ApplicationRpcRule,
  capabilities: readonly string[],
): boolean {
  return (
    rule.allOf.every((capability) => capabilities.includes(capability)) &&
    (rule.anyOf.length === 0 ||
      rule.anyOf.some((capability) => capabilities.includes(capability)))
  );
}

// Checks are evaluated per chain: every requirement needs at least minCount
// RPCs of that chain carrying the tag.
export function evaluateChainChecks(
  chain: string,
  environmentId: string,
  rpcs: ApplicationRpc[],
  checks: ApplicationRpcCheck[],
): CheckFailure[] {
  const chainRpcs = rpcs.filter(
    (rpc) => rpc.chain === chain && rpc.environmentId === environmentId,
  );

  const failures: CheckFailure[] = [];
  for (const check of checks) {
    const unmetRequirements = check.requirements
      .map((requirement) => ({
        tagId: requirement.tagId,
        minCount: requirement.minCount,
        count: chainRpcs.filter((rpc) => rpc.tagIds.includes(requirement.tagId))
          .length,
      }))
      .filter((result) => result.count < result.minCount);

    if (unmetRequirements.length > 0) {
      failures.push({ check, unmetRequirements });
    }
  }

  return failures.sort(
    (a, b) => severityRank(b.check.severity) - severityRank(a.check.severity),
  );
}

export function compareChecksBySeverity(
  a: ApplicationRpcCheck,
  b: ApplicationRpcCheck,
): number {
  return severityRank(b.severity) - severityRank(a.severity);
}

export function highestCheckFailureSeverity(
  failures: CheckFailure[],
): RpcCheckSeverity | null {
  if (failures.length === 0) return null;
  return failures.some((failure) => failure.check.severity === "Red")
    ? "Red"
    : "Yellow";
}

export function highestChainCheckFailureSeverity(
  environmentId: string | undefined,
  chains: string[],
  rpcs: ApplicationRpc[],
  checks: ApplicationRpcCheck[],
): RpcCheckSeverity | null {
  if (!environmentId) return null;
  let failureSeverity: RpcCheckSeverity | null = null;
  for (const chain of chains) {
    const chainSeverity = highestCheckFailureSeverity(
      evaluateChainChecks(chain, environmentId, rpcs, checks),
    );
    if (chainSeverity === "Red") return "Red";
    if (chainSeverity === "Yellow") failureSeverity = "Yellow";
  }
  return failureSeverity;
}

function severityRank(severity: RpcCheckSeverity): number {
  return severity === "Red" ? 1 : 0;
}
