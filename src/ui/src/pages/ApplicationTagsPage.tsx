import { createMemo, createSignal, For, Show } from "solid-js";
import { A, useParams } from "@solidjs/router";
import LoadingSpinner from "../components/LoadingSpinner";
import Modal from "../components/Modal";
import RpcTagChip from "../components/RpcTagChip";
import CheckIcon from "../components/icons/CheckIcon";
import EmptyStateIcon from "../components/icons/EmptyStateIcon";
import PencilIcon from "../components/icons/PencilIcon";
import PlusIcon from "../components/icons/PlusIcon";
import RuleIcon from "../components/icons/RuleIcon";
import TagIcon from "../components/icons/TagIcon";
import TrashIcon from "../components/icons/TrashIcon";
import WarningIcon from "../components/icons/WarningIcon";
import { useAuth } from "../lib/auth";
import {
  useApplicationData,
  type ApplicationRpcTag,
  type RpcTagSelection,
  type RpcTagType,
} from "../lib/application-data";
import { compareChecksBySeverity } from "../lib/check-validation";
import { useEnvironment } from "../lib/environment-context";
import { readErrorMessage } from "../lib/error-groups";
import {
  nameValidationHint,
  nameValidationPattern,
  validateName,
} from "../lib/name-validation";

const MAX_DESCRIPTION_LENGTH = 500;

const tagTypeOptions: { value: RpcTagType; label: string; hint: string }[] = [
  {
    value: "Automatic",
    label: "Automatic",
    hint: "Applied to RPCs that pass the rules",
  },
  {
    value: "Manual",
    label: "Manual",
    hint: "Assigned to RPCs by hand",
  },
];

const tagSelectionOptions: {
  value: RpcTagSelection;
  label: string;
  hint: string;
}[] = [
  { value: "All", label: "All", hint: "Every RPC that passes the rules" },
  {
    value: "First",
    label: "First per chain",
    hint: "Only the highest-priority passing RPC of each chain",
  },
];

function describeTagType(tag: ApplicationRpcTag): string {
  if (tag.type === "Manual") return "Manual";
  return tag.selection === "First" ? "Automatic · First per chain" : "Automatic · All";
}

const optionCardClass = (selected: boolean) =>
  `flex flex-col items-start gap-1 border px-3 py-2.5 text-left transition-all disabled:cursor-not-allowed disabled:opacity-50 ${
    selected
      ? "border-b-accent/50 bg-b-accent/10 text-b-ink"
      : "border-b-border bg-b-paper text-b-ink/50 hover:border-b-border-hover hover:text-b-ink"
  }`;

export default function ApplicationTagsPage() {
  const auth = useAuth();
  const params = useParams();
  const applicationData = useApplicationData();
  const environment = useEnvironment();

  const tags = applicationData.tags.data;
  const tagsState = applicationData.tags.state;
  const tagsError = applicationData.tags.error;
  const rules = applicationData.rules.data;
  const checks = applicationData.checks.data;
  const rpcs = applicationData.rpcs.data;

  const [isModalOpen, setIsModalOpen] = createSignal(false);
  const [editingTag, setEditingTag] = createSignal<ApplicationRpcTag | null>(null);
  const [name, setName] = createSignal("");
  const [description, setDescription] = createSignal("");
  const [type, setType] = createSignal<RpcTagType>("Automatic");
  const [selection, setSelection] = createSignal<RpcTagSelection>("All");
  const [ruleIds, setRuleIds] = createSignal<string[]>([]);
  const [modalError, setModalError] = createSignal<string | null>(null);
  const [modalLoading, setModalLoading] = createSignal(false);

  const [tagToDelete, setTagToDelete] = createSignal<ApplicationRpcTag | null>(null);
  const [deleteError, setDeleteError] = createSignal<string | null>(null);
  const [deleteLoading, setDeleteLoading] = createSignal(false);

  const sortedTags = createMemo(() =>
    [...tags()].sort((a, b) => a.name.localeCompare(b.name)),
  );

  const sortedRules = createMemo(() =>
    [...rules()].sort((a, b) => a.name.localeCompare(b.name)),
  );

  const rulesById = createMemo(
    () => new Map(rules().map((rule) => [rule.id, rule])),
  );

  const selectedEnvironment = createMemo(
    () =>
      environment
        .environments()
        .find((env) => env.id === environment.selectedEnvironmentId()) ?? null,
  );

  const environmentRpcs = createMemo(() => {
    const environmentId = environment.selectedEnvironmentId();
    return rpcs().filter((rpc) => rpc.environmentId === environmentId);
  });

  const taggedCount = (tagId: string) =>
    environmentRpcs().filter((rpc) => rpc.tagIds.includes(tagId)).length;

  const invalidCount = (tagId: string) =>
    environmentRpcs().filter((rpc) => rpc.invalidTagIds.includes(tagId)).length;

  const checksUsingTag = (tagId: string) =>
    checks()
      .filter((check) =>
        check.requirements.some((requirement) => requirement.tagId === tagId),
      )
      .sort(compareChecksBySeverity);

  const rulesHref = () => {
    const environmentId = environment.selectedEnvironmentId();
    return `/applications/${params.applicationId}/rules${
      environmentId ? `?environment=${environmentId}` : ""
    }`;
  };

  const openCreateModal = () => {
    setEditingTag(null);
    setName("");
    setDescription("");
    setType("Automatic");
    setSelection("All");
    setRuleIds([]);
    setModalError(null);
    setIsModalOpen(true);
  };

  const openEditModal = (tag: ApplicationRpcTag) => {
    setEditingTag(tag);
    setName(tag.name);
    setDescription(tag.description);
    setType(tag.type);
    setSelection(tag.selection ?? "All");
    setRuleIds(tag.ruleIds);
    setModalError(null);
    setIsModalOpen(true);
  };

  const closeModal = () => {
    if (!modalLoading()) setIsModalOpen(false);
  };

  const closeDeleteModal = () => {
    if (!deleteLoading()) setTagToDelete(null);
  };

  const toggleRule = (ruleId: string) => {
    setRuleIds((current) =>
      current.includes(ruleId)
        ? current.filter((id) => id !== ruleId)
        : [...current, ruleId],
    );
    setModalError(null);
  };

  const handleSave = async () => {
    const token = auth.token;
    const appId = applicationData.applicationId();
    if (!token || !appId) return;

    const validationError =
      validateName(name()) ??
      (description().length > MAX_DESCRIPTION_LENGTH
        ? `Description must not exceed ${MAX_DESCRIPTION_LENGTH} characters.`
        : null);
    if (validationError) {
      setModalError(validationError);
      return;
    }

    setModalError(null);
    setModalLoading(true);
    try {
      const tag = editingTag();
      const isAutomatic = (tag?.type ?? type()) === "Automatic";
      const body = {
        name: name(),
        description: description(),
        selection: isAutomatic ? selection() : null,
        ruleIds: [...ruleIds()].sort(),
      };

      const response = tag
        ? await fetch(`/api/Applications/${appId}/Tags/${tag.id}`, {
            method: "PUT",
            headers: {
              "Content-Type": "application/json",
              Authorization: `Bearer ${token}`,
            },
            body: JSON.stringify(body),
          })
        : await fetch(`/api/Applications/${appId}/Tags`, {
            method: "POST",
            headers: {
              "Content-Type": "application/json",
              Authorization: `Bearer ${token}`,
            },
            body: JSON.stringify({ ...body, type: type() }),
          });

      if (!response.ok) {
        const fallback = tag ? "Failed to update tag" : "Failed to create tag";
        throw new Error(
          await readErrorMessage(
            response,
            fallback,
            "A tag with this name already exists.",
          ),
        );
      }

      setIsModalOpen(false);
      await applicationData.refreshValidation();
    } catch (err) {
      setModalError(err instanceof Error ? err.message : "Failed to save tag");
    } finally {
      setModalLoading(false);
    }
  };

  const handleDelete = async () => {
    const token = auth.token;
    const appId = applicationData.applicationId();
    const tag = tagToDelete();
    if (!token || !appId || !tag) return;

    setDeleteError(null);
    setDeleteLoading(true);
    try {
      const response = await fetch(`/api/Applications/${appId}/Tags/${tag.id}`, {
        method: "DELETE",
        headers: { Authorization: `Bearer ${token}` },
      });
      if (!response.ok) {
        throw new Error(
          await readErrorMessage(
            response,
            "Failed to delete tag",
            "Tag is used by checks.",
          ),
        );
      }
      setTagToDelete(null);
      await applicationData.refreshValidation();
    } catch (err) {
      setDeleteError(err instanceof Error ? err.message : "Failed to delete tag");
    } finally {
      setDeleteLoading(false);
    }
  };

  const isBusy = () =>
    modalLoading() || deleteLoading() || tagsState() === "refreshing";

  const isAutomaticInModal = () => (editingTag()?.type ?? type()) === "Automatic";

  return (
    <>
      <div class="flex min-h-0 flex-1 flex-col">
        <section class="flex min-h-0 flex-1 flex-col border border-b-border bg-b-field overflow-hidden">
          <div class="border-b border-b-border bg-b-paper/30 px-6 py-4">
            <div class="flex flex-col gap-4 sm:flex-row sm:items-end sm:justify-between">
              <div class="flex items-center gap-3">
                <div class="flex size-10 items-center justify-center border border-b-accent/30 bg-b-accent/10">
                  <TagIcon class="size-5 text-b-accent" />
                </div>
                <div>
                  <h2 class="font-['Anton',sans-serif] text-xl uppercase tracking-wide text-b-ink">
                    Tags
                  </h2>
                  <p class="text-xs font-bold uppercase tracking-widest text-b-ink/50">
                    Labels on RPCs, gated by rules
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
                New tag
              </button>
            </div>
          </div>

          <div class="min-h-0 flex-1 overflow-y-auto">
            <Show when={tagsState() === "pending" || tagsState() === "refreshing"}>
              <div class="flex items-center justify-center gap-3 py-8 text-xs font-bold uppercase tracking-widest text-b-ink/80">
                <LoadingSpinner class="size-4" />
                {tagsState() === "refreshing" ? "Updating tags…" : "Loading tags…"}
              </div>
            </Show>

            <Show when={tagsError()}>
              <div class="px-6 py-4">
                <p class="border border-red-500/40 bg-red-500/10 px-3 py-3 text-xs font-bold uppercase leading-snug text-red-400">
                  {tagsError()!.message}
                </p>
              </div>
            </Show>

            <Show
              when={
                !tagsError() &&
                (tagsState() === "ready" || tagsState() === "refreshing") &&
                sortedTags().length > 0
              }
            >
              <div class="flex flex-col gap-3">
                <For each={sortedTags()}>
                  {(tag) => (
                    <div class="flex flex-col gap-3 border border-b-border bg-b-paper/40 p-4 shadow-[0_1px_0_rgba(0,0,0,0.35)] transition-colors hover:border-b-border-hover sm:flex-row sm:items-center sm:justify-between">
                      <div class="min-w-0 flex-1">
                        <div class="flex flex-col gap-2">
                          <div class="flex min-w-0 flex-wrap items-center gap-3">
                            <RpcTagChip tag={tag} />
                            <span class="text-[0.65rem] font-bold uppercase tracking-widest text-b-ink/50">
                              {describeTagType(tag)}
                            </span>
                          </div>
                          <Show when={tag.description}>
                            <p class="text-sm font-semibold text-b-ink/70">
                              {tag.description}
                            </p>
                          </Show>
                          <div class="flex flex-wrap items-center gap-2">
                            <span class="text-[0.65rem] font-bold uppercase tracking-widest text-b-ink/50">
                              Rules:
                            </span>
                            <Show
                              when={tag.ruleIds.length > 0}
                              fallback={
                                <span class="text-[0.65rem] font-bold uppercase tracking-wider text-b-ink/40">
                                  None, any RPC qualifies
                                </span>
                              }
                            >
                              <For each={tag.ruleIds}>
                                {(ruleId) => (
                                  <span class="inline-flex items-center gap-1 border border-b-border bg-b-paper/40 px-2 py-1 text-[0.65rem] font-bold uppercase tracking-wider text-b-ink/80">
                                    <RuleIcon class="size-3" />
                                    {rulesById().get(ruleId)?.name ?? "Unknown rule"}
                                  </span>
                                )}
                              </For>
                            </Show>
                          </div>
                          <Show when={checksUsingTag(tag.id).length > 0}>
                            <div class="flex flex-wrap items-center gap-2">
                              <span class="text-[0.65rem] font-bold uppercase tracking-widest text-b-ink/50">
                                Used by:
                              </span>
                              <For each={checksUsingTag(tag.id)}>
                                {(check) => (
                                  <span
                                    class={`inline-flex items-center gap-1 border px-2 py-1 text-[0.65rem] font-bold uppercase tracking-wider ${
                                      check.severity === "Red"
                                        ? "border-red-500/30 bg-red-500/10 text-red-400"
                                        : "border-amber-500/30 bg-amber-500/10 text-amber-300"
                                    }`}
                                    title={`${check.severity} check`}
                                  >
                                    <CheckIcon class="size-3" />
                                    ≥
                                    {check.requirements.find(
                                      (requirement) => requirement.tagId === tag.id,
                                    )?.minCount}
                                    × per chain
                                  </span>
                                )}
                              </For>
                            </div>
                          </Show>
                          <Show when={selectedEnvironment()}>
                            <div class="flex flex-wrap items-center gap-3 text-[0.65rem] font-bold uppercase tracking-widest text-b-ink/50">
                              <span>
                                {taggedCount(tag.id)} RPC
                                {taggedCount(tag.id) === 1 ? "" : "s"} tagged in{" "}
                                {selectedEnvironment()!.name}
                              </span>
                              <Show when={invalidCount(tag.id) > 0}>
                                <span
                                  class="inline-flex items-center gap-1 text-amber-300"
                                  title="Assigned RPCs that no longer pass the tag rules do not carry the tag"
                                >
                                  <WarningIcon class="size-3" />
                                  {invalidCount(tag.id)} assigned RPC
                                  {invalidCount(tag.id) === 1 ? " fails" : "s fail"} the rules
                                </span>
                              </Show>
                            </div>
                          </Show>
                        </div>
                      </div>
                      <div class="flex shrink-0 items-center gap-2">
                        <button
                          type="button"
                          onClick={() => openEditModal(tag)}
                          disabled={isBusy()}
                          class="btn btn-sm btn-interactive btn-disabled btn-secondary shrink-0"
                          title="Edit tag"
                        >
                          <PencilIcon class="size-4" />
                        </button>
                        <button
                          type="button"
                          onClick={() => {
                            setDeleteError(null);
                            setTagToDelete(tag);
                          }}
                          disabled={isBusy()}
                          class="btn btn-sm btn-interactive btn-disabled btn-danger shrink-0"
                          title="Delete tag"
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
                !tagsError() &&
                (tagsState() === "ready" || tagsState() === "refreshing") &&
                sortedTags().length === 0
              }
            >
              <div class="flex flex-col items-center justify-center gap-3 py-8 border border-b-border/50 bg-b-paper/20">
                <EmptyStateIcon class="size-10 text-b-ink/20" />
                <p class="text-sm font-semibold uppercase tracking-wider text-b-ink/50">
                  No tags yet.
                </p>
              </div>
            </Show>
          </div>
        </section>
      </div>

      <Modal
        open={isModalOpen}
        onClose={closeModal}
        wide
        labelledBy="tag-modal-title"
      >
        <p class="mb-2 text-xs font-bold uppercase tracking-[0.35em] text-b-accent">
          {editingTag() ? "Edit" : "Create"}
        </p>
        <h3
          id="tag-modal-title"
          class="mb-8 font-['Anton',sans-serif] text-4xl uppercase leading-none tracking-wide text-b-ink"
        >
          {editingTag() ? "Edit tag" : "New tag"}
        </h3>

        <div class="flex flex-col gap-6">
          <div class="flex flex-col gap-2">
            <label
              for="tag-name"
              class="text-xs font-bold uppercase tracking-widest text-b-ink/70"
            >
              Name
            </label>
            <input
              id="tag-name"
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
              placeholder="archive"
              title={nameValidationHint}
              autocomplete="off"
            />
          </div>

          <div class="flex flex-col gap-2">
            <label
              for="tag-description"
              class="text-xs font-bold uppercase tracking-widest text-b-ink/70"
            >
              Description
            </label>
            <textarea
              id="tag-description"
              rows={2}
              maxLength={MAX_DESCRIPTION_LENGTH}
              value={description()}
              onInput={(e) => {
                setDescription(e.currentTarget.value);
                setModalError(null);
              }}
              disabled={modalLoading()}
              class="w-full resize-y border border-b-border bg-b-paper px-4 py-3 text-sm font-semibold text-b-ink placeholder:text-b-ink/25 outline-none focus-visible:border-b-accent/50 focus-visible:ring-2 focus-visible:ring-b-accent/20 hover:border-b-border-hover transition-all duration-200 disabled:cursor-not-allowed disabled:opacity-50"
              placeholder="What the tag means for consumers"
            />
          </div>

          <div>
            <p class="mb-3 text-xs font-bold uppercase tracking-widest text-b-ink/70">
              Type
            </p>
            <Show
              when={!editingTag()}
              fallback={
                <p class="text-xs font-bold uppercase tracking-wider text-b-ink/60">
                  {editingTag()!.type}
                  <span class="ml-2 text-b-ink/35">
                    · cannot be changed after creation
                  </span>
                </p>
              }
            >
              <div class="grid grid-cols-2 gap-2" role="radiogroup" aria-label="Tag type">
                <For each={tagTypeOptions}>
                  {(option) => (
                    <button
                      type="button"
                      role="radio"
                      aria-checked={type() === option.value}
                      onClick={() => setType(option.value)}
                      disabled={modalLoading()}
                      class={optionCardClass(type() === option.value)}
                    >
                      <span class="text-xs font-bold uppercase tracking-wider">
                        {option.label}
                      </span>
                      <span class="text-[0.65rem] font-semibold text-b-ink/50">
                        {option.hint}
                      </span>
                    </button>
                  )}
                </For>
              </div>
            </Show>
          </div>

          <Show when={isAutomaticInModal()}>
            <div>
              <p class="mb-3 text-xs font-bold uppercase tracking-widest text-b-ink/70">
                Selection
              </p>
              <div
                class="grid grid-cols-2 gap-2"
                role="radiogroup"
                aria-label="Tag selection"
              >
                <For each={tagSelectionOptions}>
                  {(option) => (
                    <button
                      type="button"
                      role="radio"
                      aria-checked={selection() === option.value}
                      onClick={() => setSelection(option.value)}
                      disabled={modalLoading()}
                      class={optionCardClass(selection() === option.value)}
                    >
                      <span class="text-xs font-bold uppercase tracking-wider">
                        {option.label}
                      </span>
                      <span class="text-[0.65rem] font-semibold text-b-ink/50">
                        {option.hint}
                      </span>
                    </button>
                  )}
                </For>
              </div>
            </div>
          </Show>

          <div>
            <p class="mb-1 text-xs font-bold uppercase tracking-widest text-b-ink/70">
              Rules
            </p>
            <p class="mb-3 text-[0.65rem] font-semibold text-b-ink/50">
              {isAutomaticInModal()
                ? "RPCs must pass all selected rules to get the tag."
                : "Only RPCs passing all selected rules can be assigned."}
            </p>
            <Show
              when={sortedRules().length > 0}
              fallback={
                <p class="text-xs font-semibold text-b-ink/50">
                  No rules yet.{" "}
                  <A href={rulesHref()} class="text-b-accent hover:underline">
                    Create rules
                  </A>{" "}
                  to restrict which RPCs qualify.
                </p>
              }
            >
              <div class="flex flex-wrap gap-2">
                <For each={sortedRules()}>
                  {(rule) => (
                    <button
                      type="button"
                      onClick={() => toggleRule(rule.id)}
                      disabled={modalLoading()}
                      title={[
                        rule.allOf.length > 0 ? `All of: ${rule.allOf.join(", ")}` : null,
                        rule.anyOf.length > 0 ? `Any of: ${rule.anyOf.join(", ")}` : null,
                      ]
                        .filter(Boolean)
                        .join("\n")}
                      class={`inline-flex items-center gap-1.5 border px-3 py-2 text-xs font-bold uppercase tracking-wider transition-all duration-200 disabled:cursor-not-allowed disabled:opacity-50 ${
                        ruleIds().includes(rule.id)
                          ? "border-b-accent/50 bg-b-accent/10 text-b-accent"
                          : "border-b-border bg-b-paper text-b-ink/50 hover:border-b-border-hover hover:text-b-ink"
                      }`}
                    >
                      <RuleIcon class="size-3" />
                      {rule.name}
                    </button>
                  )}
                </For>
              </div>
            </Show>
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
        open={() => tagToDelete() !== null}
        onClose={closeDeleteModal}
        tone="danger"
        zClass="z-[55]"
        labelledBy="delete-tag-title"
      >
        <p class="mb-2 text-xs font-bold uppercase tracking-[0.35em] text-red-400">
          Confirm Deletion
        </p>
        <h3
          id="delete-tag-title"
          class="mb-4 font-['Anton',sans-serif] text-4xl uppercase leading-none tracking-wide text-b-ink"
        >
          Delete tag
        </h3>
        <p class="mb-8 text-sm font-semibold text-b-ink/70">
          Permanently delete tag{" "}
          <span class="font-bold text-b-ink">{tagToDelete()!.name}</span>?
          <Show when={tagToDelete()!.type === "Manual"}>
            {" "}All of its RPC assignments are removed as well.
          </Show>{" "}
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
            onClick={() => setTagToDelete(null)}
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
