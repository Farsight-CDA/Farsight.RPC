import { createEffect, createMemo, createSignal, For, Index, on, Show } from "solid-js";
import Modal from "../Modal";
import LoadingSpinner from "../LoadingSpinner";
import ChevronDownIcon from "../icons/ChevronDownIcon";
import CloseIcon from "../icons/CloseIcon";
import PlusIcon from "../icons/PlusIcon";
import WarningIcon from "../icons/WarningIcon";
import { useAuth } from "../../lib/auth";
import {
  useApplicationData,
  type ApplicationEnvironmentSummary,
  type ApplicationRpc,
  type ApplicationRpcCheck,
  type ApplicationRpcTag,
  type RpcCheckSeverity,
} from "../../lib/application-data";
import { apiRequest, errorMessage } from "../../lib/api";
import { evaluateChainChecks } from "../../lib/rpc-policy";

type RequirementDraft = { tagId: string; minCount: string };

type CheckEditorModalProps = {
  open: boolean;
  // The check to edit, or null to create one.
  check: ApplicationRpcCheck | null;
  onClose: () => void;
  environment: ApplicationEnvironmentSummary | null;
  environmentRpcs: readonly ApplicationRpc[];
  tags: readonly ApplicationRpcTag[];
};

function parseMinCount(value: string): number | null {
  if (!/^\d+$/.test(value.trim())) return null;
  const parsed = Number.parseInt(value, 10);
  return parsed > 0 ? parsed : null;
}

export default function CheckEditorModal(props: CheckEditorModalProps) {
  const auth = useAuth();
  const applicationData = useApplicationData();

  const [severity, setSeverity] = createSignal<RpcCheckSeverity>("Yellow");
  const [requirements, setRequirements] = createSignal<RequirementDraft[]>([]);
  const [saving, setSaving] = createSignal(false);
  const [error, setError] = createSignal<string | null>(null);
  const [confirmDelete, setConfirmDelete] = createSignal(false);

  const sortedTags = createMemo(() =>
    [...props.tags].sort((a, b) => a.name.localeCompare(b.name)),
  );

  createEffect(
    on(
      () => props.open,
      (open) => {
        if (!open) return;
        const check = props.check;
        setSeverity(check?.severity ?? "Yellow");
        setRequirements(
          check?.requirements.map((requirement) => ({
            tagId: requirement.tagId,
            minCount: String(requirement.minCount),
          })) ?? [{ tagId: sortedTags()[0]?.id ?? "", minCount: "1" }],
        );
        setError(null);
        setConfirmDelete(false);
      },
    ),
  );

  const close = () => {
    if (!saving()) props.onClose();
  };

  const updateRequirement = (index: number, patch: Partial<RequirementDraft>) => {
    setRequirements((current) =>
      current.map((requirement, i) => (i === index ? { ...requirement, ...patch } : requirement)),
    );
    setError(null);
  };

  const unusedTags = () =>
    sortedTags().filter((tag) => !requirements().some((requirement) => requirement.tagId === tag.id));

  const validationError = (): string | null => {
    const drafts = requirements();
    if (drafts.length === 0) return "Add at least one requirement.";
    if (drafts.some((requirement) => !props.tags.some((tag) => tag.id === requirement.tagId)))
      return "Select a tag for every requirement.";
    if (drafts.some((requirement) => parseMinCount(requirement.minCount) === null))
      return "Minimum counts must be whole numbers greater than zero.";
    return null;
  };

  // Chains of the selected environment where the edited check would fail right now.
  const failingChains = createMemo(() => {
    const environment = props.environment;
    if (!environment || validationError()) return null;
    const draft: ApplicationRpcCheck = {
      id: props.check?.id ?? "draft-check",
      severity: severity(),
      requirements: requirements().map((requirement) => ({
        tagId: requirement.tagId,
        minCount: parseMinCount(requirement.minCount)!,
      })),
    };
    return [...environment.chains]
      .sort((a, b) => a.localeCompare(b))
      .filter(
        (chain) =>
          evaluateChainChecks(chain, environment.id, props.environmentRpcs, [draft]).length > 0,
      );
  });

  const save = async () => {
    const token = auth.token;
    const applicationId = applicationData.applicationId();
    if (!token || !applicationId) return;
    const invalid = validationError();
    if (invalid) {
      setError(invalid);
      return;
    }

    const check = props.check;
    setSaving(true);
    setError(null);
    try {
      await apiRequest(
        token,
        check ? "PUT" : "POST",
        check
          ? `/api/Applications/${applicationId}/Checks/${check.id}`
          : `/api/Applications/${applicationId}/Checks`,
        {
          body: {
            severity: severity(),
            requirements: requirements().map((requirement) => ({
              tagId: requirement.tagId,
              minCount: parseMinCount(requirement.minCount)!,
            })),
          },
          fallbackError: check ? "Failed to update check" : "Failed to create check",
        },
      );
      await applicationData.refreshApplication();
      props.onClose();
    } catch (err) {
      setError(errorMessage(err, "Failed to save check"));
    } finally {
      setSaving(false);
    }
  };

  const remove = async () => {
    const token = auth.token;
    const applicationId = applicationData.applicationId();
    const check = props.check;
    if (!token || !applicationId || !check) return;
    if (!confirmDelete()) {
      setConfirmDelete(true);
      return;
    }

    setSaving(true);
    setError(null);
    try {
      await apiRequest(token, "DELETE", `/api/Applications/${applicationId}/Checks/${check.id}`, {
        fallbackError: "Failed to delete check",
      });
      await applicationData.refreshApplication();
      props.onClose();
    } catch (err) {
      setError(errorMessage(err, "Failed to delete check"));
      setConfirmDelete(false);
    } finally {
      setSaving(false);
    }
  };

  const field =
    "h-10 border border-b-border bg-b-paper px-3 text-sm font-semibold text-b-ink outline-none transition-colors hover:border-b-border-hover focus-visible:border-b-accent/50 disabled:opacity-50";

  return (
    <Modal open={() => props.open} onClose={close} width="max-w-xl" flush labelledBy="check-editor-title">
      <div class="flex items-start justify-between border-b border-b-border px-8 py-5">
        <div>
          <p class="text-[0.65rem] font-bold uppercase tracking-[0.35em] text-b-accent">
            {props.check ? "Edit check" : "New check"}
          </p>
          <h3
            id="check-editor-title"
            class="mt-1 font-['Anton',sans-serif] text-3xl uppercase tracking-wide text-b-ink"
          >
            Per-chain requirement
          </h3>
        </div>
        <button type="button" onClick={close} class="text-b-ink/40 transition-colors hover:text-b-ink" title="Close">
          <CloseIcon class="size-5" />
        </button>
      </div>

      <div class="flex flex-col gap-6 px-8 py-6">
        <div>
          <p class="mb-2 text-[0.65rem] font-bold uppercase tracking-widest text-b-ink/60">Severity</p>
          <div class="grid grid-cols-2 gap-1.5" role="radiogroup" aria-label="Severity">
            <For each={["Yellow", "Red"] as const}>
              {(value) => (
                <button
                  type="button"
                  role="radio"
                  aria-checked={severity() === value}
                  onClick={() => setSeverity(value)}
                  disabled={saving()}
                  class={`flex items-center justify-center gap-2 border px-3 py-2 text-[0.65rem] font-bold uppercase tracking-wider transition-colors ${
                    severity() === value
                      ? value === "Red"
                        ? "border-red-500/50 bg-red-500/15 text-red-400"
                        : "border-amber-500/50 bg-amber-500/15 text-amber-300"
                      : "border-b-border bg-b-paper text-b-ink/40 hover:text-b-ink"
                  }`}
                >
                  <WarningIcon class="size-3.5" />
                  {value}
                </button>
              )}
            </For>
          </div>
        </div>

        <div>
          <p class="mb-1 text-[0.65rem] font-bold uppercase tracking-widest text-b-ink/60">
            Requirements
          </p>
          <p class="mb-3 text-[0.65rem] text-b-ink/40">
            Every chain needs at least this many RPCs carrying each tag.
          </p>
          <div class="flex flex-col gap-2">
            <Index each={requirements()}>
              {(requirement, index) => (
                <div class="flex items-center gap-2">
                  <span class="font-mono text-xs font-bold text-b-ink/50">≥</span>
                  <input
                    type="text"
                    inputmode="numeric"
                    value={requirement().minCount}
                    onInput={(event) => updateRequirement(index, { minCount: event.currentTarget.value })}
                    disabled={saving()}
                    aria-label="Minimum RPC count"
                    class={`${field} w-16 text-center`}
                  />
                  <div class="relative min-w-0 flex-1">
                    <select
                      value={requirement().tagId}
                      onChange={(event) => updateRequirement(index, { tagId: event.currentTarget.value })}
                      disabled={saving()}
                      aria-label="Tag"
                      class={`${field} w-full cursor-pointer appearance-none pr-9`}
                    >
                      <For
                        each={sortedTags().filter(
                          (tag) =>
                            tag.id === requirement().tagId ||
                            !requirements().some((other) => other.tagId === tag.id),
                        )}
                      >
                        {(tag) => (
                          <option value={tag.id} class="bg-b-field">
                            {tag.name}
                          </option>
                        )}
                      </For>
                    </select>
                    <ChevronDownIcon class="pointer-events-none absolute right-3 top-1/2 size-4 -translate-y-1/2 text-b-ink/50" />
                  </div>
                  <button
                    type="button"
                    onClick={() => setRequirements((current) => current.filter((_, i) => i !== index))}
                    disabled={saving() || requirements().length === 1}
                    class="flex size-10 shrink-0 items-center justify-center border border-b-border text-b-ink/50 transition-colors hover:text-red-400 disabled:opacity-30"
                    title="Remove requirement"
                  >
                    <CloseIcon class="size-3.5" />
                  </button>
                </div>
              )}
            </Index>
            <button
              type="button"
              onClick={() => {
                const next = unusedTags()[0];
                if (next) setRequirements((current) => [...current, { tagId: next.id, minCount: "1" }]);
              }}
              disabled={saving() || unusedTags().length === 0}
              class="flex items-center justify-center gap-2 border border-dashed border-b-border py-2 text-[0.65rem] font-bold uppercase tracking-wider text-b-accent transition-colors hover:border-b-accent/50 disabled:opacity-40"
            >
              <PlusIcon class="size-3" /> Add requirement
            </button>
          </div>
        </div>

        <Show when={failingChains()}>
          {(chains) => (
            <p
              class={`text-[0.7rem] leading-relaxed ${
                chains().length === 0
                  ? "text-green-400/80"
                  : severity() === "Red"
                    ? "text-red-300"
                    : "text-amber-300"
              }`}
            >
              <Show
                when={chains().length > 0}
                fallback={<>Passes on every chain in {props.environment?.name}.</>}
              >
                Fails on {chains().length} of {props.environment?.chains.length} chains in{" "}
                {props.environment?.name}: {chains().join(", ")}
              </Show>
            </p>
          )}
        </Show>

        <Show when={error()}>
          <p class="flex items-start gap-2 border border-red-500/40 bg-red-500/10 px-3 py-2.5 text-[0.65rem] font-bold uppercase leading-snug text-red-400">
            <WarningIcon class="mt-px size-3.5 shrink-0" />
            {error()}
          </p>
        </Show>
      </div>

      <div class="flex items-center gap-3 border-t border-b-border px-8 py-4">
        <Show when={props.check}>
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
            {confirmDelete() ? "Confirm delete" : "Delete"}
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
