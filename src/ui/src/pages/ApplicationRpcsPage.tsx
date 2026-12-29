import { createEffect, createMemo, createSignal, For, on, Show } from "solid-js";
import { useParams, useSearchParams } from "@solidjs/router";
import LoadingSpinner from "../components/LoadingSpinner";
import Modal from "../components/Modal";
import Popover from "../components/Popover";
import RpcTagChip from "../components/RpcTagChip";
import ChainSidebar, { type ChainType } from "../components/rpcs/ChainSidebar";
import CreateRpcModal from "../components/rpcs/CreateRpcModal";
import CreateSvmRpcModal from "../components/rpcs/CreateSvmRpcModal";
import RpcRow, { rpcRowGrid } from "../components/rpcs/RpcRow";
import SvmRpcRow, { svmRpcRowGrid } from "../components/rpcs/SvmRpcRow";
import CheckmarkIcon from "../components/icons/CheckmarkIcon";
import ChevronDownIcon from "../components/icons/ChevronDownIcon";
import CloseIcon from "../components/icons/CloseIcon";
import CopyIcon from "../components/icons/CopyIcon";
import EmptyStateIcon from "../components/icons/EmptyStateIcon";
import PlusIcon from "../components/icons/PlusIcon";
import SearchIcon from "../components/icons/SearchIcon";
import TagIcon from "../components/icons/TagIcon";
import WarningIcon from "../components/icons/WarningIcon";
import { useAuth } from "../lib/auth";
import { useReferenceData } from "../lib/reference-data";
import { useApplicationData, type ApplicationRpc } from "../lib/application-data";
import { useEnvironment } from "../lib/environment-context";
import { apiRequest, errorMessage } from "../lib/api";
import { createCopyFeedback } from "../lib/createCopyFeedback";
import { evaluateChainChecks, failingChainSeverities } from "../lib/rpc-policy";
import { capabilityGroupsFor, formatRpcCapability } from "../lib/rpc-capabilities";

function PublicRpcAddress(props: { address: string }) {
  const { copied, copy } = createCopyFeedback();
  return (
    <div class="group flex items-center gap-2 py-1.5 text-xs">
      <span class="truncate text-b-ink/70">{props.address}</span>
      <button
        type="button"
        onClick={() => copy(props.address)}
        class="shrink-0 text-b-ink/40 opacity-0 transition-opacity hover:text-b-ink group-hover:opacity-100"
        title={copied() ? "Copied" : "Copy URL"}
      >
        <CopyIcon class={`size-3.5 ${copied() ? "text-b-accent" : ""}`} />
      </button>
    </div>
  );
}

export default function ApplicationRpcsPage() {
  const auth = useAuth();
  const referenceData = useReferenceData();
  const applicationData = useApplicationData();
  const environment = useEnvironment();
  const params = useParams();
  const [searchParams, setSearchParams] = useSearchParams();

  const providers = applicationData.providers.data;
  const rpcs = applicationData.rpcs.data;
  const tags = applicationData.tags.data;
  const checks = applicationData.checks.data;

  const selectedEnvironment = createMemo(
    () =>
      environment
        .environments()
        .find((item) => item.id === environment.selectedEnvironmentId()) ?? null,
  );

  const environmentQuery = () => {
    const environmentId = environment.selectedEnvironmentId();
    return environmentId ? `?environment=${environmentId}` : "";
  };
  const providersHref = () => `/applications/${params.applicationId}/providers${environmentQuery()}`;
  const policyHref = () => `/applications/${params.applicationId}/policy${environmentQuery()}`;

  const environmentRpcs = createMemo(() =>
    rpcs().filter((rpc) => rpc.environmentId === environment.selectedEnvironmentId()),
  );

  const requestedChain = () => {
    const value = searchParams.chain;
    return Array.isArray(value) ? value[0] : value;
  };

  const isSvmChain = (chain: string) => referenceData.chains.data().svm.includes(chain);

  // The type parameter keeps the SVM view open while the environment has no SVM chain to select.
  const chainType = createMemo<ChainType>(() => {
    const requested = requestedChain();
    const isSvm = requested ? isSvmChain(requested) : searchParams.type === "svm";
    return isSvm ? "Svm" : "Evm";
  });
  const isEvm = () => chainType() === "Evm";

  const selectChainType = (type: ChainType) =>
    setSearchParams({ type: type === "Svm" ? "svm" : undefined, chain: undefined });

  const chains = createMemo(() =>
    [...new Set(selectedEnvironment()?.chains ?? [])]
      .filter((chain) => isSvmChain(chain) !== isEvm())
      .sort((a, b) => a.localeCompare(b)),
  );

  const inactiveChains = createMemo(() => {
    const active = new Set(chains());
    const available = referenceData.chains.data();
    return [...new Set(isEvm() ? available.evm : available.svm)]
      .filter((chain) => !active.has(chain))
      .sort((a, b) => a.localeCompare(b));
  });

  const failing = createMemo(() =>
    failingChainSeverities(
      environment.selectedEnvironmentId(),
      isEvm() ? chains() : [],
      environmentRpcs(),
      checks(),
    ),
  );

  const rpcCounts = createMemo(() => {
    const counts = new Map<string, number>();
    for (const rpc of environmentRpcs()) counts.set(rpc.chain, (counts.get(rpc.chain) ?? 0) + 1);
    return counts;
  });

  const tagsById = createMemo(() => new Map(tags().map((tag) => [tag.id, tag])));

  const activeChain = createMemo(() => {
    const requested = requestedChain();
    return requested && chains().includes(requested) ? requested : (chains()[0] ?? null);
  });

  const selectChain = (chain: string) => setSearchParams({ chain });

  createEffect(() => {
    const chain = activeChain() ?? undefined;
    const type = isEvm() ? undefined : "svm";
    if (requestedChain() !== chain || searchParams.type !== type)
      setSearchParams({ chain, type }, { replace: true });
  });

  const chainRpcs = createMemo(() =>
    environmentRpcs()
      .filter((rpc) => rpc.chain === activeChain())
      .sort((a, b) => a.order - b.order),
  );

  const chainPublicRpcs = createMemo(() =>
    applicationData.publicRpcs
      .data()
      .filter(
        (rpc) =>
          rpc.environmentId === environment.selectedEnvironmentId() &&
          rpc.chain === activeChain(),
      ),
  );

  const publicRpcsNotReady = () => {
    const environmentId = environment.selectedEnvironmentId();
    return (
      environmentId !== undefined &&
      applicationData.publicRpcsStatusByEnvironment()[environmentId] === "NotReady"
    );
  };

  const chainFailures = createMemo(() => {
    const chain = activeChain();
    const environmentId = environment.selectedEnvironmentId();
    if (!chain || !environmentId || !isEvm()) return [];
    return evaluateChainChecks(chain, environmentId, environmentRpcs(), checks());
  });

  // ---------- table filters ----------

  const [query, setQuery] = createSignal("");
  const [tagFilter, setTagFilter] = createSignal<string | null>(null);
  const [capabilityFilter, setCapabilityFilter] = createSignal<string | null>(null);
  const [tagFilterOpen, setTagFilterOpen] = createSignal(false);
  const [capabilityFilterOpen, setCapabilityFilterOpen] = createSignal(false);
  let tagFilterButton: HTMLButtonElement | undefined;
  let capabilityFilterButton: HTMLButtonElement | undefined;

  const providerName = (providerId: string | null) =>
    providerId === null
      ? "Public"
      : (providers().find((provider) => provider.id === providerId)?.name ?? "Public");

  const filtersActive = () =>
    query().trim() !== "" || tagFilter() !== null || capabilityFilter() !== null;

  const visibleRpcs = createMemo(() => {
    const text = query().trim().toLowerCase();
    const tagId = tagFilter();
    const capability = capabilityFilter();
    return chainRpcs().filter(
      (rpc) =>
        (!text ||
          rpc.address.toLowerCase().includes(text) ||
          providerName(rpc.providerId).toLowerCase().includes(text)) &&
        (!tagId || rpc.tagIds.includes(tagId) || rpc.invalidTagIds.includes(tagId)) &&
        (!capability || rpc.capabilities.includes(capability)),
    );
  });

  const visibleRpcIds = createMemo(() => visibleRpcs().map((rpc) => rpc.id));
  const rpcById = createMemo(() => new Map(chainRpcs().map((rpc) => [rpc.id, rpc])));

  const sortedTags = createMemo(() => [...tags()].sort((a, b) => a.name.localeCompare(b.name)));

  const clearFilters = () => {
    setQuery("");
    setTagFilter(null);
    setCapabilityFilter(null);
  };

  createEffect(on(chainType, clearFilters, { defer: true }));

  // ---------- reorder ----------

  const [dragRpcId, setDragRpcId] = createSignal<string | null>(null);
  const [dragOverIndex, setDragOverIndex] = createSignal<number | null>(null);
  const [reordering, setReordering] = createSignal(false);
  const [pageError, setPageError] = createSignal<string | null>(null);

  const reorder = async (fromIndex: number, toIndex: number) => {
    const token = auth.token;
    const applicationId = params.applicationId;
    const environmentId = environment.selectedEnvironmentId();
    const chain = activeChain();
    const items = chainRpcs();
    if (!token || !environmentId || !chain) return;
    if (fromIndex === toIndex || fromIndex + 1 === toIndex) return;

    const moved = items[fromIndex];
    const without = items.filter((_, index) => index !== fromIndex);
    const target = fromIndex < toIndex ? toIndex - 1 : toIndex;
    const reordered = [...without.slice(0, target), moved, ...without.slice(target)];

    setReordering(true);
    setPageError(null);
    try {
      await apiRequest(token, "PUT", `/api/Applications/${applicationId}/Rpcs/Order`, {
        body: { environmentId, chain, rpcIds: reordered.map((rpc) => rpc.id) },
        fallbackError: "Failed to reorder RPCs",
      });
      await applicationData.refreshRpcs();
    } catch (err) {
      setPageError(errorMessage(err, "Failed to reorder RPCs"));
    } finally {
      setReordering(false);
      setDragRpcId(null);
      setDragOverIndex(null);
    }
  };

  const startDrag = (event: DragEvent, rpcId: string) => {
    event.dataTransfer?.setData("text/plain", rpcId);
    if (event.dataTransfer) event.dataTransfer.effectAllowed = "move";
    setDragRpcId(rpcId);
  };

  const endDrag = () => {
    setDragRpcId(null);
    setDragOverIndex(null);
  };

  // ---------- modals ----------

  const [createOpen, setCreateOpen] = createSignal(false);

  const [rpcToDelete, setRpcToDelete] = createSignal<ApplicationRpc | null>(null);
  const [deleteLoading, setDeleteLoading] = createSignal(false);
  const [deleteError, setDeleteError] = createSignal<string | null>(null);

  const requestDeleteRpc = (rpc: ApplicationRpc) => {
    setDeleteError(null);
    setRpcToDelete(rpc);
  };

  const deleteRpc = async () => {
    const token = auth.token;
    const rpc = rpcToDelete();
    if (!token || !rpc) return;
    setDeleteLoading(true);
    setDeleteError(null);
    try {
      await apiRequest(token, "DELETE", `/api/Applications/${params.applicationId}/Rpcs/${rpc.id}`, {
        fallbackError: "Failed to delete RPC",
      });
      setRpcToDelete(null);
      await applicationData.refreshRpcs();
    } catch (err) {
      setDeleteError(errorMessage(err, "Failed to delete RPC"));
    } finally {
      setDeleteLoading(false);
    }
  };

  const [chainToDisable, setChainToDisable] = createSignal<string | null>(null);
  const [disableLoading, setDisableLoading] = createSignal(false);
  const [disableError, setDisableError] = createSignal<string | null>(null);

  const disableChain = async (chain: string) => {
    const environmentId = environment.selectedEnvironmentId();
    if (!environmentId) return;
    setDisableLoading(true);
    setDisableError(null);
    try {
      await applicationData.removeEnvironmentChain(environmentId, chain);
      setChainToDisable(null);
    } catch (err) {
      const message = errorMessage(err, "Failed to disable chain");
      if (chainToDisable()) setDisableError(message);
      else setPageError(message);
    } finally {
      setDisableLoading(false);
    }
  };

  const requestDisableChain = (chain: string) => {
    if ((rpcCounts().get(chain) ?? 0) > 0) {
      setDisableError(null);
      setChainToDisable(chain);
    } else {
      void disableChain(chain);
    }
  };

  const addChains = async (chainsToAdd: string[]) => {
    const environmentId = environment.selectedEnvironmentId();
    if (!environmentId) return;
    for (const chain of chainsToAdd) await applicationData.addEnvironmentChain(environmentId, chain);
    if (chainsToAdd[0]) selectChain(chainsToAdd[0]);
  };

  // ---------- render ----------

  // Refreshes of empty lists report "pending" again, so only the first load shows the spinner.
  const [loadedApplicationId, setLoadedApplicationId] = createSignal<string | null>(null);
  const pending = () =>
    referenceData.chains.state() === "pending" ||
    applicationData.rpcs.state() === "pending" ||
    applicationData.publicRpcs.state() === "pending";
  createEffect(() => {
    if (!pending()) setLoadedApplicationId(params.applicationId ?? null);
  });
  const loading = () => loadedApplicationId() !== (params.applicationId ?? null) && pending();

  const loadError = () => referenceData.chains.error() ?? applicationData.rpcs.error();

  const [publicExpanded, setPublicExpanded] = createSignal(false);

  const filterButton = (active: boolean) =>
    `inline-flex h-8 items-center gap-2 border px-3 text-[0.65rem] font-bold uppercase tracking-wider transition-colors ${
      active
        ? "border-b-accent/40 bg-b-accent/10 text-b-ink"
        : "border-b-border bg-b-paper text-b-ink/50 hover:border-b-border-hover hover:text-b-ink"
    }`;

  return (
    <>
      <Show when={loadError()}>
        {(error) => (
          <p class="mb-4 border border-red-500/40 bg-red-500/10 px-4 py-3 text-xs font-bold uppercase text-red-400">
            {error().message}
          </p>
        )}
      </Show>

      <Show
        when={!loading()}
        fallback={
          <div class="flex flex-1 items-center justify-center gap-3 py-24 text-xs font-bold uppercase tracking-widest text-b-ink/70">
            <LoadingSpinner class="size-5" /> Loading chains and RPCs…
          </div>
        }
      >
        <Show
          when={environment.environments().length > 0}
          fallback={
            <div class="flex flex-col items-center justify-center gap-3 border border-b-border bg-b-field py-16">
              <EmptyStateIcon class="size-10 text-b-ink/20" />
              <p class="text-sm font-semibold uppercase tracking-wider text-b-ink/50">
                Add an environment before configuring RPCs.
              </p>
            </div>
          }
        >
          <div class="flex min-h-0 flex-1 flex-col overflow-hidden border border-b-border bg-b-field lg:flex-row">
            <ChainSidebar
              chainType={chainType()}
              onChainTypeChange={selectChainType}
              chains={chains()}
              inactiveChains={inactiveChains()}
              failing={failing()}
              rpcCounts={rpcCounts()}
              activeChain={activeChain()}
              onSelect={selectChain}
              onAddChains={addChains}
              onDisable={requestDisableChain}
              disabled={disableLoading()}
            />

            <section class="flex min-h-0 min-w-0 flex-1 flex-col">
              <Show
                when={activeChain()}
                fallback={
                  <div class="flex flex-1 flex-col items-center justify-center gap-3 p-10">
                    <EmptyStateIcon class="size-10 text-b-ink/20" />
                    <p class="text-center text-sm font-semibold uppercase tracking-wider text-b-ink/50">
                      No {isEvm() ? "EVM" : "SVM"} chains added for {selectedEnvironment()?.name}.
                    </p>
                  </div>
                }
              >
                {(chain) => (
                  <>
                    <div class="flex shrink-0 flex-wrap items-center justify-between gap-3 border-b border-b-border px-6 py-4">
                      <div class="flex items-baseline gap-3">
                        <h2 class="font-['Anton',sans-serif] text-3xl tracking-wide text-b-ink">
                          {chain()}
                        </h2>
                        <span class="text-[0.65rem] font-bold uppercase tracking-widest text-b-ink/40">
                          {chainRpcs().length} RPC{chainRpcs().length === 1 ? "" : "s"} ·{" "}
                          {selectedEnvironment()?.name}
                        </span>
                        <Show when={applicationData.rpcs.state() === "refreshing" || reordering()}>
                          <LoadingSpinner class="size-3.5 self-center" />
                        </Show>
                      </div>
                      <div class="flex flex-wrap items-center gap-2">
                        <For each={chainFailures()}>
                          {(failure) => (
                            <span
                              class={`inline-flex items-center gap-2 border px-2.5 py-1.5 text-[0.65rem] font-bold uppercase tracking-wider ${
                                failure.check.severity === "Red"
                                  ? "border-red-500/30 bg-red-500/10 text-red-400"
                                  : "border-amber-500/30 bg-amber-500/10 text-amber-300"
                              }`}
                              title={`${failure.check.severity} check fails on ${chain()}`}
                            >
                              <WarningIcon class="size-3.5" />
                              <For each={failure.unmetRequirements}>
                                {(requirement, index) => (
                                  <>
                                    <Show when={index() > 0}>
                                      <span class="opacity-40">·</span>
                                    </Show>
                                    {tagsById().get(requirement.tagId)?.name ?? "unknown tag"}
                                    <span class="opacity-60">
                                      {requirement.count} / {requirement.minCount}
                                    </span>
                                  </>
                                )}
                              </For>
                            </span>
                          )}
                        </For>
                        <Show when={isEvm() && checks().length > chainFailures().length}>
                          <span class="inline-flex items-center gap-2 border border-green-500/20 bg-green-500/5 px-2.5 py-1.5 text-[0.65rem] font-bold uppercase tracking-wider text-green-400/80">
                            <CheckmarkIcon class="size-3.5" />
                            {checks().length - chainFailures().length}{" "}
                            {checks().length - chainFailures().length === 1 ? "check passes" : "checks pass"}
                          </span>
                        </Show>
                        <button
                          type="button"
                          onClick={() => setCreateOpen(true)}
                          disabled={applicationData.providers.state() === "pending"}
                          class="btn btn-sm btn-interactive btn-disabled btn-primary ml-3"
                        >
                          <PlusIcon class="size-3" /> RPC
                        </button>
                      </div>
                    </div>

                    <div class="flex shrink-0 flex-wrap items-center gap-2 border-b border-b-border px-6 py-2.5">
                      <div class="relative w-64">
                        <input
                          type="text"
                          value={query()}
                          onInput={(event) => setQuery(event.currentTarget.value)}
                          placeholder="Filter RPCs…"
                          class="h-8 w-full border border-b-border bg-b-paper px-3 pr-8 text-xs text-b-ink outline-none transition-colors placeholder:text-b-ink/30 hover:border-b-border-hover focus-visible:border-b-accent/50"
                        />
                        <SearchIcon class="pointer-events-none absolute right-3 top-1/2 size-3.5 -translate-y-1/2 text-b-ink/30" />
                      </div>

                      <Show when={isEvm()}>
                        <button
                          ref={tagFilterButton}
                          type="button"
                          onClick={() => setTagFilterOpen(!tagFilterOpen())}
                          class={filterButton(tagFilter() !== null)}
                        >
                          <TagIcon class="size-3.5" />
                          {tagFilter() ? tagsById().get(tagFilter()!)?.name ?? "Tag" : "Tag"}
                          <ChevronDownIcon class="size-3.5" />
                        </button>
                        <Popover
                          open={tagFilterOpen()}
                          onClose={() => setTagFilterOpen(false)}
                          anchor={tagFilterButton}
                          class="max-h-80 w-56 overflow-y-auto py-1"
                        >
                          <Show
                            when={sortedTags().length > 0}
                            fallback={<p class="px-3 py-2 text-[0.65rem] text-b-ink/40">No tags yet.</p>}
                          >
                            <For each={sortedTags()}>
                              {(tag) => (
                                <button
                                  type="button"
                                  onClick={() => {
                                    setTagFilter(tagFilter() === tag.id ? null : tag.id);
                                    setTagFilterOpen(false);
                                  }}
                                  class={`flex w-full items-center justify-between px-3 py-1.5 text-left hover:bg-b-stripe ${
                                    tagFilter() === tag.id ? "bg-b-stripe" : ""
                                  }`}
                                >
                                  <RpcTagChip tag={tag} />
                                  <Show when={tagFilter() === tag.id}>
                                    <CheckmarkIcon class="size-3.5 text-b-accent" />
                                  </Show>
                                </button>
                              )}
                            </For>
                          </Show>
                        </Popover>

                        <button
                          ref={capabilityFilterButton}
                          type="button"
                          onClick={() => setCapabilityFilterOpen(!capabilityFilterOpen())}
                          class={filterButton(capabilityFilter() !== null)}
                        >
                          <Show when={capabilityFilter()} fallback="Capability">
                            {(capability) => (
                              <>
                                <span class="text-b-ink/50">has</span>
                                <span class="normal-case tracking-normal">
                                  {formatRpcCapability(capability())}
                                </span>
                              </>
                            )}
                          </Show>
                          <ChevronDownIcon class="size-3.5" />
                        </button>
                        <Popover
                          open={capabilityFilterOpen()}
                          onClose={() => setCapabilityFilterOpen(false)}
                          anchor={capabilityFilterButton}
                          class="max-h-96 w-64 overflow-y-auto py-2"
                        >
                          <For each={capabilityGroupsFor(chainRpcs().flatMap((rpc) => rpc.capabilities))}>
                            {(group) => (
                              <div class="pb-1">
                                <p class="px-3 pt-1 pb-0.5 text-[0.6rem] font-bold uppercase tracking-widest text-b-ink/40">
                                  {group.name}
                                </p>
                                <For each={group.capabilities}>
                                  {(capability) => (
                                    <button
                                      type="button"
                                      onClick={() => {
                                        setCapabilityFilter(
                                          capabilityFilter() === capability ? null : capability,
                                        );
                                        setCapabilityFilterOpen(false);
                                      }}
                                      class={`flex w-full items-center justify-between px-3 py-1 text-left text-[0.7rem] hover:bg-b-stripe ${
                                        capabilityFilter() === capability ? "bg-b-stripe text-b-ink" : "text-b-ink/70"
                                      }`}
                                    >
                                      {formatRpcCapability(capability)}
                                      <Show when={capabilityFilter() === capability}>
                                        <CheckmarkIcon class="size-3.5 text-b-accent" />
                                      </Show>
                                    </button>
                                  )}
                                </For>
                              </div>
                            )}
                          </For>
                        </Popover>
                      </Show>

                      <Show when={filtersActive()}>
                        <button
                          type="button"
                          onClick={clearFilters}
                          class="inline-flex h-8 items-center gap-1.5 px-2 text-[0.6rem] font-bold uppercase tracking-widest text-b-ink/40 transition-colors hover:text-b-ink"
                        >
                          <CloseIcon class="size-3" /> Clear
                        </button>
                        <span class="ml-auto text-[0.6rem] font-bold uppercase tracking-widest text-b-ink/30">
                          {visibleRpcs().length} of {chainRpcs().length} match
                        </span>
                      </Show>
                    </div>

                    <Show when={pageError()}>
                      <p class="shrink-0 border-b border-red-500/30 bg-red-500/10 px-6 py-2 text-[0.65rem] font-bold uppercase text-red-400">
                        {pageError()}
                      </p>
                    </Show>

                    <div
                      class="min-h-0 flex-1 overflow-y-auto overscroll-contain"
                      onDragOver={(event) => {
                        if (!dragRpcId()) return;
                        event.preventDefault();
                        if (event.dataTransfer) event.dataTransfer.dropEffect = "move";
                        const items = [
                          ...event.currentTarget.querySelectorAll<HTMLElement>("[data-rpc-sort-item]"),
                        ];
                        const index = items.findIndex((item) => {
                          const rect = item.getBoundingClientRect();
                          return event.clientY < rect.top + rect.height / 2;
                        });
                        setDragOverIndex(index === -1 ? items.length : index);
                      }}
                      onDrop={(event) => {
                        event.preventDefault();
                        const fromIndex = chainRpcs().findIndex((rpc) => rpc.id === dragRpcId());
                        const toIndex = dragOverIndex();
                        if (fromIndex === -1 || toIndex === null) return;
                        void reorder(fromIndex, toIndex);
                      }}
                    >
                      <div
                        class={`${isEvm() ? rpcRowGrid : svmRpcRowGrid} sticky top-0 z-10 border-b border-b-border bg-b-field px-6 pt-3 pb-2 text-[0.6rem] font-bold uppercase tracking-widest text-b-ink/35`}
                      >
                        <span />
                        <span>#</span>
                        <Show when={isEvm()}>
                          <span />
                        </Show>
                        <span>Provider</span>
                        <span>Endpoint</span>
                        <Show when={isEvm()}>
                          <span class="px-1">Tags</span>
                        </Show>
                      </div>

                      <For each={visibleRpcIds()}>
                        {(rpcId, index) => (
                          <Show when={rpcById().get(rpcId)}>
                            {(rpc) => (
                              <>
                                <Show when={dragOverIndex() === index()}>
                                  <div class="h-0.5 bg-b-accent" />
                                </Show>
                                <Show
                                  when={isEvm()}
                                  fallback={
                                    <SvmRpcRow
                                      rpc={rpc()}
                                      index={chainRpcs().indexOf(rpc())}
                                      providers={providers()}
                                      draggable={!filtersActive() && !reordering()}
                                      dragging={dragRpcId() === rpcId}
                                      onDragStart={(event) => startDrag(event, rpcId)}
                                      onDragEnd={endDrag}
                                      onDelete={() => requestDeleteRpc(rpc())}
                                    />
                                  }
                                >
                                  <RpcRow
                                    rpc={rpc()}
                                    index={chainRpcs().indexOf(rpc())}
                                    providers={providers()}
                                    providersHref={providersHref()}
                                    policyHref={policyHref()}
                                    environmentRpcs={environmentRpcs()}
                                    tags={tags()}
                                    tagsById={tagsById()}
                                    checks={checks()}
                                    draggable={!filtersActive() && !reordering()}
                                    dragging={dragRpcId() === rpcId}
                                    onDragStart={(event) => startDrag(event, rpcId)}
                                    onDragEnd={endDrag}
                                    onDelete={() => requestDeleteRpc(rpc())}
                                  />
                                </Show>
                              </>
                            )}
                          </Show>
                        )}
                      </For>
                      <Show when={dragOverIndex() === visibleRpcIds().length}>
                        <div class="h-0.5 bg-b-accent" />
                      </Show>

                      <Show when={chainRpcs().length === 0}>
                        <div class="flex flex-col items-center justify-center gap-3 py-14">
                          <EmptyStateIcon class="size-8 text-b-ink/20" />
                          <p class="text-xs font-semibold uppercase tracking-wider text-b-ink/50">
                            No RPCs configured for {chain()}
                          </p>
                          <button
                            type="button"
                            onClick={() => setCreateOpen(true)}
                            class="btn btn-sm btn-interactive btn-secondary"
                          >
                            <PlusIcon class="size-3" /> Add the first RPC
                          </button>
                        </div>
                      </Show>
                      <Show when={chainRpcs().length > 0 && visibleRpcs().length === 0}>
                        <p class="py-10 text-center text-xs font-semibold uppercase tracking-wider text-b-ink/40">
                          No RPCs match the filters.
                        </p>
                      </Show>

                      <Show when={isEvm() && publicRpcsNotReady()}>
                        <div class="flex items-center gap-3 border-b border-b-border/50 px-6 py-3">
                          <LoadingSpinner class="size-3.5 text-b-ink/40" />
                          <span class="border border-b-accent/30 bg-b-accent/10 px-1.5 text-[0.6rem] font-bold uppercase tracking-wider text-b-accent">
                            Public
                          </span>
                          <span class="text-[0.65rem] font-bold uppercase tracking-widest text-b-ink/40">
                            Validating public endpoints · available shortly after server startup
                          </span>
                        </div>
                      </Show>

                      <Show when={chainPublicRpcs().length > 0}>
                        <div class="border-b border-b-border/50">
                          <button
                            type="button"
                            onClick={() => setPublicExpanded(!publicExpanded())}
                            class="flex w-full items-center gap-3 px-6 py-3 text-left transition-colors hover:bg-b-stripe/60"
                          >
                            <span class={`text-b-ink/40 transition-transform ${publicExpanded() ? "" : "-rotate-90"}`}>
                              <ChevronDownIcon class="size-3.5" />
                            </span>
                            <span class="border border-b-accent/30 bg-b-accent/10 px-1.5 text-[0.6rem] font-bold uppercase tracking-wider text-b-accent">
                              Public
                            </span>
                            <span class="text-[0.65rem] font-bold uppercase tracking-widest text-b-ink/40">
                              {chainPublicRpcs().length} discovered public endpoint
                              {chainPublicRpcs().length === 1 ? "" : "s"} · used after the RPCs above
                            </span>
                          </button>
                          <Show when={publicExpanded()}>
                            <div class="px-6 pb-3 pl-[90px]">
                              <For each={chainPublicRpcs()}>
                                {(rpc) => <PublicRpcAddress address={rpc.address} />}
                              </For>
                            </div>
                          </Show>
                        </div>
                      </Show>
                    </div>

                    <CreateRpcModal
                      open={isEvm() && createOpen()}
                      onClose={() => setCreateOpen(false)}
                      onCreated={() => setCreateOpen(false)}
                      chain={chain()}
                      environmentId={environment.selectedEnvironmentId() ?? ""}
                      environmentName={selectedEnvironment()?.name ?? ""}
                      providers={providers()}
                      providersHref={providersHref()}
                      environmentRpcs={environmentRpcs()}
                      tags={tags()}
                      tagsById={tagsById()}
                      checks={checks()}
                    />
                    <CreateSvmRpcModal
                      open={!isEvm() && createOpen()}
                      onClose={() => setCreateOpen(false)}
                      onCreated={() => setCreateOpen(false)}
                      chain={chain()}
                      environmentId={environment.selectedEnvironmentId() ?? ""}
                      environmentName={selectedEnvironment()?.name ?? ""}
                      providers={providers()}
                      providersHref={providersHref()}
                      chainRpcs={chainRpcs()}
                    />
                  </>
                )}
              </Show>
            </section>
          </div>
        </Show>
      </Show>

      <Modal
        open={() => rpcToDelete() !== null}
        onClose={() => !deleteLoading() && setRpcToDelete(null)}
        tone="danger"
        zClass="z-[55]"
        labelledBy="delete-rpc-title"
      >
        <p class="mb-2 text-xs font-bold uppercase tracking-[0.35em] text-red-400">Confirm deletion</p>
        <h3
          id="delete-rpc-title"
          class="mb-4 font-['Anton',sans-serif] text-4xl uppercase leading-none tracking-wide text-b-ink"
        >
          Delete RPC
        </h3>
        <p class="mb-2 text-sm font-semibold text-b-ink/70">
          {isSvmChain(rpcToDelete()?.chain ?? "")
            ? "Permanently delete this RPC?"
            : "Permanently delete this RPC with its manual tags and last probe?"}
        </p>
        <p class="mb-8 break-all font-mono text-xs text-b-ink/40">{rpcToDelete()?.address}</p>
        <Show when={deleteError()}>
          <p class="mb-6 border border-red-500/40 bg-red-500/10 px-3 py-3 text-xs font-bold uppercase leading-snug text-red-400">
            {deleteError()}
          </p>
        </Show>
        <div class="flex flex-col gap-3 sm:flex-row sm:justify-end">
          <button
            type="button"
            onClick={() => setRpcToDelete(null)}
            disabled={deleteLoading()}
            class="btn btn-md btn-interactive btn-disabled btn-secondary"
          >
            Cancel
          </button>
          <button
            type="button"
            onClick={() => void deleteRpc()}
            disabled={deleteLoading()}
            class="btn btn-md btn-interactive btn-disabled btn-danger"
          >
            <Show when={deleteLoading()}>
              <LoadingSpinner class="size-3.5" />
            </Show>
            {deleteLoading() ? "Deleting…" : "Delete"}
          </button>
        </div>
      </Modal>

      <Modal
        open={() => chainToDisable() !== null}
        onClose={() => !disableLoading() && setChainToDisable(null)}
        tone="warning"
        zClass="z-[55]"
        labelledBy="disable-chain-title"
      >
        <p class="mb-2 text-xs font-bold uppercase tracking-[0.35em] text-amber-400">Confirm disable</p>
        <h3
          id="disable-chain-title"
          class="mb-4 font-['Anton',sans-serif] text-4xl uppercase leading-none tracking-wide text-b-ink"
        >
          Disable chain
        </h3>
        <p class="mb-4 text-sm font-semibold text-b-ink/70">
          Disable <span class="font-bold text-amber-400">{chainToDisable()}</span> for{" "}
          {selectedEnvironment()?.name}?
        </p>
        <div class="mb-6 border border-amber-500/20 bg-amber-500/10 px-3 py-3">
          <p class="text-xs font-semibold text-amber-300/80">
            Existing RPCs are kept and come back when the chain is enabled again.
          </p>
        </div>
        <Show when={disableError()}>
          <p class="mb-6 border border-red-500/40 bg-red-500/10 px-3 py-3 text-xs font-bold uppercase leading-snug text-red-400">
            {disableError()}
          </p>
        </Show>
        <div class="flex flex-col gap-3 sm:flex-row sm:justify-end">
          <button
            type="button"
            onClick={() => setChainToDisable(null)}
            disabled={disableLoading()}
            class="btn btn-md btn-interactive btn-disabled btn-secondary"
          >
            Cancel
          </button>
          <button
            type="button"
            onClick={() => {
              const chain = chainToDisable();
              if (chain) void disableChain(chain);
            }}
            disabled={disableLoading()}
            class="btn btn-md btn-interactive btn-disabled btn-warning"
          >
            <Show when={disableLoading()}>
              <LoadingSpinner class="size-3.5" />
            </Show>
            {disableLoading() ? "Disabling…" : "Disable chain"}
          </button>
        </div>
      </Modal>
    </>
  );
}
