export const allRpcCapabilities = [
  "Archive",
  "DebugApi",
  "DebugJsTracers",
  "TracingApi",
  "StateOverrides",
  "BlockOverrides",
  "SubscribeNewHeads",
  "SubscribeLogs",
  "GetLogs",
  "FeeHistory",
  "SendRawTransaction",
  "CreateAccessList",
  "SimulateV1",
] as const;

export type RpcCapability = (typeof allRpcCapabilities)[number];

export type RpcCapabilityError = {
  capability: RpcCapability;
  error: string;
};

export type RpcCapabilityGroup = {
  name: string;
  capabilities: readonly string[];
};

// A fixed UI grouping so the capability list stays readable once the server reports many more of them.
export const rpcCapabilityGroups: readonly RpcCapabilityGroup[] = [
  { name: "History & logs", capabilities: ["Archive", "GetLogs", "FeeHistory"] },
  {
    name: "Simulation",
    capabilities: ["StateOverrides", "BlockOverrides", "CreateAccessList", "SimulateV1"],
  },
  {
    name: "Debug & trace",
    capabilities: ["DebugApi", "DebugJsTracers", "TracingApi"],
  },
  {
    name: "Transactions & streaming",
    capabilities: ["SubscribeNewHeads", "SubscribeLogs", "SendRawTransaction"],
  },
];

const groupedCapabilities = new Set(
  rpcCapabilityGroups.flatMap((group) => group.capabilities),
);

// Appends capabilities the server knows but the grouping does not, so none silently disappear.
export function capabilityGroupsFor(
  ...capabilitySets: readonly (readonly string[])[]
): readonly RpcCapabilityGroup[] {
  const other = [...new Set(capabilitySets.flat())]
    .filter((capability) => !groupedCapabilities.has(capability))
    .sort((a, b) => a.localeCompare(b));
  return other.length > 0
    ? [...rpcCapabilityGroups, { name: "Other", capabilities: other }]
    : rpcCapabilityGroups;
}

export const rpcCapabilityCount = groupedCapabilities.size;

export function formatRpcCapability(capability: string): string {
  switch (capability) {
    case "DebugApi":
      return "Debug API";
    case "DebugJsTracers":
      return "Debug JS Tracers";
    case "TracingApi":
      return "Tracing API";
    case "StateOverrides":
      return "State Overrides";
    case "BlockOverrides":
      return "Block Overrides";
    case "GetLogs":
      return "eth_getLogs";
    case "FeeHistory":
      return "eth_feeHistory";
    case "SendRawTransaction":
      return "eth_sendRawTransaction";
    case "CreateAccessList":
      return "eth_createAccessList";
    case "SimulateV1":
      return "eth_simulateV1";
    case "SubscribeNewHeads":
      return "eth_subscribe newHeads";
    case "SubscribeLogs":
      return "eth_subscribe logs";
    default:
      return capability;
  }
}

export function formatBlockCount(blocks: number): string {
  return `${blocks.toLocaleString("en-US")} blocks`;
}

export function sameCapabilities(
  a: readonly string[],
  b: readonly string[],
): boolean {
  return a.length === b.length && a.every((capability) => b.includes(capability));
}
