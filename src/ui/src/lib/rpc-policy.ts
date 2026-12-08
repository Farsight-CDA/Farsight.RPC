import type {
  ApplicationRpc,
  ApplicationRpcCheck,
  ApplicationRpcTag,
  RpcCheckSeverity,
  RpcTagCondition,
  RpcTagProviderFilterMode,
} from "./application-data";
import type { RpcProviderSummary } from "./reference-data";
import { formatRpcCapability } from "./rpc-capabilities";

export const PUBLIC_PROVIDER_ID = "00000000-0000-0000-0000-000000000001";

export function providerNameFor(
  providerId: string | null,
  providers: readonly RpcProviderSummary[],
): string {
  if (providerId === null || providerId === PUBLIC_PROVIDER_ID) {
    return "Public";
  }
  return providers.find((provider) => provider.id === providerId)?.name ?? "Unknown";
}

// Mirrors the server's RpcProviderMatcher for pre-save previews: providers are checked in
// priority order against the full normalized URL, falling back to null (Public) when none match.
export function resolveProvider(
  address: string,
  providers: readonly RpcProviderSummary[],
): RpcProviderSummary | null {
  let uri: string;
  try {
    uri = new URL(address.trim()).href;
  } catch {
    return null;
  }

  const ordered = [...providers].sort(
    (a, b) => a.order - b.order || a.id.localeCompare(b.id),
  );
  for (const provider of ordered) {
    try {
      if (new RegExp(provider.addressPattern, "i").test(uri)) {
        return provider;
      }
    } catch {
      // Patterns using .NET-only syntax are ignored in the client-side preview.
    }
  }
  return null;
}

export function providerMatches(
  mode: RpcTagProviderFilterMode,
  providerIds: readonly string[],
  rpcProviderId: string | null,
): boolean {
  if (mode === "Any") return true;
  const effectiveId = rpcProviderId ?? PUBLIC_PROVIDER_ID;
  const included = providerIds.includes(effectiveId);
  return mode === "Only" ? included : !included;
}

export function conditionMatches(
  condition: RpcTagCondition,
  capabilities: readonly string[],
): boolean {
  return condition.mode === "AllOf"
    ? condition.capabilities.every((capability) => capabilities.includes(capability))
    : condition.capabilities.some((capability) => capabilities.includes(capability));
}

export function conditionsMatch(
  conditions: readonly RpcTagCondition[],
  capabilities: readonly string[],
): boolean {
  return conditions.every((condition) => conditionMatches(condition, capabilities));
}

export function tagMatchesRpc(
  tag: Pick<ApplicationRpcTag, "providerFilterMode" | "providerIds" | "conditions">,
  rpc: Pick<ApplicationRpc, "providerId" | "capabilities">,
): boolean {
  return (
    providerMatches(tag.providerFilterMode, tag.providerIds, rpc.providerId) &&
    conditionsMatch(tag.conditions, rpc.capabilities)
  );
}

// Same wording as the server's assign error, e.g. "provider must be one of RouteMesh Eco; missing Archive".
export function describeUnmetConditions(
  tag: Pick<ApplicationRpcTag, "providerFilterMode" | "providerIds" | "conditions">,
  rpc: Pick<ApplicationRpc, "providerId" | "capabilities">,
  providers: readonly RpcProviderSummary[],
): string | null {
  const parts: string[] = [];

  if (!providerMatches(tag.providerFilterMode, tag.providerIds, rpc.providerId)) {
    if (tag.providerFilterMode === "Only") {
      const allowed = tag.providerIds.map((id) => providerNameFor(id, providers)).join(", ");
      parts.push(`provider must be one of ${allowed}`);
    } else if (tag.providerFilterMode === "Except") {
      parts.push(`provider ${providerNameFor(rpc.providerId, providers)} is excluded`);
    }
  }

  const missing = [
    ...new Set(
      tag.conditions
        .filter((condition) => condition.mode === "AllOf")
        .flatMap((condition) => condition.capabilities)
        .filter((capability) => !rpc.capabilities.includes(capability)),
    ),
  ];
  if (missing.length > 0) {
    parts.push(`missing ${missing.map(formatRpcCapability).join(", ")}`);
  }
  for (const condition of tag.conditions) {
    if (condition.mode === "AnyOf" && !conditionMatches(condition, rpc.capabilities)) {
      parts.push(
        `needs one of ${condition.capabilities.map(formatRpcCapability).join(", ")}`,
      );
    }
  }
  return parts.length > 0 ? parts.join("; ") : null;
}

export function isManuallyAssigned(rpc: ApplicationRpc, tagId: string): boolean {
  return rpc.tagIds.includes(tagId) || rpc.invalidTagIds.includes(tagId);
}

// Mirrors the server's RpcResolution: manual tags apply to assigned RPCs passing the
// provider filter and conditions, automatic tags to every passing RPC or only the highest-priority one per chain.
// Manual assignments are read from the RPC's current tag ids, so the result stays correct for
// RPCs whose capabilities were changed locally.
export function resolveTags(
  rpcs: readonly ApplicationRpc[],
  tags: readonly ApplicationRpcTag[],
): ApplicationRpc[] {
  const tagIds = new Map(rpcs.map((rpc) => [rpc.id, [] as string[]]));
  const invalidTagIds = new Map(rpcs.map((rpc) => [rpc.id, [] as string[]]));

  for (const tag of tags) {
    const matches = (rpc: ApplicationRpc) => tagMatchesRpc(tag, rpc);

    if (tag.type === "Manual") {
      for (const rpc of rpcs) {
        if (!isManuallyAssigned(rpc, tag.id)) continue;
        (matches(rpc) ? tagIds : invalidTagIds).get(rpc.id)!.push(tag.id);
      }
      continue;
    }

    if (tag.selection !== "First") {
      for (const rpc of rpcs.filter(matches)) tagIds.get(rpc.id)!.push(tag.id);
      continue;
    }

    const firstByChain = new Map<string, ApplicationRpc>();
    for (const rpc of rpcs.filter(matches)) {
      const key = `${rpc.environmentId}:${rpc.chain}`;
      const current = firstByChain.get(key);
      if (!current || rpc.order < current.order) firstByChain.set(key, rpc);
    }
    for (const rpc of firstByChain.values()) tagIds.get(rpc.id)!.push(tag.id);
  }

  return rpcs.map((rpc) => ({
    ...rpc,
    tagIds: tagIds.get(rpc.id)!,
    invalidTagIds: invalidTagIds.get(rpc.id)!,
  }));
}

export type CheckRequirementResult = {
  tagId: string;
  minCount: number;
  count: number;
};

export type CheckFailure = {
  check: ApplicationRpcCheck;
  unmetRequirements: CheckRequirementResult[];
};

// Checks are evaluated per chain: every requirement needs at least minCount
// RPCs of that chain carrying the tag.
export function evaluateChainChecks(
  chain: string,
  environmentId: string,
  rpcs: readonly ApplicationRpc[],
  checks: readonly ApplicationRpcCheck[],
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

  return failures.sort((a, b) => compareChecksBySeverity(a.check, b.check));
}

export function compareChecksBySeverity(
  a: ApplicationRpcCheck,
  b: ApplicationRpcCheck,
): number {
  return severityRank(b.severity) - severityRank(a.severity);
}

export function highestCheckFailureSeverity(
  failures: readonly CheckFailure[],
): RpcCheckSeverity | null {
  if (failures.length === 0) return null;
  return failures.some((failure) => failure.check.severity === "Red")
    ? "Red"
    : "Yellow";
}

export function failingChainSeverities(
  environmentId: string | undefined,
  chains: readonly string[],
  rpcs: readonly ApplicationRpc[],
  checks: readonly ApplicationRpcCheck[],
): Map<string, RpcCheckSeverity> {
  const result = new Map<string, RpcCheckSeverity>();
  if (!environmentId) return result;
  for (const chain of chains) {
    const severity = highestCheckFailureSeverity(
      evaluateChainChecks(chain, environmentId, rpcs, checks),
    );
    if (severity) result.set(chain, severity);
  }
  return result;
}

export type RpcChangeImpact = {
  addedTagIds: string[];
  removedTagIds: string[];
  staleTagIds: string[];
  newlyFailing: CheckFailure[];
  newlyPassing: ApplicationRpcCheck[];
};

// What changing one RPC's capabilities does to its own tags and to the checks of its chain.
export function rpcChangeImpact(
  rpc: ApplicationRpc,
  capabilities: readonly string[],
  environmentRpcs: readonly ApplicationRpc[],
  tags: readonly ApplicationRpcTag[],
  checks: readonly ApplicationRpcCheck[],
): RpcChangeImpact {
  const before = resolveTags(environmentRpcs, tags);
  const after = resolveTags(
    environmentRpcs.map((item) =>
      item.id === rpc.id ? { ...item, capabilities: [...capabilities] } : item,
    ),
    tags,
  );
  const rpcBefore = before.find((item) => item.id === rpc.id)!;
  const rpcAfter = after.find((item) => item.id === rpc.id)!;

  const staleTagIds = rpcAfter.invalidTagIds.filter(
    (tagId) => !rpcBefore.invalidTagIds.includes(tagId),
  );
  const failuresBefore = evaluateChainChecks(rpc.chain, rpc.environmentId, before, checks);
  const failuresAfter = evaluateChainChecks(rpc.chain, rpc.environmentId, after, checks);

  return {
    addedTagIds: rpcAfter.tagIds.filter((tagId) => !rpcBefore.tagIds.includes(tagId)),
    removedTagIds: rpcBefore.tagIds.filter(
      (tagId) => !rpcAfter.tagIds.includes(tagId) && !staleTagIds.includes(tagId),
    ),
    staleTagIds,
    newlyFailing: failuresAfter.filter(
      (failure) => !failuresBefore.some((item) => item.check.id === failure.check.id),
    ),
    newlyPassing: failuresBefore
      .filter((failure) => !failuresAfter.some((item) => item.check.id === failure.check.id))
      .map((failure) => failure.check),
  };
}

function severityRank(severity: RpcCheckSeverity): number {
  return severity === "Red" ? 1 : 0;
}
