import { A, useParams } from "@solidjs/router";
import { createMemo, createSignal, For, Show } from "solid-js";
import LoadingSpinner from "../components/LoadingSpinner";
import RpcTagChip from "../components/RpcTagChip";
import CheckEditorModal from "../components/policy/CheckEditorModal";
import CheckRequirements from "../components/policy/CheckRequirements";
import TagConditionsSummary from "../components/policy/TagConditionsSummary";
import TagEditorModal from "../components/policy/TagEditorModal";
import PlusIcon from "../components/icons/PlusIcon";
import WarningIcon from "../components/icons/WarningIcon";
import {
  useApplicationData,
  type ApplicationRpcCheck,
  type ApplicationRpcTag,
} from "../lib/application-data";
import { useEnvironment } from "../lib/environment-context";
import { useReferenceData } from "../lib/reference-data";
import { compareChecksBySeverity, evaluateChainChecks } from "../lib/rpc-policy";

export default function ApplicationPolicyPage() {
  const params = useParams();
  const referenceData = useReferenceData();
  const applicationData = useApplicationData();
  const environment = useEnvironment();

  const providers = applicationData.providers.data;
  const tags = applicationData.tags.data;
  const checks = applicationData.checks.data;
  const state = applicationData.tags.state;

  const isSvmChain = (chain: string) => referenceData.chains.data().svm.includes(chain);

  // Tags and checks do not apply to SVM chains, so the policy only sees the EVM side of the environment.
  const selectedEnvironment = createMemo(() => {
    const selected = environment
      .environments()
      .find((item) => item.id === environment.selectedEnvironmentId());
    return selected
      ? { ...selected, chains: selected.chains.filter((chain) => !isSvmChain(chain)) }
      : null;
  });

  const environmentRpcs = createMemo(() =>
    applicationData.rpcs
      .data()
      .filter(
        (rpc) =>
          rpc.environmentId === environment.selectedEnvironmentId() && !isSvmChain(rpc.chain),
      ),
  );

  const tagsById = createMemo(() => new Map(tags().map((tag) => [tag.id, tag])));

  const sortedTags = createMemo(() =>
    [...tags()].sort(
      (a, b) =>
        (a.type === b.type ? 0 : a.type === "Automatic" ? -1 : 1) || a.name.localeCompare(b.name),
    ),
  );

  const sortedChecks = createMemo(() => [...checks()].sort(compareChecksBySeverity));

  const tagCounts = createMemo(() => {
    const counts = new Map<string, { tagged: number; stale: number }>();
    for (const tag of tags()) counts.set(tag.id, { tagged: 0, stale: 0 });
    for (const rpc of environmentRpcs()) {
      for (const tagId of rpc.tagIds) {
        const count = counts.get(tagId);
        if (count) count.tagged++;
      }
      for (const tagId of rpc.invalidTagIds) {
        const count = counts.get(tagId);
        if (count) count.stale++;
      }
    }
    return counts;
  });

  const failingChains = (check: ApplicationRpcCheck) => {
    const env = selectedEnvironment();
    if (!env) return [];
    return [...env.chains]
      .sort((a, b) => a.localeCompare(b))
      .filter((chain) => evaluateChainChecks(chain, env.id, environmentRpcs(), [check]).length > 0);
  };

  const rpcsHref = (chain: string) => {
    const query = new URLSearchParams({ chain });
    const environmentId = environment.selectedEnvironmentId();
    if (environmentId) query.set("environment", environmentId);
    return `/applications/${params.applicationId}/rpcs?${query}`;
  };

  const [editingTag, setEditingTag] = createSignal<ApplicationRpcTag | null>(null);
  const [tagEditorOpen, setTagEditorOpen] = createSignal(false);
  const [editingCheck, setEditingCheck] = createSignal<ApplicationRpcCheck | null>(null);
  const [checkEditorOpen, setCheckEditorOpen] = createSignal(false);

  const openTag = (tag: ApplicationRpcTag | null) => {
    setEditingTag(tag);
    setTagEditorOpen(true);
  };

  const openCheck = (check: ApplicationRpcCheck | null) => {
    setEditingCheck(check);
    setCheckEditorOpen(true);
  };

  const describeKind = (tag: ApplicationRpcTag) =>
    tag.type === "Manual" ? "manual" : tag.selection === "First" ? "auto · first" : "auto · all";

  const cardHeader = (title: string, action: () => void, actionLabel: string, disabled = false) => (
    <div class="flex items-center justify-between border-b border-b-border px-5 py-3">
      <h2 class="font-['Anton',sans-serif] text-xl uppercase tracking-wide text-b-ink">{title}</h2>
      <button
        type="button"
        onClick={action}
        disabled={disabled}
        title={disabled ? "Create a tag first" : undefined}
        class="btn btn-sm btn-interactive btn-disabled btn-secondary"
      >
        <PlusIcon class="size-3" />
        {actionLabel}
      </button>
    </div>
  );

  return (
    <div class="min-h-0 flex-1 overflow-y-auto">
      <Show when={applicationData.tags.error()}>
        {(error) => (
          <p class="mb-4 border border-red-500/40 bg-red-500/10 px-4 py-3 text-xs font-bold uppercase text-red-400">
            {error().message}
          </p>
        )}
      </Show>

      <Show
        when={state() !== "pending"}
        fallback={
          <div class="flex items-center justify-center gap-3 py-24 text-xs font-bold uppercase tracking-widest text-b-ink/70">
            <LoadingSpinner class="size-5" /> Loading policy…
          </div>
        }
      >
        <div class="grid items-start gap-6 xl:grid-cols-[minmax(0,1.25fr)_minmax(0,1fr)]">
          <section class="border border-b-border bg-b-field">
            {cardHeader("Tags", () => openTag(null), "Tag")}
            <For each={sortedTags()}>
              {(tag) => {
                const count = () => tagCounts().get(tag.id) ?? { tagged: 0, stale: 0 };
                return (
                  <button
                    type="button"
                    onClick={() => openTag(tag)}
                    class="grid w-full grid-cols-[minmax(0,9rem)_90px_minmax(0,1fr)_80px] items-center gap-3 border-b border-b-border/50 px-5 py-3 text-left transition-colors last:border-b-0 hover:bg-b-stripe"
                  >
                    <span class="min-w-0">
                      <RpcTagChip tag={tag} />
                    </span>
                    <span class="text-[0.6rem] font-bold uppercase tracking-widest text-b-ink/40">
                      {describeKind(tag)}
                    </span>
                    <span class="min-w-0">
                      <TagConditionsSummary
                        providerFilterMode={tag.providerFilterMode}
                        providerIds={tag.providerIds}
                        providers={providers()}
                        conditions={tag.conditions}
                      />
                      <Show when={tag.description}>
                        <span class="mt-0.5 block truncate text-[0.65rem] text-b-ink/35">
                          {tag.description}
                        </span>
                      </Show>
                    </span>
                    <span class="text-right text-[0.65rem] font-bold uppercase tracking-wider text-b-ink/50">
                      <Show
                        when={count().stale > 0}
                        fallback={
                          <>
                            {count().tagged} RPC{count().tagged === 1 ? "" : "s"}
                          </>
                        }
                      >
                        <span
                          class="inline-flex items-center gap-1 text-amber-300"
                          title={`${count().tagged} tagged; ${count().stale} assigned but failing the conditions`}
                        >
                          <WarningIcon class="size-3" />
                          {count().stale} stale
                        </span>
                      </Show>
                    </span>
                  </button>
                );
              }}
            </For>
            <Show when={tags().length === 0}>
              <p class="px-5 py-8 text-center text-xs font-semibold uppercase tracking-wider text-b-ink/40">
                No tags yet. Tags label RPCs by their capabilities or by hand.
              </p>
            </Show>
          </section>

          <section class="border border-b-border bg-b-field">
            {cardHeader("Checks", () => openCheck(null), "Check", tags().length === 0)}
            <For each={sortedChecks()}>
              {(check) => {
                const failing = createMemo(() => failingChains(check));
                return (
                  <div
                    role="button"
                    tabindex="0"
                    onClick={() => openCheck(check)}
                    onKeyDown={(event) => {
                      if (event.key === "Enter") openCheck(check);
                    }}
                    class="grid cursor-pointer grid-cols-[20px_minmax(0,1fr)_auto] items-center gap-3 border-b border-b-border/50 px-5 py-3 transition-colors last:border-b-0 hover:bg-b-stripe"
                  >
                    <span
                      class={check.severity === "Red" ? "text-red-400" : "text-amber-300"}
                      title={`${check.severity} check`}
                    >
                      <WarningIcon class="size-3.5" />
                    </span>
                    <span class="flex min-w-0 flex-wrap items-center gap-2">
                      <CheckRequirements check={check} tagsById={tagsById()} />
                      <span class="text-[0.6rem] font-bold uppercase tracking-widest text-b-ink/30">
                        per chain
                      </span>
                    </span>
                    <Show
                      when={failing().length > 0}
                      fallback={
                        <span class="text-right text-[0.65rem] font-bold uppercase tracking-wider text-green-400/70">
                          passing
                        </span>
                      }
                    >
                      <A
                        href={rpcsHref(failing()[0])}
                        onClick={(event) => event.stopPropagation()}
                        title={failing().join(", ")}
                        class={`text-right text-[0.65rem] font-bold uppercase tracking-wider hover:underline ${
                          check.severity === "Red" ? "text-red-400" : "text-amber-300"
                        }`}
                      >
                        {failing().length} chain{failing().length === 1 ? "" : "s"} failing →
                      </A>
                    </Show>
                  </div>
                );
              }}
            </For>
            <Show when={checks().length === 0}>
              <p class="px-5 py-8 text-center text-xs font-semibold uppercase tracking-wider text-b-ink/40">
                No checks yet. Checks require a minimum of tagged RPCs on every chain.
              </p>
            </Show>
          </section>
        </div>
      </Show>

      <TagEditorModal
        open={tagEditorOpen()}
        tag={editingTag()}
        onClose={() => setTagEditorOpen(false)}
        environment={selectedEnvironment()}
        environmentRpcs={environmentRpcs()}
        providers={providers()}
        tags={tags()}
        checks={checks()}
      />
      <CheckEditorModal
        open={checkEditorOpen()}
        check={editingCheck()}
        onClose={() => setCheckEditorOpen(false)}
        environment={selectedEnvironment()}
        environmentRpcs={environmentRpcs()}
        tags={tags()}
      />
    </div>
  );
}
