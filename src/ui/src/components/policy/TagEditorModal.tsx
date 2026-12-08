import { createEffect, createMemo, createSignal, For, Index, on, Show } from "solid-js";
import Modal from "../Modal";
import CapabilityChecklist from "../CapabilityChecklist";
import LoadingSpinner from "../LoadingSpinner";
import CloseIcon from "../icons/CloseIcon";
import PencilIcon from "../icons/PencilIcon";
import PlusIcon from "../icons/PlusIcon";
import WarningIcon from "../icons/WarningIcon";
import { useAuth } from "../../lib/auth";
import {
  useApplicationData,
  type ApplicationEnvironmentSummary,
  type ApplicationRpc,
  type ApplicationRpcCheck,
  type ApplicationRpcTag,
  type RpcTagCondition,
  type RpcTagConditionMode,
  type RpcTagProviderFilterMode,
  type RpcTagSelection,
  type RpcTagType,
} from "../../lib/application-data";
import type { RpcProviderSummary } from "../../lib/reference-data";
import { apiRequest, errorMessage } from "../../lib/api";
import { validateName } from "../../lib/name-validation";
import { formatRpcCapability } from "../../lib/rpc-capabilities";
import {
  evaluateChainChecks,
  highestCheckFailureSeverity,
  PUBLIC_PROVIDER_ID,
  resolveTags,
  tagMatchesRpc,
} from "../../lib/rpc-policy";
import CheckmarkIcon from "../icons/CheckmarkIcon";

const maxDescriptionLength = 500;
const draftTagId = "draft-tag";

type TagEditorModalProps = {
  open: boolean;
  // The tag to edit, or null to create one.
  tag: ApplicationRpcTag | null;
  onClose: () => void;
  environment: ApplicationEnvironmentSummary | null;
  environmentRpcs: readonly ApplicationRpc[];
  providers: readonly RpcProviderSummary[];
  tags: readonly ApplicationRpcTag[];
  checks: readonly ApplicationRpcCheck[];
};

function hostOf(address: string): string {
  try {
    const url = new URL(address);
    return `${url.host}${url.protocol.startsWith("ws") ? " · ws" : ""}`;
  } catch {
    return address;
  }
}

export default function TagEditorModal(props: TagEditorModalProps) {
  const auth = useAuth();
  const applicationData = useApplicationData();

  const [name, setName] = createSignal("");
  const [description, setDescription] = createSignal("");
  const [type, setType] = createSignal<RpcTagType>("Automatic");
  const [selection, setSelection] = createSignal<RpcTagSelection>("All");
  const [providerFilterMode, setProviderFilterMode] =
    createSignal<RpcTagProviderFilterMode>("Any");
  const [providerIds, setProviderIds] = createSignal<string[]>([]);
  const [conditions, setConditions] = createSignal<RpcTagCondition[]>([]);
  const [activeIndex, setActiveIndex] = createSignal<number | null>(null);
  const [saving, setSaving] = createSignal(false);
  const [error, setError] = createSignal<string | null>(null);
  const [confirmDelete, setConfirmDelete] = createSignal(false);

  const providerOptions = createMemo(() => [
    ...[...props.providers]
      .sort((a, b) => a.order - b.order || a.name.localeCompare(b.name))
      .map((provider) => ({
        id: provider.id,
        name: provider.name,
        isFallback: false,
      })),
    { id: PUBLIC_PROVIDER_ID, name: "Public", isFallback: true },
  ]);

  createEffect(
    on(
      () => props.open,
      (open) => {
        if (!open) return;
        const tag = props.tag;
        setName(tag?.name ?? "");
        setDescription(tag?.description ?? "");
        setType(tag?.type ?? "Automatic");
        setSelection(tag?.selection ?? "All");
        setProviderFilterMode(tag?.providerFilterMode ?? "Any");
        setProviderIds([...(tag?.providerIds ?? [])]);
        setConditions(
          tag?.conditions.map((condition) => ({
            mode: condition.mode,
            capabilities: [...condition.capabilities],
          })) ?? [],
        );
        setActiveIndex(tag ? null : 0);
        if (!tag) setConditions([{ mode: "AllOf", capabilities: [] }]);
        setError(null);
        setConfirmDelete(false);
      },
    ),
  );

  const toggleProvider = (providerId: string) => {
    setProviderIds((current) =>
      current.includes(providerId)
        ? current.filter((id) => id !== providerId)
        : [...current, providerId],
    );
    setError(null);
  };

  const close = () => {
    if (!saving()) props.onClose();
  };

  const updateCondition = (index: number, patch: Partial<RpcTagCondition>) => {
    setConditions((current) =>
      current.map((condition, i) => (i === index ? { ...condition, ...patch } : condition)),
    );
    setError(null);
  };

  const removeCondition = (index: number) => {
    setConditions((current) => current.filter((_, i) => i !== index));
    const active = activeIndex();
    if (active === index) setActiveIndex(null);
    else if (active !== null && active > index) setActiveIndex(active - 1);
    setError(null);
  };

  const addCondition = () => {
    setConditions((current) => [...current, { mode: "AllOf", capabilities: [] }]);
    setActiveIndex(conditions().length - 1);
  };

  const draftTag = createMemo<ApplicationRpcTag>(() => ({
    id: props.tag?.id ?? draftTagId,
    name: name(),
    description: description(),
    type: type(),
    selection: type() === "Automatic" ? selection() : null,
    providerFilterMode: providerFilterMode(),
    providerIds: providerFilterMode() === "Any" ? [] : providerIds(),
    conditions: conditions().filter((condition) => condition.capabilities.length > 0),
  }));

  const preview = createMemo(() => {
    const draft = draftTag();
    const environment = props.environment;
    const resolved = resolveTags(props.environmentRpcs, [
      ...props.tags.filter((tag) => tag.id !== draft.id),
      draft,
    ]);
    const checksUsingTag = props.checks.filter((check) =>
      check.requirements.some((requirement) => requirement.tagId === draft.id),
    );
    const chains = [...(environment?.chains ?? [])].sort((a, b) => a.localeCompare(b));
    return {
      tagged: resolved.filter((rpc) => rpc.tagIds.includes(draft.id)).length,
      stale: resolved.filter((rpc) => rpc.invalidTagIds.includes(draft.id)).length,
      qualifying: props.environmentRpcs.filter((rpc) => tagMatchesRpc(draft, rpc)).length,
      chains: chains.map((chain) => {
        const chainRpcs = resolved
          .filter((rpc) => rpc.chain === chain)
          .sort((a, b) => a.order - b.order);
        return {
          chain,
          tagged: chainRpcs.filter((rpc) => rpc.tagIds.includes(draft.id)),
          stale: chainRpcs.filter((rpc) => rpc.invalidTagIds.includes(draft.id)).length,
          failing:
            environment === null
              ? null
              : highestCheckFailureSeverity(
                  evaluateChainChecks(chain, environment.id, resolved, checksUsingTag),
                ),
        };
      }),
    };
  });

  const save = async () => {
    const token = auth.token;
    const applicationId = applicationData.applicationId();
    if (!token || !applicationId) return;

    const validationError =
      validateName(name()) ??
      (description().length > maxDescriptionLength
        ? `Description must not exceed ${maxDescriptionLength} characters.`
        : null) ??
      (providerFilterMode() !== "Any" && providerIds().length === 0
        ? "Select at least one provider for this provider filter."
        : null) ??
      (conditions().some((condition) => condition.capabilities.length === 0)
        ? "Every condition needs at least one capability. Remove empty ones."
        : null);
    if (validationError) {
      setError(validationError);
      return;
    }

    const tag = props.tag;
    const body = {
      name: name(),
      description: description(),
      selection: type() === "Automatic" ? selection() : null,
      providerFilterMode: providerFilterMode(),
      providerIds: providerFilterMode() === "Any" ? [] : providerIds(),
      conditions: conditions(),
    };

    setSaving(true);
    setError(null);
    try {
      await apiRequest(
        token,
        tag ? "PUT" : "POST",
        tag
          ? `/api/Applications/${applicationId}/Tags/${tag.id}`
          : `/api/Applications/${applicationId}/Tags`,
        {
          body: tag ? body : { ...body, type: type() },
          fallbackError: tag ? "Failed to update tag" : "Failed to create tag",
        },
      );
      await applicationData.refreshPolicy();
      props.onClose();
    } catch (err) {
      setError(errorMessage(err, "Failed to save tag"));
    } finally {
      setSaving(false);
    }
  };

  const remove = async () => {
    const token = auth.token;
    const applicationId = applicationData.applicationId();
    const tag = props.tag;
    if (!token || !applicationId || !tag) return;
    if (!confirmDelete()) {
      setConfirmDelete(true);
      return;
    }

    setSaving(true);
    setError(null);
    try {
      await apiRequest(token, "DELETE", `/api/Applications/${applicationId}/Tags/${tag.id}`, {
        fallbackError: "Failed to delete tag. Checks may still require it.",
      });
      await applicationData.refreshPolicy();
      props.onClose();
    } catch (err) {
      setError(errorMessage(err, "Failed to delete tag"));
      setConfirmDelete(false);
    } finally {
      setSaving(false);
    }
  };

  const segment = (active: boolean) =>
    `flex-1 border px-3 py-2 text-center text-[0.65rem] font-bold uppercase tracking-wider transition-colors disabled:cursor-not-allowed ${
      active
        ? "border-b-accent/50 bg-b-accent/10 text-b-ink"
        : "border-b-border bg-b-paper text-b-ink/40 hover:text-b-ink disabled:hover:text-b-ink/40"
    }`;
  const label = "mb-2 block text-[0.65rem] font-bold uppercase tracking-widest text-b-ink/60";
  const field =
    "h-10 w-full border border-b-border bg-b-paper px-3 text-sm font-semibold text-b-ink outline-none transition-colors placeholder:text-b-ink/25 hover:border-b-border-hover focus-visible:border-b-accent/50";

  const modeLabel = (mode: RpcTagConditionMode) => (mode === "AllOf" ? "All of" : "Any of");

  const CapabilityPill = (pill: { capability: string; onRemove: () => void }) => (
    <span class="inline-flex items-center gap-1.5 border border-b-border bg-b-paper px-2 py-1 text-[0.7rem] text-b-ink">
      {formatRpcCapability(pill.capability)}
      <button
        type="button"
        onClick={(event) => {
          event.stopPropagation();
          pill.onRemove();
        }}
        class="text-b-ink/40 transition-colors hover:text-b-ink"
        title="Remove"
      >
        <CloseIcon class="size-3" />
      </button>
    </span>
  );

  return (
    <Modal open={() => props.open} onClose={close} width="max-w-5xl" flush labelledBy="tag-editor-title">
      <div class="flex items-start justify-between border-b border-b-border px-8 py-5">
        <div class="min-w-0">
          <p class="text-[0.65rem] font-bold uppercase tracking-[0.35em] text-b-accent">
            {props.tag ? "Edit tag" : "New tag"}
          </p>
          <h3
            id="tag-editor-title"
            class="mt-1 truncate font-['Anton',sans-serif] text-4xl uppercase tracking-wide text-b-ink"
          >
            {name() || "Untitled"}
          </h3>
        </div>
        <button type="button" onClick={close} class="text-b-ink/40 transition-colors hover:text-b-ink" title="Close">
          <CloseIcon class="size-5" />
        </button>
      </div>

      <div class="grid md:grid-cols-[minmax(0,1fr)_280px]">
        <div class="flex min-w-0 flex-col gap-5 px-8 py-5">
          <div class="grid grid-cols-4 gap-3">
            <div class="col-span-4 sm:col-span-1">
              <label for="tag-name" class={label}>
                Name
              </label>
              <input
                id="tag-name"
                type="text"
                value={name()}
                onInput={(event) => {
                  setName(event.currentTarget.value);
                  setError(null);
                }}
                disabled={saving()}
                placeholder="archive"
                autocomplete="off"
                class={field}
              />
            </div>
            <div class="col-span-4 sm:col-span-3">
              <label for="tag-description" class={label}>
                Description
              </label>
              <input
                id="tag-description"
                type="text"
                value={description()}
                maxLength={maxDescriptionLength}
                onInput={(event) => setDescription(event.currentTarget.value)}
                disabled={saving()}
                placeholder="What the tag means for consumers"
                class={`${field} font-normal text-b-ink/80`}
              />
            </div>
          </div>

          <div class="grid gap-4 sm:grid-cols-2">
            <div class="flex gap-1.5" role="radiogroup" aria-label="Assignment">
              <For each={[["Automatic", "Automatically"], ["Manual", "By hand"]] as const}>
                {([value, text]) => (
                  <button
                    type="button"
                    role="radio"
                    aria-checked={type() === value}
                    onClick={() => setType(value)}
                    disabled={saving() || props.tag !== null}
                    title={props.tag ? "The assignment type cannot change after creation" : undefined}
                    class={segment(type() === value)}
                  >
                    {text}
                  </button>
                )}
              </For>
            </div>
            <Show
              when={type() === "Automatic"}
              fallback={
                <p class="self-center text-[0.65rem] leading-relaxed text-b-ink/40">
                  Assigned per RPC in the RPCs tab. Only RPCs passing the conditions can get it.
                </p>
              }
            >
              <div class="flex gap-1.5" role="radiogroup" aria-label="Selection per chain">
                <For each={[["All", "Every match"], ["First", "First match only"]] as const}>
                  {([value, text]) => (
                    <button
                      type="button"
                      role="radio"
                      aria-checked={selection() === value}
                      onClick={() => setSelection(value)}
                      disabled={saving()}
                      class={segment(selection() === value)}
                    >
                      {text}
                    </button>
                  )}
                </For>
              </div>
            </Show>
          </div>

          <div>
            <p class="mb-2 text-[0.65rem] font-bold uppercase tracking-widest text-b-ink/60">
              Providers{" "}
              <span class="text-b-ink/30">
                ·{" "}
                {providerFilterMode() === "Any"
                  ? "any provider qualifies"
                  : providerFilterMode() === "Only"
                    ? "only RPCs from the selected providers qualify"
                    : "RPCs from the selected providers are excluded"}
              </span>
            </p>
            <div class="flex gap-1.5" role="radiogroup" aria-label="Provider filter">
              <For
                each={[
                  ["Any", "Any provider"],
                  ["Only", "Only selected"],
                  ["Except", "Except selected"],
                ] as const}
              >
                {([value, text]) => (
                  <button
                    type="button"
                    role="radio"
                    aria-checked={providerFilterMode() === value}
                    onClick={() => {
                      setProviderFilterMode(value);
                      setError(null);
                    }}
                    disabled={saving()}
                    class={segment(providerFilterMode() === value)}
                  >
                    {text}
                  </button>
                )}
              </For>
            </div>
            <Show when={providerFilterMode() !== "Any"}>
              <div
                class={`mt-2 border bg-b-paper/40 p-3 ${
                  providerIds().length === 0
                    ? "border-dashed border-amber-500/40"
                    : "border-b-border"
                }`}
              >
                <div class="flex flex-wrap gap-1.5">
                  <For each={providerOptions()}>
                    {(option) => {
                      const selected = () => providerIds().includes(option.id);
                      return (
                        <button
                          type="button"
                          onClick={() => toggleProvider(option.id)}
                          disabled={saving()}
                          aria-pressed={selected()}
                          class={`inline-flex items-center gap-1.5 border px-2.5 py-1.5 text-xs font-semibold transition-colors disabled:opacity-40 ${
                            selected()
                              ? providerFilterMode() === "Except"
                                ? "border-amber-500/50 bg-amber-500/15 text-amber-200"
                                : "border-b-accent/50 bg-b-accent/15 text-b-ink"
                              : "border-b-border bg-b-paper text-b-ink/50 hover:border-b-border-hover hover:text-b-ink"
                          }`}
                        >
                          <span
                            class={`flex size-3.5 items-center justify-center border ${
                              selected()
                                ? providerFilterMode() === "Except"
                                  ? "border-amber-400 bg-amber-500/30 text-amber-200"
                                  : "border-b-accent bg-b-accent/30 text-b-ink"
                                : "border-b-border bg-b-field"
                            }`}
                          >
                            <Show when={selected()}>
                              <CheckmarkIcon class="size-2.5" />
                            </Show>
                          </span>
                          <span>{option.name}</span>
                          <Show when={option.isFallback}>
                            <span class="text-[0.55rem] font-bold uppercase tracking-wider text-b-ink/40">
                              fallback
                            </span>
                          </Show>
                        </button>
                      );
                    }}
                  </For>
                </div>
                <Show when={providerIds().length === 0}>
                  <p class="mt-2 text-[0.65rem] font-bold uppercase tracking-wider text-amber-300/80">
                    Select at least one provider
                  </p>
                </Show>
              </div>
            </Show>
          </div>

          <div>
            <p class="mb-2 text-[0.65rem] font-bold uppercase tracking-widest text-b-ink/60">
              Conditions{" "}
              <span class="text-b-ink/30">
                ·{" "}
                {conditions().length === 0
                  ? "none, every RPC qualifies"
                  : "an RPC needs to pass every one"}
              </span>
            </p>
            <div class="flex flex-col">
              <Index each={conditions()}>
                {(condition, index) => (
                  <>
                    <Show when={index > 0}>
                      <div class="flex items-center gap-2 py-1.5 pl-4">
                        <span class="h-3 w-px bg-b-border" />
                        <span class="text-[0.6rem] font-bold uppercase tracking-[0.3em] text-b-ink/30">
                          and
                        </span>
                      </div>
                    </Show>
                    <Show
                      when={activeIndex() === index}
                      fallback={
                        <div
                          role="button"
                          tabindex="0"
                          onClick={() => setActiveIndex(index)}
                          onKeyDown={(event) => {
                            if (event.key === "Enter") setActiveIndex(index);
                          }}
                          class={`flex cursor-pointer items-center gap-3 border px-4 py-2.5 transition-colors hover:border-b-border-hover ${
                            condition().capabilities.length === 0
                              ? "border-dashed border-amber-500/40"
                              : "border-b-border bg-b-paper/40"
                          }`}
                        >
                          <span class="w-14 shrink-0 text-[0.6rem] font-bold uppercase tracking-widest text-b-ink/50">
                            {modeLabel(condition().mode)}
                          </span>
                          <span class="flex min-w-0 flex-1 flex-wrap items-center gap-1.5">
                            <For each={condition().capabilities}>
                              {(capability) => (
                                <CapabilityPill
                                  capability={capability}
                                  onRemove={() =>
                                    updateCondition(index, {
                                      capabilities: condition().capabilities.filter(
                                        (item) => item !== capability,
                                      ),
                                    })
                                  }
                                />
                              )}
                            </For>
                            <Show when={condition().capabilities.length === 0}>
                              <span class="text-[0.65rem] font-bold uppercase tracking-wider text-amber-300/80">
                                No capabilities selected
                              </span>
                            </Show>
                          </span>
                          <span class="flex shrink-0 items-center gap-3 text-b-ink/40">
                            <PencilIcon class="size-3.5" />
                            <button
                              type="button"
                              onClick={(event) => {
                                event.stopPropagation();
                                removeCondition(index);
                              }}
                              class="transition-colors hover:text-red-400"
                              title="Remove condition"
                            >
                              <CloseIcon class="size-3.5" />
                            </button>
                          </span>
                        </div>
                      }
                    >
                      <div class="border border-b-accent/40 bg-b-accent/5">
                        <div class="flex flex-wrap items-center gap-3 px-4 pt-3">
                          <span class="flex w-40 shrink-0 gap-1.5">
                            <For each={["AllOf", "AnyOf"] as const}>
                              {(mode) => (
                                <button
                                  type="button"
                                  onClick={() => updateCondition(index, { mode })}
                                  disabled={saving()}
                                  class={segment(condition().mode === mode)}
                                >
                                  {modeLabel(mode)}
                                </button>
                              )}
                            </For>
                          </span>
                          <span class="flex min-w-0 flex-1 flex-wrap items-center gap-1.5">
                            <For each={condition().capabilities}>
                              {(capability) => (
                                <CapabilityPill
                                  capability={capability}
                                  onRemove={() =>
                                    updateCondition(index, {
                                      capabilities: condition().capabilities.filter(
                                        (item) => item !== capability,
                                      ),
                                    })
                                  }
                                />
                              )}
                            </For>
                            <span class="text-[0.6rem] font-bold uppercase tracking-widest text-b-ink/30">
                              {condition().mode === "AllOf" ? "· every one is required" : "· any one is enough"}
                            </span>
                          </span>
                          <span class="flex shrink-0 items-center gap-3 text-b-ink/40">
                            <button
                              type="button"
                              onClick={() => setActiveIndex(null)}
                              class="text-[0.6rem] font-bold uppercase tracking-widest transition-colors hover:text-b-ink"
                            >
                              Done
                            </button>
                            <button
                              type="button"
                              onClick={() => removeCondition(index)}
                              class="transition-colors hover:text-red-400"
                              title="Remove condition"
                            >
                              <CloseIcon class="size-3.5" />
                            </button>
                          </span>
                        </div>
                        <div class="m-4 border border-b-border bg-b-paper px-4 py-4">
                          <CapabilityChecklist
                            selected={condition().capabilities}
                            onChange={(capabilities) => updateCondition(index, { capabilities })}
                            disabled={saving()}
                          />
                        </div>
                      </div>
                    </Show>
                  </>
                )}
              </Index>
              <button
                type="button"
                onClick={addCondition}
                disabled={saving()}
                class="mt-2 flex items-center justify-center gap-2 border border-dashed border-b-border py-2 text-[0.65rem] font-bold uppercase tracking-wider text-b-accent transition-colors hover:border-b-accent/50 disabled:opacity-40"
              >
                <PlusIcon class="size-3" /> Add condition
              </button>
            </div>
          </div>

          <Show when={error()}>
            <p class="flex items-start gap-2 border border-red-500/40 bg-red-500/10 px-3 py-2.5 text-[0.65rem] font-bold uppercase leading-snug text-red-400">
              <WarningIcon class="mt-px size-3.5 shrink-0" />
              {error()}
            </p>
          </Show>
        </div>

        <aside class="flex min-h-0 flex-col border-t border-b-border bg-b-paper/30 px-6 py-5 md:border-t-0 md:border-l">
          <p class="text-[0.65rem] font-bold uppercase tracking-widest text-b-ink/60">
            Preview · {props.environment?.name ?? "no environment"}
          </p>
          <p class="mt-2 font-['Anton',sans-serif] text-3xl text-b-ink">
            {preview().tagged}{" "}
            <span class="text-base text-b-ink/40">of {props.environmentRpcs.length} RPCs</span>
          </p>
          <Show when={type() === "Manual"}>
            <p class="mt-1 text-[0.65rem] font-bold uppercase tracking-wider text-b-ink/40">
              {preview().qualifying} can be assigned
            </p>
          </Show>
          <Show when={preview().stale > 0}>
            <p class="mt-1 inline-flex items-center gap-1.5 text-[0.65rem] font-bold uppercase tracking-wider text-amber-300">
              <WarningIcon class="size-3" /> {preview().stale} assigned, stale
            </p>
          </Show>
          <div class="mt-4 flex max-h-96 flex-col overflow-y-auto pr-1">
            <For each={preview().chains}>
              {(entry) => (
                <div class="flex items-center justify-between gap-3 border-b border-b-border/50 py-2">
                  <span class="shrink-0 font-['Anton',sans-serif] text-sm tracking-wide text-b-ink/80">
                    {entry.chain}
                  </span>
                  <span class="flex min-w-0 items-center gap-2 text-[0.65rem] font-bold">
                    <Show
                      when={entry.tagged.length > 0}
                      fallback={
                        <span
                          class={
                            entry.failing === "Red"
                              ? "text-red-400"
                              : entry.failing === "Yellow"
                                ? "text-amber-300"
                                : "text-b-ink/25"
                          }
                        >
                          {entry.failing ? "none · check fails" : "none"}
                        </span>
                      }
                    >
                      <span class="truncate text-b-ink/50" title={entry.tagged.map((rpc) => rpc.address).join("\n")}>
                        {hostOf(entry.tagged[0].address)}
                      </span>
                      <Show when={entry.tagged.length > 1}>
                        <span class="shrink-0 text-b-ink/35">+{entry.tagged.length - 1}</span>
                      </Show>
                      <Show when={entry.failing}>
                        <WarningIcon
                          class={`size-3 shrink-0 ${entry.failing === "Red" ? "text-red-400" : "text-amber-300"}`}
                        />
                      </Show>
                    </Show>
                    <Show when={entry.stale > 0}>
                      <span class="shrink-0 text-amber-300">{entry.stale} stale</span>
                    </Show>
                  </span>
                </div>
              )}
            </For>
            <Show when={preview().chains.length === 0}>
              <p class="py-2 text-[0.65rem] text-b-ink/40">No chains in this environment.</p>
            </Show>
          </div>
          <Show when={type() === "Automatic" && selection() === "First"}>
            <p class="mt-4 text-[0.65rem] leading-relaxed text-b-ink/40">
              First match only: the highest-priority passing RPC of each chain.
            </p>
          </Show>
        </aside>
      </div>

      <div class="flex items-center gap-3 border-t border-b-border px-8 py-4">
        <Show when={props.tag}>
          <button
            type="button"
            onClick={() => void remove()}
            disabled={saving()}
            class={`btn btn-md btn-interactive btn-disabled ${
              confirmDelete()
                ? "btn-danger"
                : "border border-b-border bg-b-field text-red-400 hover:border-red-500/40"
            }`}
          >
            {confirmDelete()
              ? props.tag!.type === "Manual"
                ? "Delete tag and its assignments"
                : "Confirm delete"
              : "Delete"}
          </button>
        </Show>
        <span class="flex-1" />
        <button
          type="button"
          onClick={close}
          disabled={saving()}
          class="btn btn-md btn-interactive btn-disabled btn-secondary"
        >
          Cancel
        </button>
        <button
          type="button"
          onClick={() => void save()}
          disabled={saving()}
          class="btn btn-md btn-interactive btn-disabled btn-primary"
        >
          <Show when={saving()}>
            <LoadingSpinner class="size-3.5 text-b-paper" />
          </Show>
          {saving() ? "Saving…" : "Save"}
        </button>
      </div>
    </Modal>
  );
}
