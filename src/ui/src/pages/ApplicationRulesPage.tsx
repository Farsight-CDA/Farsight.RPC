import { Accessor, createMemo, createSignal, For, Show } from "solid-js";
import LoadingSpinner from "../components/LoadingSpinner";
import Modal from "../components/Modal";
import {
  allRpcCapabilities,
  formatRpcCapability,
  rpcCapabilityStyle,
  type RpcCapability,
} from "../components/RpcCapabilitiesField";
import RuleIcon from "../components/icons/RuleIcon";
import EmptyStateIcon from "../components/icons/EmptyStateIcon";
import PencilIcon from "../components/icons/PencilIcon";
import PlusIcon from "../components/icons/PlusIcon";
import TagIcon from "../components/icons/TagIcon";
import TrashIcon from "../components/icons/TrashIcon";
import WarningIcon from "../components/icons/WarningIcon";
import { createModalBackdropHandlers } from "../lib/createModalBackdropHandlers";
import { useAuth } from "../lib/auth";
import {
  useApplicationData,
  type ApplicationRpcRule,
} from "../lib/application-data";
import { useEscapeKey } from "../lib/useEscapeKey";
import {
  nameValidationHint,
  nameValidationPattern,
  validateName,
} from "../lib/name-validation";

async function readErrorMessage(
  response: Response,
  fallback: string,
): Promise<string> {
  try {
    const data = (await response.json()) as {
      message?: string;
      errors?: Record<string, string[]>;
    };
    if (data.message && data.message !== "One or more errors occurred!")
      return data.message;
    const first = data.errors && Object.values(data.errors).flat()[0];
    if (first) return first;
  } catch {}
  return fallback;
}

function validateCapabilities(
  allOf: RpcCapability[],
  anyOf: RpcCapability[],
): string | null {
  if (allOf.length === 0 && anyOf.length === 0) {
    return "At least one AllOf or AnyOf capability is required.";
  }
  const allSet = new Set(allOf);
  const anySet = new Set(anyOf);
  for (const capability of allSet) {
    if (anySet.has(capability)) {
      return "A capability cannot appear in both AllOf and AnyOf.";
    }
  }
  return null;
}

function buildRuleBody(
  name: string,
  allOf: RpcCapability[],
  anyOf: RpcCapability[],
) {
  return {
    name,
    allOf: [...allOf].sort(),
    anyOf: [...anyOf].sort(),
  };
}

function CapabilityChips(props: { label: string; capabilities: string[] }) {
  return (
    <Show when={props.capabilities.length > 0}>
      <div class="flex flex-wrap items-center gap-2">
        <span class="text-[0.65rem] font-bold uppercase tracking-widest text-b-ink/50">
          {props.label}
        </span>
        <For each={props.capabilities}>
          {(capability) => (
            <span
              class={`inline-flex items-center border px-2 py-1 text-[0.65rem] font-bold uppercase tracking-wider ${
                rpcCapabilityStyle(capability as RpcCapability)
              }`}
            >
              {formatRpcCapability(capability as RpcCapability)}
            </span>
          )}
        </For>
      </div>
    </Show>
  );
}

export default function ApplicationRulesPage() {
  const auth = useAuth();
  const applicationData = useApplicationData();

  const rules = applicationData.rules.data;
  const rulesState = applicationData.rules.state;
  const rulesError = applicationData.rules.error;
  const tags = applicationData.tags.data;

  const [isModalOpen, setIsModalOpen] = createSignal(false);
  const [modalMode, setModalMode] = createSignal<"create" | "edit">("create");
  const [editingRuleId, setEditingRuleId] = createSignal<string | null>(null);
  const [name, setName] = createSignal("");
  const [allOf, setAllOf] = createSignal<RpcCapability[]>([]);
  const [anyOf, setAnyOf] = createSignal<RpcCapability[]>([]);
  const [modalError, setModalError] = createSignal<string | null>(null);
  const [modalLoading, setModalLoading] = createSignal(false);

  const [ruleToDelete, setRuleToDelete] = createSignal<ApplicationRpcRule | null>(null);
  const [deleteError, setDeleteError] = createSignal<string | null>(null);
  const [deleteLoading, setDeleteLoading] = createSignal(false);

  const sortedRules = createMemo(() =>
    [...rules()].sort((a, b) => a.name.localeCompare(b.name)),
  );

  const tagsUsingRule = (ruleId: string) =>
    tags()
      .filter((tag) => tag.ruleIds.includes(ruleId))
      .sort((a, b) => a.name.localeCompare(b.name));

  const openCreateModal = () => {
    setModalMode("create");
    setEditingRuleId(null);
    setName("");
    setAllOf([]);
    setAnyOf([]);
    setModalError(null);
    setIsModalOpen(true);
  };

  const openEditModal = (rule: ApplicationRpcRule) => {
    setModalMode("edit");
    setEditingRuleId(rule.id);
    setName(rule.name);
    setAllOf(rule.allOf as RpcCapability[]);
    setAnyOf(rule.anyOf as RpcCapability[]);
    setModalError(null);
    setIsModalOpen(true);
  };

  const closeModal = () => {
    if (modalLoading()) return;
    setIsModalOpen(false);
  };

  useEscapeKey(isModalOpen, closeModal);

  const modalBackdropHandlers = createModalBackdropHandlers(closeModal);
  const closeDeleteModal = () => {
    if (!deleteLoading()) setRuleToDelete(null);
  };

  const toggleCapability = (
    list: Accessor<RpcCapability[]>,
    setter: (value: RpcCapability[]) => void,
    capability: RpcCapability,
  ) => {
    const current = list();
    if (current.includes(capability)) {
      setter(current.filter((c) => c !== capability));
    } else {
      setter([...current, capability]);
    }
    setModalError(null);
  };

  const capabilityPicker = (
    label: string,
    list: Accessor<RpcCapability[]>,
    setter: (value: RpcCapability[]) => void,
  ) => (
    <div>
      <p class="mb-3 text-xs font-bold uppercase tracking-widest text-b-ink/70">
        {label}
      </p>
      <div class="flex flex-wrap gap-2">
        <For each={allRpcCapabilities}>
          {(capability) => (
            <button
              type="button"
              onClick={() => toggleCapability(list, setter, capability)}
              disabled={modalLoading()}
              class={`inline-flex items-center gap-1.5 border px-3 py-2 text-xs font-bold uppercase tracking-wider transition-all duration-200 ${
                list().includes(capability)
                  ? rpcCapabilityStyle(capability)
                  : "border-b-border bg-b-paper text-b-ink/50 hover:border-b-border-hover hover:text-b-ink"
              } disabled:cursor-not-allowed disabled:opacity-50`}
            >
              {formatRpcCapability(capability)}
            </button>
          )}
        </For>
      </div>
    </div>
  );

  const handleSave = async () => {
    const token = auth.token;
    const appId = applicationData.applicationId();
    if (!token || !appId) return;

    const validationError =
      validateName(name()) ?? validateCapabilities(allOf(), anyOf());
    if (validationError) {
      setModalError(validationError);
      return;
    }

    setModalError(null);
    setModalLoading(true);

    try {
      const body = buildRuleBody(name(), allOf(), anyOf());

      if (modalMode() === "create") {
        const response = await fetch(
          `/api/Applications/${appId}/Rules`,
          {
            method: "POST",
            headers: {
              "Content-Type": "application/json",
              Authorization: `Bearer ${token}`,
            },
            body: JSON.stringify(body),
          },
        );
        if (!response.ok) {
          throw new Error(await readErrorMessage(response, "Failed to create rule"));
        }
      } else {
        const ruleId = editingRuleId();
        if (!ruleId) return;
        const response = await fetch(
          `/api/Applications/${appId}/Rules/${ruleId}`,
          {
            method: "PUT",
            headers: {
              "Content-Type": "application/json",
              Authorization: `Bearer ${token}`,
            },
            body: JSON.stringify(body),
          },
        );
        if (!response.ok) {
          throw new Error(await readErrorMessage(response, "Failed to update rule"));
        }
      }

      setIsModalOpen(false);
      await applicationData.refreshValidation();
    } catch (err) {
      setModalError(err instanceof Error ? err.message : "Failed to save rule");
    } finally {
      setModalLoading(false);
    }
  };

  const handleDelete = async () => {
    const token = auth.token;
    const appId = applicationData.applicationId();
    const rule = ruleToDelete();
    if (!token || !appId || !rule) return;

    setDeleteError(null);
    setDeleteLoading(true);
    try {
      const response = await fetch(
        `/api/Applications/${appId}/Rules/${rule.id}`,
        {
          method: "DELETE",
          headers: { Authorization: `Bearer ${token}` },
        },
      );
      if (!response.ok) {
        throw new Error(await readErrorMessage(response, "Failed to delete rule"));
      }
      setRuleToDelete(null);
      await applicationData.refreshValidation();
    } catch (err) {
      setDeleteError(err instanceof Error ? err.message : "Failed to delete rule");
    } finally {
      setDeleteLoading(false);
    }
  };

  const isBusy = () =>
    modalLoading() || deleteLoading() || rulesState() === "refreshing";

  return (
    <>
      <div class="flex min-h-0 flex-1 flex-col">
        <section class="flex min-h-0 flex-1 flex-col border border-b-border bg-b-field overflow-hidden">
          <div class="border-b border-b-border bg-b-paper/30 px-6 py-4">
            <div class="flex flex-col gap-4 sm:flex-row sm:items-end sm:justify-between">
              <div class="flex items-center gap-3">
                <div class="flex size-10 items-center justify-center border border-b-accent/30 bg-b-accent/10">
                  <RuleIcon class="size-5 text-b-accent" />
                </div>
                <div>
                  <h2 class="font-['Anton',sans-serif] text-xl uppercase tracking-wide text-b-ink">
                    Rules
                  </h2>
                  <p class="text-xs font-bold uppercase tracking-widest text-b-ink/50">
                    Capability conditions that gate tags
                  </p>
                </div>
              </div>
              <button
                type="button"
                onClick={openCreateModal}
                disabled={isBusy()}
                class="btn btn-md btn-interactive btn-disabled btn-primary shrink-0"
              >
                <PlusIcon class="size-3.5" />
                New rule
              </button>
            </div>
          </div>

          <div class="min-h-0 flex-1 overflow-y-auto">
            <Show when={rulesState() === "pending" || rulesState() === "refreshing"}>
              <div class="flex items-center justify-center gap-3 py-8 text-xs font-bold uppercase tracking-widest text-b-ink/80">
                <LoadingSpinner class="size-4" />
                {rulesState() === "refreshing" ? "Updating rules…" : "Loading rules…"}
              </div>
            </Show>

            <Show when={rulesError()}>
              <div class="px-6 py-4">
                <p class="border border-red-500/40 bg-red-500/10 px-3 py-3 text-xs font-bold uppercase leading-snug text-red-400">
                  {rulesError()!.message}
                </p>
              </div>
            </Show>

            <Show
              when={
                !rulesError() &&
                (rulesState() === "ready" || rulesState() === "refreshing") &&
                sortedRules().length > 0
              }
            >
              <div class="flex flex-col gap-3">
                <For each={sortedRules()}>
                  {(rule) => (
                    <div class="flex flex-col gap-3 border border-b-border bg-b-paper/40 p-4 shadow-[0_1px_0_rgba(0,0,0,0.35)] transition-colors hover:border-b-border-hover sm:flex-row sm:items-center sm:justify-between">
                      <div class="min-w-0 flex-1">
                        <div class="flex flex-col gap-2">
                          <span class="min-w-0 truncate font-['Anton',sans-serif] text-lg tracking-wide text-b-ink">
                            {rule.name}
                          </span>
                          <CapabilityChips
                            label="All of:"
                            capabilities={rule.allOf}
                          />
                          <CapabilityChips
                            label="Any of:"
                            capabilities={rule.anyOf}
                          />
                          <Show when={tagsUsingRule(rule.id).length > 0}>
                            <div class="flex flex-wrap items-center gap-2">
                              <span class="text-[0.65rem] font-bold uppercase tracking-widest text-b-ink/50">
                                Used by:
                              </span>
                              <For each={tagsUsingRule(rule.id)}>
                                {(tag) => (
                                  <span class="inline-flex items-center gap-1 border border-b-ink/20 bg-b-ink/5 px-2 py-1 text-[0.65rem] font-bold uppercase tracking-wider text-b-ink/80">
                                    <TagIcon class="size-3" />
                                    {tag.name}
                                  </span>
                                )}
                              </For>
                            </div>
                          </Show>
                        </div>
                      </div>
                      <div class="flex shrink-0 items-center gap-2">
                        <button
                          type="button"
                          onClick={() => openEditModal(rule)}
                          disabled={isBusy()}
                          class="btn btn-sm btn-interactive btn-disabled btn-secondary shrink-0"
                          title="Edit rule"
                        >
                          <PencilIcon class="size-4" />
                        </button>
                        <button
                          type="button"
                          onClick={() => {
                            setDeleteError(null);
                            setRuleToDelete(rule);
                          }}
                          disabled={isBusy()}
                          class="btn btn-sm btn-interactive btn-disabled btn-danger shrink-0"
                          title="Delete rule"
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
                !rulesError() &&
                (rulesState() === "ready" || rulesState() === "refreshing") &&
                sortedRules().length === 0
              }
            >
              <div class="flex flex-col items-center justify-center gap-3 py-8 border border-b-border/50 bg-b-paper/20">
                <EmptyStateIcon class="size-10 text-b-ink/20" />
                <p class="text-sm font-semibold uppercase tracking-wider text-b-ink/50">
                  No rules yet.
                </p>
              </div>
            </Show>
          </div>
        </section>
      </div>

      <Show when={isModalOpen()}>
        <div
          class="fixed inset-0 z-50 flex items-center justify-center bg-black/80 backdrop-blur-sm px-4 py-8"
          role="presentation"
          {...modalBackdropHandlers}
        >
          <div
            role="dialog"
            aria-modal="true"
            aria-labelledby="rule-modal-title"
            class="max-h-[calc(100vh-4rem)] w-full max-w-lg overflow-y-auto border border-b-border bg-b-field p-8 shadow-[0_25px_50px_rgba(0,0,0,0.5)]"
            onClick={(e) => e.stopPropagation()}
          >
            <p class="mb-2 text-xs font-bold uppercase tracking-[0.35em] text-b-accent">
              {modalMode() === "create" ? "Create" : "Edit"}
            </p>
            <h3
              id="rule-modal-title"
              class="mb-8 font-['Anton',sans-serif] text-4xl uppercase leading-none tracking-wide text-b-ink"
            >
              {modalMode() === "create" ? "New rule" : "Edit rule"}
            </h3>

            <div class="flex flex-col gap-6">
              <div class="flex flex-col gap-4">
                <div class="flex flex-col gap-2">
                  <label
                    for="rule-name"
                    class="text-xs font-bold uppercase tracking-widest text-b-ink/70"
                  >
                    Name
                  </label>
                  <input
                    id="rule-name"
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
                    placeholder="Archive required"
                    title={nameValidationHint}
                    autocomplete="off"
                  />
                </div>

                {capabilityPicker("All of (required together)", allOf, setAllOf)}
                {capabilityPicker("Any of (at least one)", anyOf, setAnyOf)}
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
          </div>
        </div>
      </Show>

      <Modal
        open={() => ruleToDelete() !== null}
        onClose={closeDeleteModal}
        tone="danger"
        zClass="z-[55]"
        labelledBy="delete-rule-title"
      >
        <p class="mb-2 text-xs font-bold uppercase tracking-[0.35em] text-red-400">
          Confirm Deletion
        </p>
        <h3
          id="delete-rule-title"
          class="mb-4 font-['Anton',sans-serif] text-4xl uppercase leading-none tracking-wide text-b-ink"
        >
          Delete rule
        </h3>
        <p class="mb-8 text-sm font-semibold text-b-ink/70">
          Permanently delete rule{" "}
          <span class="font-bold text-b-ink">{ruleToDelete()!.name}</span>?
          This cannot be undone.
        </p>

        <Show when={deleteError()}>
          <p class="mb-6 border border-red-500/40 bg-red-500/10 px-3 py-3 text-xs font-bold uppercase leading-snug text-red-400">
            {deleteError()}
          </p>
        </Show>

        <div class="flex flex-col gap-3 sm:flex-row sm:justify-end">
          <button
            type="button"
            onClick={() => setRuleToDelete(null)}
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
