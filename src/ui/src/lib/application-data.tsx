import { useParams, useSearchParams } from "@solidjs/router";
import {
  Show,
  createContext,
  createEffect,
  createMemo,
  createSignal,
  onCleanup,
  untrack,
  useContext,
  type Accessor,
  type ParentProps,
  type Setter,
} from "solid-js";
import LoadingSpinner from "../components/LoadingSpinner";
import { useAuth } from "./auth";
import { readErrorMessage } from "./error-groups";

type LoadState = "idle" | "pending" | "refreshing" | "ready" | "errored";

export type ApplicationEnvironmentSummary = {
  id: string;
  name: string;
  chains: string[];
  enablePublicRpcs: boolean;
};

export type ConsumerApiKeySummary = {
  id: string;
  environmentId: string;
  name: string;
  lastUsedAt?: string;
};

export type RpcTagType = "Manual" | "Automatic";

export type RpcTagSelection = "All" | "First";

export type RpcTagConditionMode = "AllOf" | "AnyOf";

export type RpcTagCondition = {
  mode: RpcTagConditionMode;
  capabilities: string[];
};

export type ApplicationRpcTag = {
  id: string;
  name: string;
  description: string;
  type: RpcTagType;
  selection: RpcTagSelection | null;
  // Joined by AND; an empty list matches every RPC.
  conditions: RpcTagCondition[];
};

export type RpcCheckSeverity = "Yellow" | "Red";

export type ApplicationRpcCheckRequirement = {
  tagId: string;
  minCount: number;
};

export type ApplicationRpcCheck = {
  id: string;
  severity: RpcCheckSeverity;
  requirements: ApplicationRpcCheckRequirement[];
};

export type ApplicationRpc = {
  id: string;
  environmentId: string;
  chain: string;
  address: string;
  providerId: string | null;
  applicationId: string;
  capabilities: string[];
  ethGetLogsLimit: number | null;
  order: number;
  // Tags the RPC currently carries, resolved by the server.
  tagIds: string[];
  // Manual tags assigned to the RPC whose conditions it no longer satisfies.
  invalidTagIds: string[];
  lastProbe: RpcProbeSummary | null;
};

export type RpcProbeSummary = {
  probedAt: string;
  capabilities: string[];
  ethGetLogsLimit: number | null;
};

type PublicRpc = {
  environmentId: string;
  chain: string;
  address: string;
};

// "NotReady" means the server is still validating public RPCs after startup.
export type PublicRpcsStatus = "Disabled" | "NotReady" | "Ready";

const PUBLIC_RPCS_NOT_READY_POLL_MS = 15_000;

type ApplicationDetail = {
  id: string;
  name: string;
  environments: ApplicationEnvironmentSummary[];
  apiKeys: ConsumerApiKeySummary[];
  color: string;
  tags: ApplicationRpcTag[];
  checks: ApplicationRpcCheck[];
};

type ListController<T> = {
  data: Accessor<T[]>;
  state: Accessor<LoadState>;
  error: Accessor<Error | null>;
};

type ApplicationDataContextValue = {
  applicationId: Accessor<string | undefined>;
  environments: ListController<ApplicationEnvironmentSummary>;
  selectedEnvironmentId: Accessor<string | undefined>;
  setSelectedEnvironmentId: Setter<string | undefined>;
  apiKeys: ListController<ConsumerApiKeySummary>;
  tags: ListController<ApplicationRpcTag>;
  checks: ListController<ApplicationRpcCheck>;
  rpcs: ListController<ApplicationRpc>;
  publicRpcs: ListController<PublicRpc>;
  publicRpcsStatusByEnvironment: Accessor<Record<string, PublicRpcsStatus>>;
  rpcsByEnvironment: Accessor<Record<string, ApplicationRpc[]>>;
  refreshApplication: () => Promise<void>;
  refreshRpcs: () => Promise<void>;
  // Reloads tags and checks, then the RPCs whose tags the server resolves from them.
  refreshPolicy: () => Promise<void>;
  addEnvironmentChain: (environmentId: string, chain: string) => Promise<void>;
  removeEnvironmentChain: (
    environmentId: string,
    chain: string,
  ) => Promise<void>;
};

const ApplicationDataContext = createContext<ApplicationDataContextValue>();

async function fetchApplicationDetail(
  id: string,
  token: string,
): Promise<ApplicationDetail> {
  const response = await fetch(`/api/Applications/${id}`, {
    headers: { Authorization: `Bearer ${token}` },
  });

  if (!response.ok) {
    throw new Error("Failed to load application");
  }

  return response.json() as Promise<ApplicationDetail>;
}

// Identifies the inputs of a loaded RPC payload. Public RPCs depend on each
// environment's `enablePublicRpcs` flag and chain list, so changes to either
// must invalidate the key and trigger a re-fetch.
function buildRpcsKey(
  token: string,
  applicationId: string,
  environments: ApplicationEnvironmentSummary[],
): string {
  const environmentsKey = environments
    .map(
      (environment) =>
        `${environment.id}:${environment.enablePublicRpcs}:${environment.chains.join(",")}`,
    )
    .join("|");
  return `${token}:${applicationId}:${environmentsKey}`;
}

export function ApplicationDataProvider(props: ParentProps) {
  const auth = useAuth();
  const params = useParams();
  const [searchParams, setSearchParams] = useSearchParams();
  const applicationId = () => params.applicationId;

  const requestedEnvironmentId = () => {
    const value = searchParams.environment;
    return Array.isArray(value) ? value[0] : value;
  };

  const [environments, setEnvironments] = createSignal<
    ApplicationEnvironmentSummary[]
  >([]);
  const [environmentsState, setEnvironmentsState] =
    createSignal<LoadState>("idle");
  const [environmentsError, setEnvironmentsError] = createSignal<Error | null>(
    null,
  );

  const [apiKeys, setApiKeys] = createSignal<ConsumerApiKeySummary[]>([]);
  const [apiKeysState, setApiKeysState] = createSignal<LoadState>("idle");
  const [apiKeysError, setApiKeysError] = createSignal<Error | null>(null);

  // Tags and checks arrive together in the application detail, so they share one load state.
  const [tags, setTags] = createSignal<ApplicationRpcTag[]>([]);
  const [checks, setChecks] = createSignal<ApplicationRpcCheck[]>([]);
  const [policyState, setPolicyState] = createSignal<LoadState>("idle");
  const [policyError, setPolicyError] = createSignal<Error | null>(null);

  const [loadedDetailKey, setLoadedDetailKey] = createSignal<string | null>(
    null,
  );
  let activeDetailLoad: Promise<void> | null = null;
  let activeDetailLoadKey: string | null = null;

  const [rpcs, setRpcs] = createSignal<ApplicationRpc[]>([]);
  const [rpcsState, setRpcsState] = createSignal<LoadState>("idle");
  const [rpcsError, setRpcsError] = createSignal<Error | null>(null);
  const [loadedRpcsKey, setLoadedRpcsKey] = createSignal<string | null>(null);
  let activeRpcsLoad: Promise<void> | null = null;
  let activeRpcsLoadKey: string | null = null;

  const [publicRpcs, setPublicRpcs] = createSignal<PublicRpc[]>([]);
  const [publicRpcsState, setPublicRpcsState] = createSignal<LoadState>("idle");
  const [publicRpcsError, setPublicRpcsError] = createSignal<Error | null>(
    null,
  );
  const [publicRpcsStatusByEnvironment, setPublicRpcsStatusByEnvironment] =
    createSignal<Record<string, PublicRpcsStatus>>({});

  const selectedEnvironmentId = createMemo(() => {
    const availableEnvironments = environments();
    const requested = requestedEnvironmentId();
    return (
      availableEnvironments.find((item) => item.id === requested)?.id ??
      availableEnvironments[0]?.id
    );
  });

  const setSelectedEnvironmentId = ((value) => {
    const next =
      typeof value === "function" ? value(selectedEnvironmentId()) : value;
    setSearchParams({ environment: next });
    return next;
  }) as Setter<string | undefined>;

  const clearDetail = () => {
    setSelectedEnvironmentId(undefined);
    setEnvironments([]);
    setEnvironmentsState("idle");
    setEnvironmentsError(null);
    setApiKeys([]);
    setApiKeysState("idle");
    setApiKeysError(null);
    setTags([]);
    setChecks([]);
    setPolicyState("idle");
    setPolicyError(null);
    setLoadedDetailKey(null);
  };

  const clearRpcs = () => {
    setRpcs([]);
    setRpcsState("idle");
    setRpcsError(null);
    setLoadedRpcsKey(null);
    setPublicRpcs([]);
    setPublicRpcsState("idle");
    setPublicRpcsError(null);
    setPublicRpcsStatusByEnvironment({});
  };

  const clear = () => {
    clearDetail();
    clearRpcs();
  };

  const refreshApplication = async () => {
    const token = auth.token;
    const id = applicationId();
    if (!token || !id) {
      clearDetail();
      return;
    }

    const requestKey = `${token}:${id}`;
    if (activeDetailLoad && activeDetailLoadKey === requestKey) {
      return activeDetailLoad;
    }

    const isRefresh = loadedDetailKey() === requestKey;
    setEnvironmentsState(
      environments().length > 0 && isRefresh ? "refreshing" : "pending",
    );
    setEnvironmentsError(null);
    setApiKeysState(
      apiKeys().length > 0 && isRefresh ? "refreshing" : "pending",
    );
    setApiKeysError(null);
    setPolicyState(
      tags().length + checks().length > 0 && isRefresh ? "refreshing" : "pending",
    );
    setPolicyError(null);
    activeDetailLoadKey = requestKey;
    activeDetailLoad = (async () => {
      try {
        const detail = await fetchApplicationDetail(id, token);
        setEnvironments(detail.environments);
        setEnvironmentsState("ready");
        setApiKeys(detail.apiKeys);
        setApiKeysState("ready");
        setTags(detail.tags);
        setChecks(detail.checks);
        setPolicyState("ready");
        setLoadedDetailKey(requestKey);
      } catch (error) {
        const err =
          error instanceof Error
            ? error
            : new Error("Failed to load application");
        setEnvironmentsError(err);
        setEnvironmentsState("errored");
        setApiKeysError(err);
        setApiKeysState("errored");
        setPolicyError(err);
        setPolicyState("errored");
      }
    })();

    try {
      await activeDetailLoad;
    } finally {
      activeDetailLoad = null;
      activeDetailLoadKey = null;
    }
  };

  const refreshRpcs = async () => {
    const token = auth.token;
    const id = applicationId();
    if (!token || !id) {
      clearRpcs();
      return;
    }

    if (environmentsState() === "errored") {
      setRpcs([]);
      setRpcsState("errored");
      setRpcsError(
        environmentsError() ?? new Error("Failed to load environments"),
      );
      setLoadedRpcsKey(null);
      setPublicRpcs([]);
      setPublicRpcsState("errored");
      setPublicRpcsError(
        environmentsError() ?? new Error("Failed to load environments"),
      );
      return;
    }

    if (environmentsState() !== "ready") {
      setRpcsState(rpcs().length > 0 ? "refreshing" : "pending");
      setRpcsError(null);
      setPublicRpcsState(publicRpcs().length > 0 ? "refreshing" : "pending");
      setPublicRpcsError(null);
      return;
    }

    const availableEnvironments = environments();
    const requestKey = buildRpcsKey(token, id, availableEnvironments);
    if (activeRpcsLoad && activeRpcsLoadKey === requestKey) {
      return activeRpcsLoad;
    }

    const isRefresh = loadedRpcsKey() === requestKey;
    setRpcsState(rpcs().length > 0 && isRefresh ? "refreshing" : "pending");
    setRpcsError(null);
    setPublicRpcsState(
      publicRpcs().length > 0 && isRefresh ? "refreshing" : "pending",
    );
    setPublicRpcsError(null);

    if (availableEnvironments.length === 0) {
      setRpcs([]);
      setRpcsState("ready");
      setPublicRpcs([]);
      setPublicRpcsState("ready");
      setLoadedRpcsKey(requestKey);
      return;
    }

    activeRpcsLoadKey = requestKey;
    activeRpcsLoad = (async () => {
      try {
        const results = await Promise.all(
          availableEnvironments.map((environment) =>
            fetch(
              `/api/Applications/${id}/Rpcs/${encodeURIComponent(environment.id)}`,
              { headers: { Authorization: `Bearer ${token}` } },
            ).then(async (response) => {
              if (!response.ok) {
                throw new Error("Failed to load RPCs");
              }
              const data = (await response.json()) as {
                rpcs: Omit<
                  ApplicationRpc,
                  "providerId" | "tagIds" | "invalidTagIds" | "lastProbe"
                >[];
                publicRpcs: Omit<PublicRpc, "environmentId">[];
                publicRpcsStatus: PublicRpcsStatus;
                providerIdByRpcId: Record<string, string>;
                tagIdsByRpcId: Record<string, string[]>;
                invalidTagIdsByRpcId: Record<string, string[]>;
                lastProbeByRpcId: Record<string, RpcProbeSummary>;
              };
              return {
                environmentId: environment.id,
                rpcs: data.rpcs.map((rpc) => ({
                  ...rpc,
                  environmentId: environment.id,
                  applicationId: id,
                  providerId: data.providerIdByRpcId[rpc.id] ?? null,
                  tagIds: data.tagIdsByRpcId[rpc.id] ?? [],
                  invalidTagIds: data.invalidTagIdsByRpcId[rpc.id] ?? [],
                  lastProbe: data.lastProbeByRpcId[rpc.id] ?? null,
                })),
                publicRpcs: data.publicRpcs.map((rpc) => ({
                  ...rpc,
                  environmentId: environment.id,
                })),
                publicRpcsStatus: data.publicRpcsStatus,
              };
            }),
          ),
        );

        setRpcs(results.flatMap((group) => group.rpcs));
        setRpcsState("ready");
        setPublicRpcs(results.flatMap((group) => group.publicRpcs));
        setPublicRpcsStatusByEnvironment(
          Object.fromEntries(
            results.map((group) => [group.environmentId, group.publicRpcsStatus]),
          ),
        );
        setPublicRpcsState("ready");
        setLoadedRpcsKey(requestKey);
      } catch (error) {
        const err =
          error instanceof Error ? error : new Error("Failed to load RPCs");
        setRpcsError(err);
        setRpcsState("errored");
        setPublicRpcsError(err);
        setPublicRpcsState("errored");
      }
    })();

    try {
      await activeRpcsLoad;
    } finally {
      activeRpcsLoad = null;
      activeRpcsLoadKey = null;
    }
  };

  const refreshPolicy = async () => {
    // Sequential on purpose: refreshRpcs skips loading while the application detail is refreshing.
    await refreshApplication();
    await refreshRpcs();
  };

  const updateEnvironmentChains = async (
    environmentId: string,
    chains: string[],
  ) => {
    const token = auth.token;
    const id = applicationId();
    const environment = environments().find(
      (item) => item.id === environmentId,
    );
    if (!token || !id || !environment) {
      throw new Error("Environment not found");
    }

    const response = await fetch(
      `/api/Applications/${id}/Environments/${environmentId}`,
      {
        method: "PUT",
        headers: {
          "Content-Type": "application/json",
          Authorization: `Bearer ${token}`,
        },
        body: JSON.stringify({
          name: environment.name,
          chains,
        }),
      },
    );

    if (!response.ok) {
      const fallbackMessage = "Failed to update environment chains";
      throw new Error(
        await readErrorMessage(response, fallbackMessage, fallbackMessage),
      );
    }

    await refreshApplication();
  };

  const addEnvironmentChain = async (environmentId: string, chain: string) => {
    const environment = environments().find(
      (item) => item.id === environmentId,
    );
    if (!environment) {
      throw new Error("Environment not found");
    }
    if (environment.chains.includes(chain)) {
      return;
    }

    await updateEnvironmentChains(environmentId, [
      ...environment.chains,
      chain,
    ]);
  };

  const removeEnvironmentChain = async (
    environmentId: string,
    chain: string,
  ) => {
    const environment = environments().find(
      (item) => item.id === environmentId,
    );
    if (!environment) {
      throw new Error("Environment not found");
    }
    if (!environment.chains.includes(chain)) {
      return;
    }

    await updateEnvironmentChains(
      environmentId,
      environment.chains.filter((item) => item !== chain),
    );
  };

  createEffect(() => {
    const token = auth.token;
    const id = applicationId();
    const selected = selectedEnvironmentId();
    const detailKey = loadedDetailKey();

    if (!token || !id || detailKey !== `${token}:${id}`) {
      return;
    }

    if (requestedEnvironmentId() !== selected) {
      setSearchParams({ environment: selected }, { replace: true });
    }
  });

  createEffect(() => {
    const token = auth.token;
    const id = applicationId();

    if (!token || !id) {
      clear();
      return;
    }

    const requestKey = `${token}:${id}`;
    if (loadedDetailKey() !== requestKey) {
      void untrack(refreshApplication);
    }
  });

  createEffect(() => {
    const token = auth.token;
    const id = applicationId();
    const envState = environmentsState();
    const envError = environmentsError();
    const availableEnvironments = environments();
    const currentRpcsKey = loadedRpcsKey();

    if (!token || !id) {
      clearRpcs();
      return;
    }

    if (envState === "errored") {
      setRpcs([]);
      setRpcsState("errored");
      setRpcsError(envError ?? new Error("Failed to load environments"));
      setLoadedRpcsKey(null);
      setPublicRpcs([]);
      setPublicRpcsState("errored");
      setPublicRpcsError(envError ?? new Error("Failed to load environments"));
      return;
    }

    if (envState !== "ready") {
      setRpcsError(null);
      setPublicRpcsError(null);

      // Keep already-loaded RPC data ready while environment details refresh.
      if (envState === "pending" || currentRpcsKey === null) {
        setRpcsState(rpcs().length > 0 ? "refreshing" : "pending");
        setPublicRpcsState(
          publicRpcs().length > 0 ? "refreshing" : "pending",
        );
      }

      return;
    }

    const requestKey = buildRpcsKey(token, id, availableEnvironments);
    if (currentRpcsKey !== requestKey) {
      void untrack(refreshRpcs);
      return;
    }

    // Detail refreshes can temporarily move environments out of `ready` without
    // invalidating the loaded RPC payload. Restore the settled RPC state when the
    // environment set is unchanged so the RPC tab does not get stuck loading.
    setRpcsError(null);
    setRpcsState("ready");
    setPublicRpcsError(null);
    setPublicRpcsState("ready");
  });

  // Public RPCs appear once the server finishes its first validation run, so poll until then.
  createEffect(() => {
    const waitingForPublicRpcs = Object.values(
      publicRpcsStatusByEnvironment(),
    ).includes("NotReady");
    if (!waitingForPublicRpcs) return;

    const timer = setTimeout(
      () => void untrack(refreshRpcs),
      PUBLIC_RPCS_NOT_READY_POLL_MS,
    );
    onCleanup(() => clearTimeout(timer));
  });

  const rpcsByEnvironment = createMemo(() => {
    const grouped: Record<string, ApplicationRpc[]> = {};
    for (const rpc of rpcs()) {
      if (!grouped[rpc.environmentId]) {
        grouped[rpc.environmentId] = [];
      }
      grouped[rpc.environmentId].push(rpc);
    }
    return grouped;
  });

  const isApplicationDataInitializing = createMemo(() => {
    const token = auth.token;
    const id = applicationId();
    if (!token || !id) {
      return false;
    }
    return (
      environmentsState() === "pending" &&
      apiKeysState() === "pending" &&
      policyState() === "pending"
    );
  });

  const value: ApplicationDataContextValue = {
    applicationId,
    environments: {
      data: environments,
      state: environmentsState,
      error: environmentsError,
    },
    selectedEnvironmentId,
    setSelectedEnvironmentId,
    apiKeys: {
      data: apiKeys,
      state: apiKeysState,
      error: apiKeysError,
    },
    tags: {
      data: tags,
      state: policyState,
      error: policyError,
    },
    checks: {
      data: checks,
      state: policyState,
      error: policyError,
    },
    rpcs: {
      data: rpcs,
      state: rpcsState,
      error: rpcsError,
    },
    publicRpcs: {
      data: publicRpcs,
      state: publicRpcsState,
      error: publicRpcsError,
    },
    publicRpcsStatusByEnvironment,
    rpcsByEnvironment,
    refreshApplication,
    refreshRpcs,
    refreshPolicy,
    addEnvironmentChain,
    removeEnvironmentChain,
  };

  return (
    <ApplicationDataContext.Provider value={value}>
      <div class="flex min-h-0 flex-1 flex-col overflow-hidden">
        <Show
          when={!isApplicationDataInitializing()}
          fallback={
            <div class="flex flex-1 flex-col items-center justify-center gap-3 py-24">
              <LoadingSpinner class="size-8 text-b-accent" />
            </div>
          }
        >
          {props.children}
        </Show>
      </div>
    </ApplicationDataContext.Provider>
  );
}

export function useApplicationData(): ApplicationDataContextValue {
  const context = useContext(ApplicationDataContext);
  if (!context) {
    throw new Error(
      "useApplicationData must be used within an ApplicationDataProvider",
    );
  }

  return context;
}
