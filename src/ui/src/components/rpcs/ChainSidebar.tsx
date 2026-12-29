import { createEffect, createMemo, createSignal, For, on, Show } from "solid-js";
import LoadingSpinner from "../LoadingSpinner";
import SegmentedControl from "../SegmentedControl";
import CheckmarkIcon from "../icons/CheckmarkIcon";
import PlusIcon from "../icons/PlusIcon";
import SearchIcon from "../icons/SearchIcon";
import TrashIcon from "../icons/TrashIcon";
import WarningIcon from "../icons/WarningIcon";
import type { RpcCheckSeverity } from "../../lib/application-data";
import { errorMessage } from "../../lib/api";

export type ChainType = "Evm" | "Svm";

type ChainSidebarProps = {
  chainType: ChainType;
  onChainTypeChange: (chainType: ChainType) => void;
  chains: readonly string[];
  inactiveChains: readonly string[];
  failing: ReadonlyMap<string, RpcCheckSeverity>;
  rpcCounts: ReadonlyMap<string, number>;
  activeChain: string | null;
  onSelect: (chain: string) => void;
  onAddChains: (chains: string[]) => Promise<void>;
  onDisable: (chain: string) => void;
  disabled: boolean;
};

function StatusDot(props: { severity: RpcCheckSeverity | undefined }) {
  return (
    <span
      class={`size-2 shrink-0 rounded-full ${
        props.severity === "Red"
          ? "bg-red-500 shadow-[0_0_8px_rgba(239,68,68,0.6)]"
          : props.severity === "Yellow"
            ? "bg-amber-400 shadow-[0_0_8px_rgba(251,191,36,0.5)]"
            : "bg-green-500/50"
      }`}
      title={
        props.severity === "Red"
          ? "Red checks fail"
          : props.severity === "Yellow"
            ? "Yellow checks fail"
            : "All checks pass"
      }
    />
  );
}

export default function ChainSidebar(props: ChainSidebarProps) {
  const [filter, setFilter] = createSignal("");
  const [failingOnly, setFailingOnly] = createSignal(false);
  const [adding, setAdding] = createSignal(false);
  const [toAdd, setToAdd] = createSignal<ReadonlySet<string>>(new Set());
  const [addLoading, setAddLoading] = createSignal(false);
  const [addError, setAddError] = createSignal<string | null>(null);

  const matchesFilter = (chain: string) =>
    chain.toLowerCase().includes(filter().trim().toLowerCase());

  const visibleChains = createMemo(() =>
    props.chains.filter(
      (chain) => matchesFilter(chain) && (!failingOnly() || props.failing.has(chain)),
    ),
  );

  const visibleInactiveChains = createMemo(() => props.inactiveChains.filter(matchesFilter));

  const highestSeverity = () =>
    [...props.failing.values()].includes("Red") ? "Red" : "Yellow";

  const toggleToAdd = (chain: string) => {
    const next = new Set(toAdd());
    if (next.has(chain)) next.delete(chain);
    else next.add(chain);
    setToAdd(next);
  };

  const stopAdding = () => {
    setAdding(false);
    setToAdd(new Set<string>());
    setAddError(null);
  };

  createEffect(
    on(
      () => props.chainType,
      () => {
        stopAdding();
        setFilter("");
        setFailingOnly(false);
      },
      { defer: true },
    ),
  );

  const addChains = async () => {
    setAddLoading(true);
    setAddError(null);
    try {
      await props.onAddChains([...toAdd()].sort((a, b) => a.localeCompare(b)));
      stopAdding();
    } catch (err) {
      setAddError(errorMessage(err, "Failed to add chains"));
    } finally {
      setAddLoading(false);
    }
  };

  return (
    <aside class="flex max-h-[min(22rem,52vh)] min-h-0 w-full shrink-0 flex-col border-b border-b-border lg:max-h-none lg:w-56 lg:border-r lg:border-b-0">
      <div class="shrink-0 px-4 pt-4 pb-3">
        <div class="mb-3">
          <SegmentedControl<ChainType>
            options={[
              { value: "Evm", label: "EVM" },
              { value: "Svm", label: "SVM" },
            ]}
            value={props.chainType}
            onChange={props.onChainTypeChange}
            disabled={addLoading()}
            fill
          />
        </div>
        <div class="flex items-center justify-between">
          <span class="text-[0.65rem] font-bold uppercase tracking-[0.3em] text-b-accent">
            {adding() ? "Add chains" : "Chains"}
          </span>
          <span class="text-[0.65rem] font-bold text-b-ink/40">
            {adding() ? `${toAdd().size} selected` : props.chains.length}
          </span>
        </div>
        <div class="relative mt-3">
          <input
            type="text"
            value={filter()}
            onInput={(event) => setFilter(event.currentTarget.value)}
            placeholder="Filter…"
            class="h-9 w-full border border-b-border bg-b-paper px-3 pr-8 text-xs text-b-ink outline-none transition-colors placeholder:text-b-ink/30 hover:border-b-border-hover focus-visible:border-b-accent/50"
          />
          <SearchIcon class="pointer-events-none absolute right-3 top-1/2 size-3.5 -translate-y-1/2 text-b-ink/30" />
        </div>
        <Show when={!adding() && props.failing.size > 0}>
          <button
            type="button"
            onClick={() => setFailingOnly(!failingOnly())}
            aria-pressed={failingOnly()}
            class={`mt-2 flex w-full items-center justify-center gap-2 border px-3 py-1.5 text-[0.6rem] font-bold uppercase tracking-wider transition-colors ${
              failingOnly()
                ? highestSeverity() === "Red"
                  ? "border-red-500/40 bg-red-500/10 text-red-400"
                  : "border-amber-500/40 bg-amber-500/10 text-amber-300"
                : "border-b-border text-b-ink/50 hover:border-b-border-hover hover:text-b-ink"
            }`}
          >
            <WarningIcon
              class={`size-3 ${highestSeverity() === "Red" ? "text-red-400" : "text-amber-300"}`}
            />
            Failing only ({props.failing.size})
          </button>
        </Show>
      </div>

      <div class="min-h-0 flex-1 overflow-y-auto overscroll-contain pb-2">
        <Show
          when={!adding()}
          fallback={
            <Show
              when={visibleInactiveChains().length > 0}
              fallback={
                <p class="px-4 py-3 text-[0.65rem] font-bold uppercase tracking-wider text-b-ink/40">
                  No chains left to add
                </p>
              }
            >
              <For each={visibleInactiveChains()}>
                {(chain) => {
                  const selected = () => toAdd().has(chain);
                  return (
                    <button
                      type="button"
                      onClick={() => toggleToAdd(chain)}
                      class={`flex w-full items-center gap-3 border-l-2 px-4 py-2 text-left transition-colors ${
                        selected()
                          ? "border-b-accent bg-b-accent/10 text-b-ink"
                          : "border-transparent text-b-ink/70 hover:bg-b-stripe"
                      }`}
                    >
                      <span
                        class={`flex size-3.5 shrink-0 items-center justify-center border ${
                          selected() ? "border-b-accent bg-b-accent/30" : "border-b-border"
                        }`}
                      >
                        <Show when={selected()}>
                          <CheckmarkIcon class="size-2.5" />
                        </Show>
                      </span>
                      <span class="truncate font-['Anton',sans-serif] text-base tracking-wide">
                        {chain}
                      </span>
                    </button>
                  );
                }}
              </For>
            </Show>
          }
        >
          <For each={visibleChains()}>
            {(chain) => {
              const active = () => props.activeChain === chain;
              return (
                <div
                  role="button"
                  tabindex="0"
                  onClick={() => props.onSelect(chain)}
                  onKeyDown={(event) => {
                    if (event.key === "Enter" || event.key === " ") {
                      event.preventDefault();
                      props.onSelect(chain);
                    }
                  }}
                  class={`group flex cursor-pointer items-center gap-3 border-l-2 px-4 py-2.5 transition-colors ${
                    active()
                      ? "border-b-accent bg-b-accent/10"
                      : "border-transparent hover:bg-b-stripe"
                  }`}
                >
                  <Show when={props.chainType === "Evm"}>
                    <StatusDot severity={props.failing.get(chain)} />
                  </Show>
                  <span
                    class={`min-w-0 flex-1 truncate font-['Anton',sans-serif] text-base tracking-wide ${
                      active() ? "text-b-ink" : "text-b-ink/70"
                    }`}
                  >
                    {chain}
                  </span>
                  <button
                    type="button"
                    onClick={(event) => {
                      event.stopPropagation();
                      props.onDisable(chain);
                    }}
                    disabled={props.disabled}
                    class="hidden text-b-ink/40 transition-colors hover:text-red-400 group-hover:block disabled:opacity-30"
                    title={`Disable ${chain}`}
                  >
                    <TrashIcon class="size-3.5" />
                  </button>
                  <span class="text-[0.65rem] font-bold text-b-ink/35 group-hover:hidden">
                    {props.rpcCounts.get(chain) ?? 0}
                  </span>
                </div>
              );
            }}
          </For>
          <Show when={visibleChains().length === 0 && props.chains.length > 0}>
            <p class="px-4 py-3 text-[0.65rem] font-bold uppercase tracking-wider text-b-ink/40">
              No chains match
            </p>
          </Show>
        </Show>
      </div>

      <div class="shrink-0 border-t border-b-border p-3">
        <Show when={addError()}>
          <p class="mb-2 text-[0.6rem] font-bold uppercase leading-snug text-red-400">
            {addError()}
          </p>
        </Show>
        <Show
          when={adding()}
          fallback={
            <button
              type="button"
              onClick={() => {
                setFailingOnly(false);
                setAdding(true);
              }}
              disabled={props.disabled || props.inactiveChains.length === 0}
              class="flex w-full items-center justify-center gap-2 border border-dashed border-b-border py-2 text-[0.65rem] font-bold uppercase tracking-wider text-b-ink/50 transition-colors hover:border-b-accent/50 hover:text-b-accent disabled:opacity-40"
            >
              <PlusIcon class="size-3" /> Add chain
            </button>
          }
        >
          <div class="flex gap-2">
            <button
              type="button"
              onClick={stopAdding}
              disabled={addLoading()}
              class="btn btn-sm btn-interactive btn-disabled btn-secondary flex-1 px-2"
            >
              Cancel
            </button>
            <button
              type="button"
              onClick={() => void addChains()}
              disabled={addLoading() || toAdd().size === 0}
              class="btn btn-sm btn-interactive btn-disabled btn-primary flex-1 px-2"
            >
              <Show when={addLoading()}>
                <LoadingSpinner class="size-3 text-b-paper" />
              </Show>
              Add {toAdd().size || ""}
            </button>
          </div>
        </Show>
      </div>
    </aside>
  );
}
