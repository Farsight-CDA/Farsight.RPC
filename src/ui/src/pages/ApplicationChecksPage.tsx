import { createMemo, createSignal, For, Index, Show } from "solid-js";
import { A, useParams } from "@solidjs/router";
import CheckSeverityBadge from "../components/CheckSeverityBadge";
import LoadingSpinner from "../components/LoadingSpinner";
import Modal from "../components/Modal";
import RpcTagChip from "../components/RpcTagChip";
import CheckIcon from "../components/icons/CheckIcon";
import CheckmarkIcon from "../components/icons/CheckmarkIcon";
import ChevronDownIcon from "../components/icons/ChevronDownIcon";
import CloseIcon from "../components/icons/CloseIcon";
import EmptyStateIcon from "../components/icons/EmptyStateIcon";
import PencilIcon from "../components/icons/PencilIcon";
import PlusIcon from "../components/icons/PlusIcon";
import TrashIcon from "../components/icons/TrashIcon";
import WarningIcon from "../components/icons/WarningIcon";
import { useAuth } from "../lib/auth";
import {
  useApplicationData,
  type ApplicationRpcCheck,
  type RpcCheckSeverity,
} from "../lib/application-data";
import { evaluateChainChecks } from "../lib/check-validation";
import { useEnvironment } from "../lib/environment-context";
import { readErrorMessage } from "../lib/error-groups";
import {
  nameValidationHint,
  nameValidationPattern,
  validateName,
} from "../lib/name-validation";

type RequirementDraft = {
  tagId: string;
  minCount: string;
};

const severityOptions: { value: RpcCheckSeverity; selected: string; idle: string }[] = [
  {
    value: "Yellow",
    selected: "border-amber-500/50 bg-amber-500/15 text-amber-300",
    idle: "border-b-border bg-b-paper text-b-ink/50 hover:border-amber-500/30 hover:text-amber-300",
  },
  {
    value: "Red",
    selected: "border-red-500/50 bg-red-500/15 text-red-400",
    idle: "border-b-border bg-b-paper text-b-ink/50 hover:border-red-500/30 hover:text-red-400",
  },
];

function parseMinCount(value: string): number | null {
  if (!/^\d+$/.test(value.trim())) return null;
  const parsed = Number.parseInt(value, 10);
  return parsed > 0 ? parsed : null;
}

export default function ApplicationChecksPage() {
  const auth = useAuth();
  const params = useParams();
  const applicationData = useApplicationData();
  const environment = useEnvironment();

  const checks = applicationData.checks.data;
  const checksState = applicationData.checks.state;
  const checksError = applicationData.checks.error;
  const tags = applicationData.tags.data;
  const rpcs = applicationData.rpcs.data;

  const [isModalOpen, setIsModalOpen] = createSignal(false);
  const [editingCheck, setEditingCheck] = createSignal<ApplicationRpcCheck | null>(null);
  const [name, setName] = createSignal("");
  const [severity, setSeverity] = createSignal<RpcCheckSeverity>("Yellow");
  const [requirements, setRequirements] = createSignal<RequirementDraft[]>([]);
  const [modalError, setModalError] = createSignal<string | null>(null);
  const [modalLoading, setModalLoading] = createSignal(false);

  const [checkToDelete, setCheckToDelete] = createSignal<ApplicationRpcCheck | null>(null);
  const [deleteError, setDeleteError] = createSignal<string | null>(null);
  const [deleteLoading, setDeleteLoading] = createSignal(false);

  const sortedChecks = createMemo(() =>
    [...checks()].sort((a, b) => a.name.localeCompare(b.name)),
  );

  const sortedTags = createMemo(() =>
    [...tags()].sort((a, b) => a.name.localeCompare(b.name)),
  );

  const tagsById = createMemo(() => new Map(tags().map((tag) => [tag.id, tag])));

  const selectedEnvironment = createMemo(
    () =>
      environment
        .environments()
        .find((env) => env.id === environment.selectedEnvironmentId()) ?? null,
  );

  const failingChains = (check: ApplicationRpcCheck) => {
    const env = selectedEnvironment();
    if (!env) return [];
    return [...env.chains]
      .sort((a, b) => a.localeCompare(b))
      .filter(
        (chain) => evaluateChainChecks(chain, env.id, rpcs(), [check]).length > 0,
      );
  };

  const rpcsHref = (chain?: string) => {
    const query = new URLSearchParams();
    const environmentId = environment.selectedEnvironmentId();
    if (environmentId) query.set("environment", environmentId);
    if (chain) query.set("chain", chain);
    const search = query.toString();
    return `/applications/${params.applicationId}/rpcs${search ? `?${search}` : ""}`;
  };

  const tagsHref = () => {
    const environmentId = environment.selectedEnvironmentId();
    return `/applications/${params.applicationId}/tags${
      environmentId ? `?environment=${environmentId}` : ""
    }`;
  };

  const openCreateModal = () => {
    setEditingCheck(null);
    setName("");
    setSeverity("Yellow");
    setRequirements([{ tagId: sortedTags()[0]?.id ?? "", minCount: "1" }]);
    setModalError(null);
    setIsModalOpen(true);
  };

  const openEditModal = (check: ApplicationRpcCheck) => {
    setEditingCheck(check);
    setName(check.name);
    setSeverity(check.severity);
    setRequirements(
      check.requirements.map((requirement) => ({
        tagId: requirement.tagId,
        minCount: String(requirement.minCount),
      })),
    );
    setModalError(null);
    setIsModalOpen(true);
  };

  const closeModal = () => {
    if (!modalLoading()) setIsModalOpen(false);
  };

  const closeDeleteModal = () => {
    if (!deleteLoading()) setCheckToDelete(null);
  };

  const updateRequirement = (index: number, patch: Partial<RequirementDraft>) => {
    setRequirements((current) =>
      current.map((requirement, i) =>
        i === index ? { ...requirement, ...patch } : requirement,
      ),
    );
    setModalError(null);
  };

  const unusedTags = () => {
    const used = new Set(requirements().map((requirement) => requirement.tagId));
    return sortedTags().filter((tag) => !used.has(tag.id));
  };

  const addRequirement = () => {
    const next = unusedTags()[0];
    if (!next) return;
    setRequirements((current) => [...current, { tagId: next.id, minCount: "1" }]);
    setModalError(null);
  };

  const removeRequirement = (index: number) => {
    setRequirements((current) => current.filter((_, i) => i !== index));
    setModalError(null);
  };

  const validateRequirements = (): string | null => {
    const drafts = requirements();
    if (drafts.length === 0) return "At least one requirement is required.";
    if (drafts.some((requirement) => !tagsById().has(requirement.tagId)))
      return "Select a tag for every requirement.";
    if (new Set(drafts.map((requirement) => requirement.tagId)).size !== drafts.length)
      return "Requirements must not reference a tag more than once.";
    if (drafts.some((requirement) => parseMinCount(requirement.minCount) === null))
      return "Requirement minimum count must be a whole number greater than zero.";
    return null;
  };

  const handleSave = async () => {
    const token = auth.token;
    const appId = applicationData.applicationId();
    if (!token || !appId) return;

    const validationError = validateName(name()) ?? validateRequirements();
    if (validationError) {
      setModalError(validationError);
      return;
    }

    setModalError(null);
    setModalLoading(true);
    try {
      const check = editingCheck();
      const body = {
        name: name(),
        severity: severity(),
        requirements: requirements().map((requirement) => ({
          tagId: requirement.tagId,
          minCount: parseMinCount(requirement.minCount)!,
        })),
      };

      const response = await fetch(
        check
          ? `/api/Applications/${appId}/Checks/${check.id}`
          : `/api/Applications/${appId}/Checks`,
        {
          method: check ? "PUT" : "POST",
          headers: {
            "Content-Type": "application/json",
            Authorization: `Bearer ${token}`,
          },
          body: JSON.stringify(body),
        },
      );

      if (!response.ok) {
        const fallback = check ? "Failed to update check" : "Failed to create check";
        throw new Error(await readErrorMessage(response, fallback, fallback));
      }

      setIsModalOpen(false);
      await applicationData.refreshApplication();
    } catch (err) {
      setModalError(err instanceof Error ? err.message : "Failed to save check");
    } finally {
      setModalLoading(false);
    }
  };

  const handleDelete = async () => {
    const token = auth.token;
    const appId = applicationData.applicationId();
    const check = checkToDelete();
    if (!token || !appId || !check) return;

    setDeleteError(null);
    setDeleteLoading(true);
    try {
      const response = await fetch(`/api/Applications/${appId}/Checks/${check.id}`, {
        method: "DELETE",
        headers: { Authorization: `Bearer ${token}` },
      });
      if (!response.ok) {
        const fallback = "Failed to delete check";
        throw new Error(await readErrorMessage(response, fallback, fallback));
      }
      setCheckToDelete(null);
      await applicationData.refreshApplication();
    } catch (err) {
      setDeleteError(err instanceof Error ? err.message : "Failed to delete check");
    } finally {
      setDeleteLoading(false);
    }
  };

  const isBusy = () =>
    modalLoading() || deleteLoading() || checksState() === "refreshing";

  return (
    <>
      <div class="flex min-h-0 flex-1 flex-col">
        <section class="flex min-h-0 flex-1 flex-col border border-b-border bg-b-field overflow-hidden">
          <div class="border-b border-b-border bg-b-paper/30 px-6 py-4">
            <div class="flex flex-col gap-4 sm:flex-row sm:items-end sm:justify-between">
              <div class="flex items-center gap-3">
                <div class="flex size-10 items-center justify-center border border-b-accent/30 bg-b-accent/10">
                  <CheckIcon class="size-5 text-b-accent" />
                </div>
                <div>
                  <h2 class="font-['Anton',sans-serif] text-xl uppercase tracking-wide text-b-ink">
                    Checks
                  </h2>
                  <p class="text-xs font-bold uppercase tracking-widest text-b-ink/50">
                    Minimum tagged RPCs per chain
                  </p>
                </div>
              </div>
              <button
                type="button"
                onClick={openCreateModal}
                disabled={isBusy() || tags().length === 0}
                title={tags().length === 0 ? "Create a tag first" : undefined}
                class="btn btn-md btn-interactive btn-disabled btn-primary shrink-0"
              >
                <PlusIcon class="size-3.5" />
                New check
              </button>
            </div>
          </div>

          <div class="min-h-0 flex-1 overflow-y-auto">
            <Show when={checksState() === "pending" || checksState() === "refreshing"}>
              <div class="flex items-center justify-center gap-3 py-8 text-xs font-bold uppercase tracking-widest text-b-ink/80">
                <LoadingSpinner class="size-4" />
                {checksState() === "refreshing" ? "Updating checks…" : "Loading checks…"}
              </div>
            </Show>

            <Show when={checksError()}>
              <div class="px-6 py-4">
                <p class="border border-red-500/40 bg-red-500/10 px-3 py-3 text-xs font-bold uppercase leading-snug text-red-400">
                  {checksError()!.message}
                </p>
              </div>
            </Show>

            <Show
              when={
                !checksError() &&
                (checksState() === "ready" || checksState() === "refreshing") &&
                sortedChecks().length > 0
              }
            >
              <div class="flex flex-col gap-3">
                <For each={sortedChecks()}>
                  {(check) => (
                    <div class="flex flex-col gap-3 border border-b-border bg-b-paper/40 p-4 shadow-[0_1px_0_rgba(0,0,0,0.35)] transition-colors hover:border-b-border-hover sm:flex-row sm:items-center sm:justify-between">
                      <div class="min-w-0 flex-1">
                        <div class="flex flex-col gap-2">
                          <div class="flex min-w-0 items-center gap-3">
                            <CheckSeverityBadge severity={check.severity} />
                            <span class="min-w-0 truncate font-['Anton',sans-serif] text-lg tracking-wide text-b-ink">
                              {check.name}
                            </span>
                          </div>
                          <div class="flex flex-wrap items-center gap-2">
                            <span class="text-[0.65rem] font-bold uppercase tracking-widest text-b-ink/50">
                              Requires per chain:
                            </span>
                            <For each={check.requirements}>
                              {(requirement) => (
                                <span class="inline-flex items-center gap-1.5">
                                  <span class="font-mono text-xs font-bold text-b-ink/70">
                                    ≥{requirement.minCount}×
                                  </span>
                                  <Show
                                    when={tagsById().get(requirement.tagId)}
                                    fallback={
                                      <span class="text-[0.65rem] font-bold uppercase text-b-ink/40">
                                        Unknown tag
                                      </span>
                                    }
                                  >
                                    {(tag) => <RpcTagChip tag={tag()} />}
                                  </Show>
                                </span>
                              )}
                            </For>
                          </div>
                          <Show when={selectedEnvironment()}>
                            <Show
                              when={failingChains(check).length > 0}
                              fallback={
                                <p class="inline-flex items-center gap-1.5 text-[0.65rem] font-bold uppercase tracking-widest text-green-400">
                                  <CheckmarkIcon class="size-3" />
                                  <Show
                                    when={selectedEnvironment()!.chains.length > 0}
                                    fallback={`No chains in ${selectedEnvironment()!.name}`}
                                  >
                                    Passing on all chains in {selectedEnvironment()!.name}
                                  </Show>
                                </p>
                              }
                            >
                              <div class="flex flex-wrap items-center gap-2">
                                <span
                                  class={`text-[0.65rem] font-bold uppercase tracking-widest ${
                                    check.severity === "Red" ? "text-red-400" : "text-amber-300"
                                  }`}
                                >
                                  Failing in {selectedEnvironment()!.name}:
                                </span>
                                <For each={failingChains(check)}>
                                  {(chain) => (
                                    <A
                                      href={rpcsHref(chain)}
                                      class={`inline-flex items-center border px-2 py-0.5 text-[0.65rem] font-bold uppercase tracking-wider transition-colors ${
                                        check.severity === "Red"
                                          ? "border-red-500/30 bg-red-500/10 text-red-400 hover:border-red-500/60"
                                          : "border-amber-500/30 bg-amber-500/10 text-amber-300 hover:border-amber-500/60"
                                      }`}
                                    >
                                      {chain}
                                    </A>
                                  )}
                                </For>
                              </div>
                            </Show>
                          </Show>
                        </div>
                      </div>
                      <div class="flex shrink-0 items-center gap-2">
                        <button
                          type="button"
                          onClick={() => openEditModal(check)}
                          disabled={isBusy()}
                          class="btn btn-sm btn-interactive btn-disabled btn-secondary shrink-0"
                          title="Edit check"
                        >
                          <PencilIcon class="size-4" />
                        </button>
                        <button
                          type="button"
                          onClick={() => {
                            setDeleteError(null);
                            setCheckToDelete(check);
                          }}
                          disabled={isBusy()}
                          class="btn btn-sm btn-interactive btn-disabled btn-danger shrink-0"
                          title="Delete check"
                        >
                          <TrashIcon class="size-4" />
                        </button>
                      </div>
                    </div>
                  )}
                </For>
              </div>
            </Show>

            <Show
              when={
                !checksError() &&
                (checksState() === "ready" || checksState() === "refreshing") &&
                sortedChecks().length === 0
              }
            >
              <div class="flex flex-col items-center justify-center gap-3 py-8 border border-b-border/50 bg-b-paper/20">
                <EmptyStateIcon class="size-10 text-b-ink/20" />
                <p class="text-sm font-semibold uppercase tracking-wider text-b-ink/50">
                  No checks yet.
                </p>
                <Show when={tags().length === 0}>
                  <p class="text-xs font-semibold text-b-ink/50">
                    Checks require tags.{" "}
                    <A href={tagsHref()} class="text-b-accent hover:underline">
                      Create a tag
                    </A>{" "}
                    first.
                  </p>
                </Show>
              </div>
            </Show>
          </div>
        </section>
      </div>

      <Modal
        open={isModalOpen}
        onClose={closeModal}
        wide
        labelledBy="check-modal-title"
      >
        <p class="mb-2 text-xs font-bold uppercase tracking-[0.35em] text-b-accent">
          {editingCheck() ? "Edit" : "Create"}
        </p>
        <h3
          id="check-modal-title"
          class="mb-8 font-['Anton',sans-serif] text-4xl uppercase leading-none tracking-wide text-b-ink"
        >
          {editingCheck() ? "Edit check" : "New check"}
        </h3>

        <div class="flex flex-col gap-6">
          <div class="flex flex-col gap-2">
            <label
              for="check-name"
              class="text-xs font-bold uppercase tracking-widest text-b-ink/70"
            >
              Name
            </label>
            <input
              id="check-name"
              type="text"
              required
              pattern={nameValidationPattern}
              value={name()}
              onInput={(e) => {
                setName(e.currentTarget.value);
                setModalError(null);
              }}
              disabled={modalLoading()}
              class="h-11 w-full border border-b-border bg-b-paper px-4 text-sm font-semibold text-b-ink placeholder:text-b-ink/25 outline-none focus-visible:border-b-accent/50 focus-visible:ring-2 focus-visible:ring-b-accent/20 hover:border-b-border-hover transition-all duration-200 disabled:cursor-not-allowed disabled:opacity-50"
              placeholder="Archive available"
              title={nameValidationHint}
              autocomplete="off"
            />
          </div>

          <div>
            <p class="mb-3 text-xs font-bold uppercase tracking-widest text-b-ink/70">
              Severity
            </p>
            <div class="grid grid-cols-2 gap-2" role="radiogroup" aria-label="Check severity">
              <For each={severityOptions}>
                {(option) => (
                  <button
                    type="button"
                    role="radio"
                    aria-checked={severity() === option.value}
                    onClick={() => setSeverity(option.value)}
                    disabled={modalLoading()}
                    class={`flex items-center justify-center gap-2 border px-3 py-2.5 text-xs font-bold uppercase tracking-wider transition-all disabled:cursor-not-allowed disabled:opacity-50 ${
                      severity() === option.value ? option.selected : option.idle
                    }`}
                  >
                    <WarningIcon class="size-4" />
                    {option.value}
                  </button>
                )}
              </For>
            </div>
          </div>

          <div>
            <p class="mb-1 text-xs font-bold uppercase tracking-widest text-b-ink/70">
              Requirements
            </p>
            <p class="mb-3 text-[0.65rem] font-semibold text-b-ink/50">
              Each chain needs at least this many RPCs carrying the tag.
            </p>
            <div class="flex flex-col gap-2">
              <Index each={requirements()}>
                {(requirement, index) => (
                  <div class="flex items-center gap-2">
                    <div class="relative min-w-0 flex-1">
                      <select
                        value={requirement().tagId}
                        onChange={(e) =>
                          updateRequirement(index, { tagId: e.currentTarget.value })
                        }
                        disabled={modalLoading()}
                        aria-label="Tag"
                        class="h-11 w-full appearance-none border border-b-border bg-b-paper px-4 pr-9 text-sm font-semibold text-b-ink outline-none focus-visible:border-b-accent/50 focus-visible:ring-2 focus-visible:ring-b-accent/20 hover:border-b-border-hover transition-all duration-200 cursor-pointer disabled:cursor-not-allowed disabled:opacity-50"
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
                      <div class="pointer-events-none absolute right-3 top-1/2 -translate-y-1/2">
                        <ChevronDownIcon class="size-4 text-b-ink/50" />
                      </div>
                    </div>
                    <span class="font-mono text-xs font-bold text-b-ink/50">≥</span>
                    <input
                      type="number"
                      min="1"
                      step="1"
                      value={requirement().minCount}
                      onInput={(e) =>
                        updateRequirement(index, { minCount: e.currentTarget.value })
                      }
                      disabled={modalLoading()}
                      aria-label="Minimum RPC count"
                      class="h-11 w-20 border border-b-border bg-b-paper px-3 text-sm font-semibold text-b-ink outline-none focus-visible:border-b-accent/50 focus-visible:ring-2 focus-visible:ring-b-accent/20 hover:border-b-border-hover transition-all duration-200 disabled:cursor-not-allowed disabled:opacity-50"
                    />
                    <button
                      type="button"
                      onClick={() => removeRequirement(index)}
                      disabled={modalLoading() || requirements().length === 1}
                      class="btn btn-sm btn-interactive btn-disabled btn-secondary shrink-0"
                      title="Remove requirement"
                    >
                      <CloseIcon class="size-4" />
                    </button>
                  </div>
                )}
              </Index>
              <button
                type="button"
                onClick={addRequirement}
                disabled={modalLoading() || unusedTags().length === 0}
                class="flex w-full items-center justify-center gap-2 border border-dashed border-b-border/50 bg-b-paper/10 px-3 py-2.5 transition-all duration-150 hover:border-b-accent/50 hover:bg-b-accent/5 disabled:opacity-40"
              >
                <PlusIcon class="size-4 text-b-accent" />
                <span class="text-xs font-bold uppercase tracking-wider text-b-accent">
                  Add requirement
                </span>
              </button>
            </div>
          </div>

          <Show when={modalError()}>
            <div class="flex items-start gap-2 border border-red-500/40 bg-red-500/10 px-3 py-3 text-xs font-bold uppercase leading-snug text-red-400">
              <WarningIcon class="size-4 shrink-0 mt-0.5" />
              {modalError()}
            </div>
          </Show>

          <div class="flex flex-col gap-3 sm:flex-row sm:justify-end">
            <button
              type="button"
              onClick={closeModal}
              disabled={modalLoading()}
              class="btn btn-md btn-interactive btn-disabled btn-secondary"
            >
              Cancel
            </button>
            <button
              type="button"
              onClick={() => void handleSave()}
              disabled={modalLoading()}
              class="btn btn-md btn-interactive btn-disabled btn-primary"
            >
              <Show when={modalLoading()}>
                <LoadingSpinner class="size-3.5 text-b-paper" />
              </Show>
              {modalLoading() ? "Saving…" : "Save"}
            </button>
          </div>
        </div>
      </Modal>

      <Modal
        open={() => checkToDelete() !== null}
        onClose={closeDeleteModal}
        tone="danger"
        zClass="z-[55]"
        labelledBy="delete-check-title"
      >
        <p class="mb-2 text-xs font-bold uppercase tracking-[0.35em] text-red-400">
          Confirm Deletion
        </p>
        <h3
          id="delete-check-title"
          class="mb-4 font-['Anton',sans-serif] text-4xl uppercase leading-none tracking-wide text-b-ink"
        >
          Delete check
        </h3>
        <p class="mb-8 text-sm font-semibold text-b-ink/70">
          Permanently delete check{" "}
          <span class="font-bold text-b-ink">{checkToDelete()!.name}</span>? This
          cannot be undone.
        </p>

        <Show when={deleteError()}>
          <p class="mb-6 border border-red-500/40 bg-red-500/10 px-3 py-3 text-xs font-bold uppercase leading-snug text-red-400">
            {deleteError()}
          </p>
        </Show>

        <div class="flex flex-col gap-3 sm:flex-row sm:justify-end">
          <button
            type="button"
            onClick={() => setCheckToDelete(null)}
            disabled={deleteLoading()}
            class="btn btn-md btn-interactive btn-disabled btn-secondary"
          >
            Cancel
          </button>
          <button
            type="button"
            onClick={() => void handleDelete()}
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
    </>
  );
}
