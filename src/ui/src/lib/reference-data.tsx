import {
  createContext,
  createEffect,
  createMemo,
  createSignal,
  useContext,
  type Accessor,
  type ParentProps,
} from "solid-js";
import { useAuth } from "./auth";

type LoadState = "idle" | "pending" | "refreshing" | "ready" | "errored";

type ApplicationSummary = {
  id: string;
  name: string;
  apiKeyCount: number;
  rpcCount: number;
  color: string;
};

type WalletSummary = {
  id: string;
  name: string;
  privateKeyCount: number;
  color: string;
};

export type RpcErrorGroupSummary = {
  id: string;
  name: string;
  action: string;
  errors: string[];
};

// Chain names by chain type. Tags, checks, capabilities and probes only exist for EVM chains.
export type ChainNames = {
  evm: string[];
  svm: string[];
};

const noChains: ChainNames = { evm: [], svm: [] };

export type ReferenceDataSnapshot = {
  applications: ApplicationSummary[];
  wallets: WalletSummary[];
  chains: ChainNames;
  errorGroups: RpcErrorGroupSummary[];
};

type ListController<T> = {
  data: Accessor<T[]>;
  state: Accessor<LoadState>;
  error: Accessor<Error | null>;
};

type ReferenceDataContextValue = {
  applications: ListController<ApplicationSummary>;
  wallets: ListController<WalletSummary>;
  chains: {
    data: Accessor<ChainNames>;
    state: Accessor<LoadState>;
    error: Accessor<Error | null>;
  };
  errorGroups: ListController<RpcErrorGroupSummary>;
  isReferenceDataReady: Accessor<boolean>;
  load: (token?: string | null) => Promise<void>;
  refreshApplications: () => Promise<void>;
  refreshWallets: () => Promise<void>;
  refreshErrorGroups: () => Promise<void>;
  removeApplication: (applicationId: string) => void;
  removeWallet: (walletId: string) => void;
  addApplication: (app: ApplicationSummary) => void;
  addWallet: (wallet: WalletSummary) => void;
  addErrorGroup: (group: RpcErrorGroupSummary) => void;
};

const ReferenceDataContext = createContext<ReferenceDataContextValue>();

async function fetchReferenceData<T>(
  path: string,
  token: string,
  fallbackMessage: string,
): Promise<T> {
  const response = await fetch(path, {
    headers: { Authorization: `Bearer ${token}` },
  });

  if (!response.ok) {
    throw new Error(fallbackMessage);
  }

  return response.json() as Promise<T>;
}

function fetchReferenceList<T>(
  path: string,
  token: string,
  fallbackMessage: string,
): Promise<T[]> {
  return fetchReferenceData<T[]>(path, token, fallbackMessage);
}

export async function preloadReferenceData(
  token: string,
): Promise<ReferenceDataSnapshot> {
  const [applications, wallets, chains, errorGroups] = await Promise.all([
    fetchReferenceList<ApplicationSummary>(
      "/api/Applications",
      token,
      "Failed to load applications",
    ),
    fetchReferenceList<WalletSummary>(
      "/api/Wallets",
      token,
      "Failed to load wallets",
    ),
    fetchReferenceData<ChainNames>(
      "/api/Chains",
      token,
      "Failed to load chains",
    ),
    fetchReferenceList<RpcErrorGroupSummary>(
      "/api/RpcErrorGroups",
      token,
      "Failed to load error groups",
    ),
  ]);

  return {
    applications,
    wallets,
    chains,
    errorGroups,
  };
}

type ReferenceDataProviderProps = ParentProps<{
  initialData?: ReferenceDataSnapshot;
  initialToken?: string | null;
}>;

export function ReferenceDataProvider(props: ReferenceDataProviderProps) {
  const auth = useAuth();
  const initialData = props.initialData;
  const [loadedToken, setLoadedToken] = createSignal(
    initialData && props.initialToken ? props.initialToken : null,
  );

  const [applications, setApplications] = createSignal(
    initialData?.applications ?? [],
  );
  const [applicationsState, setApplicationsState] = createSignal<LoadState>(
    initialData ? "ready" : "idle",
  );
  const [applicationsError, setApplicationsError] = createSignal<Error | null>(
    null,
  );

  const [wallets, setWallets] = createSignal(initialData?.wallets ?? []);
  const [walletsState, setWalletsState] = createSignal<LoadState>(
    initialData ? "ready" : "idle",
  );
  const [walletsError, setWalletsError] = createSignal<Error | null>(null);

  const [chains, setChains] = createSignal(initialData?.chains ?? noChains);
  const [chainsState, setChainsState] = createSignal<LoadState>(
    initialData ? "ready" : "idle",
  );
  const [chainsError, setChainsError] = createSignal<Error | null>(null);

  const [errorGroups, setErrorGroups] = createSignal(
    initialData?.errorGroups ?? [],
  );
  const [errorGroupsState, setErrorGroupsState] = createSignal<LoadState>(
    initialData ? "ready" : "idle",
  );
  const [errorGroupsError, setErrorGroupsError] = createSignal<Error | null>(
    null,
  );

  let activeLoad: Promise<void> | null = null;
  let activeLoadToken: string | null = null;

  const clear = () => {
    setLoadedToken(null);
    setApplications([]);
    setApplicationsState("idle");
    setApplicationsError(null);
    setWallets([]);
    setWalletsState("idle");
    setWalletsError(null);
    setChains(noChains);
    setChainsState("idle");
    setChainsError(null);
    setErrorGroups([]);
    setErrorGroupsState("idle");
    setErrorGroupsError(null);
  };

  const load = async (token = auth.token) => {
    if (!token) {
      clear();
      return;
    }

    if (activeLoad && activeLoadToken === token) {
      return activeLoad;
    }

    const isRefresh = loadedToken() === token;
    setApplicationsState(
      applications().length > 0 && isRefresh ? "refreshing" : "pending",
    );
    setApplicationsError(null);
    setWalletsState(
      wallets().length > 0 && isRefresh ? "refreshing" : "pending",
    );
    setWalletsError(null);
    setChainsState(chains().evm.length > 0 && isRefresh ? "refreshing" : "pending");
    setChainsError(null);
    setErrorGroupsState(
      errorGroups().length > 0 && isRefresh ? "refreshing" : "pending",
    );
    setErrorGroupsError(null);

    activeLoadToken = token;
    activeLoad = (async () => {
      const [
        applicationsResult,
        walletsResult,
        chainsResult,
        errorGroupsResult,
      ] = await Promise.allSettled([
        fetchReferenceList<ApplicationSummary>(
          "/api/Applications",
          token,
          "Failed to load applications",
        ),
        fetchReferenceList<WalletSummary>(
          "/api/Wallets",
          token,
          "Failed to load wallets",
        ),
        fetchReferenceData<ChainNames>(
          "/api/Chains",
          token,
          "Failed to load chains",
        ),
        fetchReferenceList<RpcErrorGroupSummary>(
          "/api/RpcErrorGroups",
          token,
          "Failed to load error groups",
        ),
      ]);

      if (applicationsResult.status === "fulfilled") {
        setApplications(applicationsResult.value);
        setApplicationsState("ready");
      } else {
        setApplicationsError(
          applicationsResult.reason instanceof Error
            ? applicationsResult.reason
            : new Error("Failed to load applications"),
        );
        setApplicationsState("errored");
      }

      if (walletsResult.status === "fulfilled") {
        setWallets(walletsResult.value);
        setWalletsState("ready");
      } else {
        setWalletsError(
          walletsResult.reason instanceof Error
            ? walletsResult.reason
            : new Error("Failed to load wallets"),
        );
        setWalletsState("errored");
      }

      if (chainsResult.status === "fulfilled") {
        setChains(chainsResult.value);
        setChainsState("ready");
      } else {
        setChainsError(
          chainsResult.reason instanceof Error
            ? chainsResult.reason
            : new Error("Failed to load chains"),
        );
        setChainsState("errored");
      }

      if (errorGroupsResult.status === "fulfilled") {
        setErrorGroups(errorGroupsResult.value);
        setErrorGroupsState("ready");
      } else {
        setErrorGroupsError(
          errorGroupsResult.reason instanceof Error
            ? errorGroupsResult.reason
            : new Error("Failed to load error groups"),
        );
        setErrorGroupsState("errored");
      }

      setLoadedToken(token);
    })();

    try {
      await activeLoad;
    } finally {
      activeLoad = null;
      activeLoadToken = null;
    }
  };

  const refreshApplications = async () => {
    const token = auth.token;
    if (!token) {
      clear();
      return;
    }

    setApplicationsState(applications().length > 0 ? "refreshing" : "pending");
    setApplicationsError(null);

    try {
      const nextApplications = await fetchReferenceList<ApplicationSummary>(
        "/api/Applications",
        token,
        "Failed to load applications",
      );
      setApplications(nextApplications);
      setApplicationsState("ready");
      setLoadedToken(token);
    } catch (error) {
      setApplicationsError(
        error instanceof Error
          ? error
          : new Error("Failed to load applications"),
      );
      setApplicationsState("errored");
    }
  };

  const refreshWallets = async () => {
    const token = auth.token;
    if (!token) {
      clear();
      return;
    }

    setWalletsState(wallets().length > 0 ? "refreshing" : "pending");
    setWalletsError(null);

    try {
      const nextWallets = await fetchReferenceList<WalletSummary>(
        "/api/Wallets",
        token,
        "Failed to load wallets",
      );
      setWallets(nextWallets);
      setWalletsState("ready");
      setLoadedToken(token);
    } catch (error) {
      setWalletsError(
        error instanceof Error ? error : new Error("Failed to load wallets"),
      );
      setWalletsState("errored");
    }
  };

  const refreshErrorGroups = async () => {
    const token = auth.token;
    if (!token) {
      clear();
      return;
    }

    setErrorGroupsState(errorGroups().length > 0 ? "refreshing" : "pending");
    setErrorGroupsError(null);

    try {
      const next = await fetchReferenceList<RpcErrorGroupSummary>(
        "/api/RpcErrorGroups",
        token,
        "Failed to load error groups",
      );
      setErrorGroups(next);
      setErrorGroupsState("ready");
      setLoadedToken(token);
    } catch (error) {
      setErrorGroupsError(
        error instanceof Error
          ? error
          : new Error("Failed to load error groups"),
      );
      setErrorGroupsState("errored");
    }
  };

  const removeApplication = (applicationId: string) => {
    setApplications((current) =>
      current.filter((app) => app.id !== applicationId),
    );
    setApplicationsError(null);
    setApplicationsState("ready");
  };

  const removeWallet = (walletId: string) => {
    setWallets((current) =>
      current.filter((wallet) => wallet.id !== walletId),
    );
    setWalletsError(null);
    setWalletsState("ready");
  };

  const addApplication = (app: ApplicationSummary) => {
    setApplications((current) => {
      const next = [...current, app];
      next.sort(
        (a, b) =>
          a.color.localeCompare(b.color) || a.name.localeCompare(b.name),
      );
      return next;
    });
    setApplicationsError(null);
    setApplicationsState("ready");
  };

  const addWallet = (wallet: WalletSummary) => {
    setWallets((current) => {
      const next = [...current, wallet];
      next.sort(
        (a, b) =>
          a.color.localeCompare(b.color) || a.name.localeCompare(b.name),
      );
      return next;
    });
    setWalletsError(null);
    setWalletsState("ready");
  };

  const addErrorGroup = (group: RpcErrorGroupSummary) => {
    setErrorGroups((current) => {
      const next = [...current, group];
      next.sort((a, b) => a.name.localeCompare(b.name));
      return next;
    });
    setErrorGroupsError(null);
    setErrorGroupsState("ready");
  };

  createEffect(() => {
    const token = auth.token;
    if (!token) {
      clear();
      return;
    }

    if (loadedToken() !== token) {
      void load(token);
    }
  });

  const isReferenceDataReady = createMemo(() => {
    const token = auth.token;
    if (!token) {
      return true;
    }
    return loadedToken() === token;
  });

  const value: ReferenceDataContextValue = {
    applications: {
      data: applications,
      state: applicationsState,
      error: applicationsError,
    },
    wallets: {
      data: wallets,
      state: walletsState,
      error: walletsError,
    },
    chains: {
      data: chains,
      state: chainsState,
      error: chainsError,
    },
    errorGroups: {
      data: errorGroups,
      state: errorGroupsState,
      error: errorGroupsError,
    },
    isReferenceDataReady,
    load,
    refreshApplications,
    refreshWallets,
    refreshErrorGroups,
    removeApplication,
    removeWallet,
    addApplication,
    addWallet,
    addErrorGroup,
  };

  return (
    <ReferenceDataContext.Provider value={value}>
      {props.children}
    </ReferenceDataContext.Provider>
  );
}

export function useReferenceData(): ReferenceDataContextValue {
  const context = useContext(ReferenceDataContext);
  if (!context) {
    throw new Error(
      "useReferenceData must be used within a ReferenceDataProvider",
    );
  }

  return context;
}
