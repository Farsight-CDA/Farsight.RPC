import { createMemo, createSignal, For, Show } from "solid-js";
import CheckboxField from "../components/CheckboxField";
import LoadingSpinner from "../components/LoadingSpinner";
import ProviderIcon from "../components/icons/ProviderIcon";
import LightningIcon from "../components/icons/LightningIcon";
import EmptyStateIcon from "../components/icons/EmptyStateIcon";
import PencilIcon from "../components/icons/PencilIcon";
import RpcIcon from "../components/icons/RpcIcon";
import TrashIcon from "../components/icons/TrashIcon";
import WarningIcon from "../components/icons/WarningIcon";
import Modal from "../components/Modal";
import { useAuth } from "../lib/auth";
import { apiRequest, errorMessage } from "../lib/api";
import { readErrorMessage } from "../lib/error-groups";
import {
  nameValidationHint,
  nameValidationPattern,
  validateName,
} from "../lib/name-validation";
import {
  useApplicationData,
  type RpcProviderSummary,
} from "../lib/application-data";

const addressPatternHint =
  "Case-insensitive .NET regex matched against the full RPC URL (scheme, host, path, and query).";

export default function ApplicationProvidersPage() {
  const auth = useAuth();
  const applicationData = useApplicationData();

  const providers = applicationData.providers.data;
  const providersState = applicationData.providers.state;
  const providersError = applicationData.providers.error;

  const sortedProviders = createMemo(() =>
    [...providers()].sort(
      (a, b) => a.order - b.order || a.name.localeCompare(b.name),
    ),
  );

  const rpcCountByProviderId = createMemo(() => {
    const counts = new Map<string, number>();
    for (const rpc of applicationData.rpcs.data()) {
      if (rpc.providerId !== null) {
        counts.set(rpc.providerId, (counts.get(rpc.providerId) ?? 0) + 1);
      }
    }
    return counts;
  });

  const rpcCountFor = (providerId: string) =>
    rpcCountByProviderId().get(providerId) ?? 0;

  const unmatchedRpcCount = createMemo(
    () => applicationData.rpcs.data().filter((rpc) => rpc.providerId === null).length,
  );

  const [providerModalOpen, setProviderModalOpen] = createSignal(false);
  const [newProviderName, setNewProviderName] = createSignal("");
  const [newProviderPattern, setNewProviderPattern] = createSignal("");
  const [newProviderRateLimit, setNewProviderRateLimit] = createSignal("100");
  const [newProviderIsFree, setNewProviderIsFree] = createSignal(false);
  const [createProviderError, setCreateProviderError] = createSignal<string | null>(null);
  const [createProviderLoading, setCreateProviderLoading] = createSignal(false);

  const [providerToDelete, setProviderToDelete] = createSignal<RpcProviderSummary | null>(null);
  const [deleteProviderError, setDeleteProviderError] = createSignal<string | null>(null);
  const [deleteProviderLoading, setDeleteProviderLoading] = createSignal(false);

  const [editProviderModalOpen, setEditProviderModalOpen] = createSignal(false);
  const [providerToEdit, setProviderToEdit] = createSignal<RpcProviderSummary | null>(null);
  const [editProviderName, setEditProviderName] = createSignal("");
  const [editProviderPattern, setEditProviderPattern] = createSignal("");
  const [editProviderRateLimit, setEditProviderRateLimit] = createSignal("");
  const [editProviderIsFree, setEditProviderIsFree] = createSignal(false);
  const [editProviderError, setEditProviderError] = createSignal<string | null>(null);
  const [editProviderLoading, setEditProviderLoading] = createSignal(false);

  const [dragProviderId, setDragProviderId] = createSignal<string | null>(null);
  const [dragOverIndex, setDragOverIndex] = createSignal<number | null>(null);
  const [reordering, setReordering] = createSignal(false);
  const [reorderError, setReorderError] = createSignal<string | null>(null);

  const openProviderModal = () => {
    setCreateProviderError(null);
    setNewProviderName("");
    setNewProviderPattern("");
    setNewProviderRateLimit("100");
    setNewProviderIsFree(false);
    setProviderModalOpen(true);
  };

  const closeProviderModal = () => {
    if (createProviderLoading()) return;
    setProviderModalOpen(false);
  };

  const openEditProviderModal = (provider: RpcProviderSummary) => {
    setEditProviderError(null);
    setProviderToEdit(provider);
    setEditProviderName(provider.name);
    setEditProviderPattern(provider.addressPattern);
    setEditProviderRateLimit(String(provider.rateLimit));
    setEditProviderIsFree(provider.isFree);
    setEditProviderModalOpen(true);
  };

  const closeEditProviderModal = () => {
    if (editProviderLoading()) return;
    setEditProviderModalOpen(false);
    setProviderToEdit(null);
  };

  const closeDeleteProviderModal = () => {
    if (!deleteProviderLoading()) setProviderToDelete(null);
  };

  const handleCreateProvider = async (e: SubmitEvent) => {
    e.preventDefault();
    const token = auth.token;
    const applicationId = applicationData.applicationId();
    if (!token || !applicationId) return;
    setCreateProviderError(null);
    setCreateProviderLoading(true);
    try {
      const rateLimit = Number(newProviderRateLimit());
      if (!Number.isFinite(rateLimit) || rateLimit <= 0) {
        throw new Error("Rate limit must be a positive number.");
      }
      const addressPattern = newProviderPattern();
      if (!addressPattern.trim()) {
        throw new Error("URL regex pattern is required.");
      }
      const response = await fetch(`/api/Applications/${applicationId}/Providers`, {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          Authorization: `Bearer ${token}`,
        },
        body: JSON.stringify({
          name: newProviderName(),
          rateLimit,
          isFree: newProviderIsFree(),
          addressPattern,
        }),
      });
      if (!response.ok) {
        throw new Error(
          await readErrorMessage(
            response,
            "Failed to create RPC provider",
            "An RPC provider with this name already exists.",
          ),
        );
      }
      setProviderModalOpen(false);
      setNewProviderName("");
      setNewProviderPattern("");
      setNewProviderRateLimit("100");
      setNewProviderIsFree(false);
      await applicationData.refreshPolicy();
    } catch (err) {
      setCreateProviderError(
        err instanceof Error ? err.message : "Failed to create RPC provider",
      );
    } finally {
      setCreateProviderLoading(false);
    }
  };

  const handleDeleteRpcProvider = async () => {
    const token = auth.token;
    const applicationId = applicationData.applicationId();
    const provider = providerToDelete();
    if (!token || !applicationId || !provider) return;
    setDeleteProviderError(null);
    setDeleteProviderLoading(true);
    try {
      const response = await fetch(
        `/api/Applications/${applicationId}/Providers/${provider.id}`,
        {
          method: "DELETE",
          headers: { Authorization: `Bearer ${token}` },
        },
      );
      if (!response.ok) {
        throw new Error(
          await readErrorMessage(
            response,
            "Failed to delete RPC provider",
            "Provider is still referenced by one or more tags.",
          ),
        );
      }
      setProviderToDelete(null);
      if (providerToEdit()?.id === provider.id) {
        closeEditProviderModal();
      }
      await applicationData.refreshPolicy();
    } catch (err) {
      setDeleteProviderError(
        err instanceof Error ? err.message : "Failed to delete RPC provider",
      );
    } finally {
      setDeleteProviderLoading(false);
    }
  };

  const handleUpdateProvider = async () => {
    const token = auth.token;
    const applicationId = applicationData.applicationId();
    const provider = providerToEdit();
    if (!token || !applicationId || !provider) return;

    const name = editProviderName();
    const validationError = validateName(name);
    if (validationError) {
      setEditProviderError(validationError);
      return;
    }

    const rateLimit = Number(editProviderRateLimit());
    if (!Number.isFinite(rateLimit) || rateLimit <= 0) {
      setEditProviderError("Rate limit must be a positive number.");
      return;
    }

    const addressPattern = editProviderPattern();
    if (!addressPattern.trim()) {
      setEditProviderError("URL regex pattern is required.");
      return;
    }

    const isFree = editProviderIsFree();
    if (
      provider.name === name &&
      provider.rateLimit === rateLimit &&
      provider.isFree === isFree &&
      provider.addressPattern === addressPattern
    ) {
      setEditProviderModalOpen(false);
      setProviderToEdit(null);
      return;
    }

    setEditProviderError(null);
    setEditProviderLoading(true);
    try {
      const response = await fetch(
        `/api/Applications/${applicationId}/Providers/${provider.id}`,
        {
          method: "PUT",
          headers: {
            "Content-Type": "application/json",
            Authorization: `Bearer ${token}`,
          },
          body: JSON.stringify({ name, rateLimit, isFree, addressPattern }),
        },
      );
      if (!response.ok) {
        throw new Error(
          await readErrorMessage(
            response,
            "Failed to update provider",
            "An RPC provider with this name already exists.",
          ),
        );
      }
      setEditProviderModalOpen(false);
      setProviderToEdit(null);
      await applicationData.refreshPolicy();
    } catch (err) {
      setEditProviderError(
        err instanceof Error ? err.message : "Failed to update provider",
      );
    } finally {
      setEditProviderLoading(false);
    }
  };

  const reorder = async (fromIndex: number, toIndex: number) => {
    const token = auth.token;
    const applicationId = applicationData.applicationId();
    const items = sortedProviders();
    if (!token || !applicationId) return;
    if (fromIndex === toIndex || fromIndex + 1 === toIndex) return;

    const moved = items[fromIndex];
    const without = items.filter((_, index) => index !== fromIndex);
    const target = fromIndex < toIndex ? toIndex - 1 : toIndex;
    const reordered = [...without.slice(0, target), moved, ...without.slice(target)];

    setReordering(true);
    setReorderError(null);
    try {
      await apiRequest(
        token,
        "PUT",
        `/api/Applications/${applicationId}/Providers/Order`,
        {
          body: { providerIds: reordered.map((provider) => provider.id) },
          fallbackError: "Failed to reorder providers",
        },
      );
      await applicationData.refreshPolicy();
    } catch (err) {
      setReorderError(errorMessage(err, "Failed to reorder providers"));
    } finally {
      setReordering(false);
      setDragProviderId(null);
      setDragOverIndex(null);
    }
  };

  const busy = () =>
    createProviderLoading() ||
    deleteProviderLoading() ||
    editProviderLoading() ||
    reordering();

  return (
    <>
      <div class="flex min-h-0 flex-1 flex-col gap-6">
        <section class="flex min-h-0 flex-1 flex-col overflow-hidden border border-b-border bg-b-field">
          <div class="border-b border-b-border bg-b-paper/30 px-6 py-4">
            <div class="flex flex-col gap-4 sm:flex-row sm:items-end sm:justify-between">
              <div class="flex items-center gap-3">
                <div class="flex size-10 items-center justify-center border border-b-accent/30 bg-b-accent/10">
                  <ProviderIcon class="size-5 text-b-accent" />
                </div>
                <h2 class="font-['Anton',sans-serif] text-xl uppercase tracking-wide text-b-ink">
                  Providers
                </h2>
              </div>
              <button
                type="button"
                onClick={openProviderModal}
                disabled={
                  providersState() === "pending" ||
                  busy() ||
                  editProviderModalOpen()
                }
                class="btn btn-md btn-interactive btn-disabled btn-primary shrink-0"
              >
                New provider
              </button>
            </div>
          </div>

          <div class="min-h-0 flex-1 overflow-y-auto p-6">
            <Show when={providersState() === "pending"}>
              <div class="flex items-center justify-center gap-3 py-8 text-xs font-bold uppercase tracking-widest text-b-ink/80">
                <LoadingSpinner class="size-4" />
                Loading providers…
              </div>
            </Show>

            <Show when={providersState() === "refreshing"}>
              <div class="mb-4 flex items-center gap-3 text-xs font-bold uppercase tracking-widest text-b-ink/80">
                <LoadingSpinner class="size-4" />
                Updating providers…
              </div>
            </Show>

            <Show when={providersError() ?? (reorderError() ? new Error(reorderError()!) : null)}>
              {(error) => (
                <p class="mb-4 border border-red-500/40 bg-red-500/10 px-3 py-3 text-xs font-bold uppercase leading-snug text-red-400">
                  {error().message}
                </p>
              )}
            </Show>

            <Show
              when={
                !providersError() &&
                (providersState() === "ready" || providersState() === "refreshing")
              }
            >
              <div class="flex flex-col gap-4">
                <Show
                  when={sortedProviders().length > 0}
                  fallback={
                    <div class="flex flex-col items-center justify-center gap-3 border border-b-border/50 bg-b-paper/20 py-8">
                      <EmptyStateIcon class="size-10 text-b-ink/20" />
                      <p class="text-sm font-semibold uppercase tracking-wider text-b-ink/50">
                        No URL pattern providers yet. All RPCs currently fall back to Public.
                      </p>
                    </div>
                  }
                >
                  <div
                    class="flex flex-col gap-2"
                    onDragOver={(event) => {
                      if (!dragProviderId()) return;
                      event.preventDefault();
                      if (event.dataTransfer) event.dataTransfer.dropEffect = "move";
                      const items = [
                        ...event.currentTarget.querySelectorAll<HTMLElement>(
                          "[data-provider-sort-item]",
                        ),
                      ];
                      const index = items.findIndex((item) => {
                        const rect = item.getBoundingClientRect();
                        return event.clientY < rect.top + rect.height / 2;
                      });
                      setDragOverIndex(index === -1 ? items.length : index);
                    }}
                    onDrop={(event) => {
                      event.preventDefault();
                      const fromIndex = sortedProviders().findIndex(
                        (provider) => provider.id === dragProviderId(),
                      );
                      const toIndex = dragOverIndex();
                      if (fromIndex === -1 || toIndex === null) return;
                      void reorder(fromIndex, toIndex);
                    }}
                  >
                    <For each={sortedProviders()}>
                      {(provider, index) => {
                        const isDeleting = () => providerToDelete()?.id === provider.id;
                        const isDragging = () => dragProviderId() === provider.id;
                        const count = () => rpcCountFor(provider.id);
                        return (
                          <>
                            <Show when={dragOverIndex() === index()}>
                              <div class="h-0.5 bg-b-accent" />
                            </Show>
                            <div
                              data-provider-sort-item
                              draggable={!busy()}
                              onDragStart={(event) => {
                                event.dataTransfer?.setData("text/plain", provider.id);
                                if (event.dataTransfer) event.dataTransfer.effectAllowed = "move";
                                setDragProviderId(provider.id);
                              }}
                              onDragEnd={() => {
                                setDragProviderId(null);
                                setDragOverIndex(null);
                              }}
                              class={`flex flex-col gap-3 border border-b-border bg-b-paper/40 p-4 shadow-[0_1px_0_rgba(0,0,0,0.35)] transition-colors hover:border-b-border-hover sm:flex-row sm:items-center sm:justify-between ${
                                isDragging() ? "opacity-40" : ""
                              }`}
                            >
                              <div class="flex min-w-0 flex-1 items-start gap-3">
                                <div class="flex shrink-0 items-center gap-2 pt-1">
                                  <span
                                    class={`select-none text-sm leading-none ${
                                      !busy()
                                        ? "cursor-grab text-b-ink/25 hover:text-b-ink/60"
                                        : "text-b-ink/10"
                                    }`}
                                    title="Drag to change match priority"
                                  >
                                    ⠿
                                  </span>
                                  <span class="w-5 text-xs font-bold text-b-accent">
                                    {index() + 1}
                                  </span>
                                </div>
                                <div class="min-w-0 flex-1">
                                  <div class="flex flex-wrap items-center gap-2.5">
                                    <span class="font-['Anton',sans-serif] text-lg tracking-wide text-b-ink">
                                      {provider.name}
                                    </span>
                                    <Show when={provider.isFree}>
                                      <span class="border border-emerald-500/40 bg-emerald-500/10 px-2 py-0.5 text-[0.6rem] font-bold uppercase tracking-widest text-emerald-300">
                                        Free
                                      </span>
                                    </Show>
                                    <code
                                      class="max-w-full truncate border border-b-border bg-b-paper px-2 py-0.5 font-mono text-xs text-b-ink/75"
                                      title={provider.addressPattern}
                                    >
                                      /{provider.addressPattern}/i
                                    </code>
                                  </div>
                                  <div class="mt-2 flex items-center gap-4 text-xs font-semibold uppercase tracking-wider text-b-ink/50">
                                    <span class="inline-flex items-center gap-1">
                                      <LightningIcon class="size-3.5" />
                                      {provider.rateLimit} req/s
                                    </span>
                                    <span class="inline-flex items-center gap-1">
                                      <RpcIcon class="size-3.5" />
                                      {count()} RPC{count() === 1 ? "" : "s"}
                                    </span>
                                  </div>
                                </div>
                              </div>
                              <div class="flex shrink-0 items-center gap-2">
                                <button
                                  type="button"
                                  onClick={() => openEditProviderModal(provider)}
                                  disabled={busy() || isDeleting()}
                                  class="btn btn-sm btn-interactive btn-disabled btn-secondary shrink-0"
                                  title="Edit provider"
                                >
                                  <PencilIcon class="size-4" />
                                </button>
                                <button
                                  type="button"
                                  onClick={() => {
                                    setDeleteProviderError(null);
                                    setProviderToDelete(provider);
                                  }}
                                  disabled={busy() || editProviderModalOpen()}
                                  class="btn btn-sm btn-interactive btn-disabled btn-danger shrink-0"
                                  title="Delete provider"
                                >
                                  <Show
                                    when={isDeleting()}
                                    fallback={<TrashIcon class="size-4" />}
                                  >
                                    <LoadingSpinner class="size-4" />
                                  </Show>
                                </button>
                              </div>
                            </div>
                          </>
                        );
                      }}
                    </For>
                    <Show when={dragOverIndex() === sortedProviders().length}>
                      <div class="h-0.5 bg-b-accent" />
                    </Show>
                  </div>
                </Show>

                <div class="border-t border-b-border/60 pt-4">
                  <div
                    class={`border p-4 ${
                      unmatchedRpcCount() > 0
                        ? "border-amber-500/40 bg-amber-500/5"
                        : "border-dashed border-b-border bg-b-paper/20"
                    }`}
                  >
                    <div class="flex flex-wrap items-center gap-2.5">
                      <span class="font-['Anton',sans-serif] text-lg tracking-wide text-b-ink">
                        Public
                      </span>
                      <span class="border border-b-border bg-b-paper px-2 py-0.5 text-[0.6rem] font-bold uppercase tracking-widest text-b-ink/60">
                        Built-in fallback
                      </span>
                    </div>
                    <div class="mt-2 flex flex-wrap items-center gap-4 text-xs font-semibold uppercase tracking-wider text-b-ink/50">
                      <span class="inline-flex items-center gap-1">
                        <LightningIcon class="size-3.5" />
                        5 req/s
                      </span>
                      <span
                        class={`inline-flex items-center gap-1 ${
                          unmatchedRpcCount() > 0 ? "text-amber-300" : ""
                        }`}
                      >
                        <Show
                          when={unmatchedRpcCount() > 0}
                          fallback={<RpcIcon class="size-3.5" />}
                        >
                          <WarningIcon class="size-3.5" />
                        </Show>
                        {unmatchedRpcCount()} unmatched RPC{unmatchedRpcCount() === 1 ? "" : "s"}
                      </span>
                    </div>
                  </div>
                </div>
              </div>
            </Show>
          </div>
        </section>
      </div>

      <Modal
        open={providerModalOpen}
        onClose={closeProviderModal}
        labelledBy="new-provider-title"
      >
        <p class="mb-2 text-xs font-bold uppercase tracking-[0.35em] text-b-accent">
          Create
        </p>
        <h3
          id="new-provider-title"
          class="mb-8 font-['Anton',sans-serif] text-4xl uppercase leading-none tracking-wide text-b-ink"
        >
          New provider
        </h3>

        <form onSubmit={handleCreateProvider} class="flex flex-col gap-6">
          <div class="flex flex-col gap-2">
            <label
              for="new-provider-name"
              class="text-xs font-bold uppercase tracking-widest text-b-ink/70"
            >
              Name
            </label>
            <input
              id="new-provider-name"
              type="text"
              required
              pattern={nameValidationPattern}
              value={newProviderName()}
              onInput={(e) => setNewProviderName(e.currentTarget.value)}
              class="h-11 w-full border border-b-border bg-b-paper px-4 text-sm font-semibold text-b-ink outline-none transition-all duration-200 placeholder:text-b-ink/25 hover:border-b-border-hover focus-visible:border-b-accent/50 focus-visible:ring-2 focus-visible:ring-b-accent/20"
              placeholder="RouteMesh Economy"
              title={nameValidationHint}
              autocomplete="off"
            />
            <p class="text-xs font-semibold uppercase tracking-wider text-b-ink/40">
              {nameValidationHint}
            </p>
          </div>

          <div class="flex flex-col gap-2">
            <label
              for="new-provider-pattern"
              class="text-xs font-bold uppercase tracking-widest text-b-ink/70"
            >
              URL Regex Pattern
            </label>
            <input
              id="new-provider-pattern"
              type="text"
              required
              value={newProviderPattern()}
              onInput={(e) => {
                setNewProviderPattern(e.currentTarget.value);
                setCreateProviderError(null);
              }}
              class="h-11 w-full border border-b-border bg-b-paper px-4 font-mono text-sm text-b-ink outline-none transition-all duration-200 placeholder:text-b-ink/25 hover:border-b-border-hover focus-visible:border-b-accent/50 focus-visible:ring-2 focus-visible:ring-b-accent/20"
              placeholder="routeme\.sh/.*/your-eco-key"
              autocomplete="off"
              spellcheck={false}
            />
            <p class="text-xs font-semibold uppercase tracking-wider text-b-ink/40">
              {addressPatternHint}
            </p>
          </div>

          <div class="flex flex-col gap-2">
            <label
              for="new-provider-rate-limit"
              class="text-xs font-bold uppercase tracking-widest text-b-ink/70"
            >
              Rate limit (req/s)
            </label>
            <input
              id="new-provider-rate-limit"
              type="number"
              required
              min={1}
              step={1}
              value={newProviderRateLimit()}
              onInput={(e) => setNewProviderRateLimit(e.currentTarget.value)}
              class="h-11 w-full border border-b-border bg-b-paper px-4 text-sm font-semibold text-b-ink outline-none transition-all duration-200 hover:border-b-border-hover focus-visible:border-b-accent/50 focus-visible:ring-2 focus-visible:ring-b-accent/20"
            />
          </div>

          <CheckboxField
            label="Free"
            hint="Requests to this provider cost nothing, e.g. our own nodes."
            checked={newProviderIsFree()}
            onChange={(checked) => {
              setNewProviderIsFree(checked);
              setCreateProviderError(null);
            }}
            disabled={createProviderLoading()}
          />

          <Show when={createProviderError()}>
            <p class="border border-red-500/40 bg-red-500/10 px-3 py-3 text-xs font-bold uppercase leading-snug text-red-400">
              {createProviderError()}
            </p>
          </Show>

          <div class="flex flex-col gap-3 sm:flex-row sm:justify-end">
            <button
              type="button"
              onClick={closeProviderModal}
              disabled={createProviderLoading()}
              class="btn btn-md btn-interactive btn-disabled btn-secondary"
            >
              Cancel
            </button>
            <button
              type="submit"
              disabled={createProviderLoading()}
              class="btn btn-md btn-interactive btn-disabled btn-primary"
            >
              <Show when={createProviderLoading()}>
                <LoadingSpinner class="size-3.5 text-b-paper" />
              </Show>
              {createProviderLoading() ? "Creating…" : "Create"}
            </button>
          </div>
        </form>
      </Modal>

      <Modal
        open={editProviderModalOpen}
        onClose={closeEditProviderModal}
        labelledBy="edit-provider-title"
      >
        <p class="mb-2 text-xs font-bold uppercase tracking-[0.35em] text-b-accent">
          Edit
        </p>
        <h3
          id="edit-provider-title"
          class="mb-8 font-['Anton',sans-serif] text-4xl uppercase leading-none tracking-wide text-b-ink"
        >
          Edit provider
        </h3>

        <form
          onSubmit={(e) => {
            e.preventDefault();
            void handleUpdateProvider();
          }}
          class="flex flex-col gap-6"
        >
          <div class="flex flex-col gap-2">
            <label
              for="edit-provider-name"
              class="text-xs font-bold uppercase tracking-widest text-b-ink/70"
            >
              Name
            </label>
            <input
              id="edit-provider-name"
              type="text"
              required
              pattern={nameValidationPattern}
              value={editProviderName()}
              onInput={(e) => {
                setEditProviderName(e.currentTarget.value);
                setEditProviderError(null);
              }}
              class="h-11 w-full border border-b-border bg-b-paper px-4 text-sm font-semibold text-b-ink outline-none transition-all duration-200 placeholder:text-b-ink/25 hover:border-b-border-hover focus-visible:border-b-accent/50 focus-visible:ring-2 focus-visible:ring-b-accent/20"
              placeholder="RouteMesh Economy"
              title={nameValidationHint}
              autocomplete="off"
            />
            <p class="text-xs font-semibold uppercase tracking-wider text-b-ink/40">
              {nameValidationHint}
            </p>
          </div>

          <div class="flex flex-col gap-2">
            <label
              for="edit-provider-pattern"
              class="text-xs font-bold uppercase tracking-widest text-b-ink/70"
            >
              URL Regex Pattern
            </label>
            <input
              id="edit-provider-pattern"
              type="text"
              required
              value={editProviderPattern()}
              onInput={(e) => {
                setEditProviderPattern(e.currentTarget.value);
                setEditProviderError(null);
              }}
              class="h-11 w-full border border-b-border bg-b-paper px-4 font-mono text-sm text-b-ink outline-none transition-all duration-200 placeholder:text-b-ink/25 hover:border-b-border-hover focus-visible:border-b-accent/50 focus-visible:ring-2 focus-visible:ring-b-accent/20"
              placeholder="routeme\.sh/.*/your-eco-key"
              autocomplete="off"
              spellcheck={false}
            />
            <p class="text-xs font-semibold uppercase tracking-wider text-b-ink/40">
              {addressPatternHint}
            </p>
          </div>

          <div class="flex flex-col gap-2">
            <label
              for="edit-provider-rate-limit"
              class="text-xs font-bold uppercase tracking-widest text-b-ink/70"
            >
              Rate limit (req/s)
            </label>
            <input
              id="edit-provider-rate-limit"
              type="number"
              required
              min={1}
              step={1}
              value={editProviderRateLimit()}
              onInput={(e) => {
                setEditProviderRateLimit(e.currentTarget.value);
                setEditProviderError(null);
              }}
              class="h-11 w-full border border-b-border bg-b-paper px-4 text-sm font-semibold text-b-ink outline-none transition-all duration-200 hover:border-b-border-hover focus-visible:border-b-accent/50 focus-visible:ring-2 focus-visible:ring-b-accent/20"
            />
          </div>

          <CheckboxField
            label="Free"
            hint="Requests to this provider cost nothing, e.g. our own nodes."
            checked={editProviderIsFree()}
            onChange={(checked) => {
              setEditProviderIsFree(checked);
              setEditProviderError(null);
            }}
            disabled={editProviderLoading()}
          />

          <Show when={editProviderError()}>
            <p class="border border-red-500/40 bg-red-500/10 px-3 py-3 text-xs font-bold uppercase leading-snug text-red-400">
              {editProviderError()}
            </p>
          </Show>

          <div class="flex flex-col gap-3 sm:flex-row sm:justify-end">
            <button
              type="button"
              onClick={closeEditProviderModal}
              disabled={editProviderLoading()}
              class="btn btn-md btn-interactive btn-disabled btn-secondary"
            >
              Cancel
            </button>
            <button
              type="submit"
              disabled={editProviderLoading()}
              class="btn btn-md btn-interactive btn-disabled btn-primary"
            >
              <Show when={editProviderLoading()}>
                <LoadingSpinner class="size-3.5 text-b-paper" />
              </Show>
              {editProviderLoading() ? "Saving…" : "Save"}
            </button>
          </div>
        </form>
      </Modal>

      <Modal
        open={() => providerToDelete() !== null}
        onClose={closeDeleteProviderModal}
        tone="danger"
        zClass="z-[55]"
        labelledBy="delete-provider-title"
      >
        <p class="mb-2 text-xs font-bold uppercase tracking-[0.35em] text-red-400">
          Confirm Deletion
        </p>
        <h3
          id="delete-provider-title"
          class="mb-4 font-['Anton',sans-serif] text-4xl uppercase leading-none tracking-wide text-b-ink"
        >
          Delete provider
        </h3>
        <p class="mb-8 text-sm font-semibold text-b-ink/70">
          Permanently delete{" "}
          <span class="font-bold text-red-400">
            {providerToDelete()!.name}
          </span>
          ?
          {rpcCountFor(providerToDelete()!.id) > 0 && (
            <>
              {" "}
              Its{" "}
              <span class="font-bold text-b-ink">
                {rpcCountFor(providerToDelete()!.id)} matched endpoint
                {rpcCountFor(providerToDelete()!.id) === 1 ? "" : "s"}
              </span>{" "}
              will be kept and re-matched against the remaining providers (or fall back to Public).
            </>
          )}{" "}
          This cannot be undone.
        </p>

        <Show when={deleteProviderError()}>
          <p class="mb-6 border border-red-500/40 bg-red-500/10 px-3 py-3 text-xs font-bold uppercase leading-snug text-red-400">
            {deleteProviderError()}
          </p>
        </Show>

        <div class="flex flex-col gap-3 sm:flex-row sm:justify-end">
          <button
            type="button"
            onClick={() => setProviderToDelete(null)}
            disabled={deleteProviderLoading()}
            class="btn btn-md btn-interactive btn-disabled btn-secondary"
          >
            Cancel
          </button>
          <button
            type="button"
            onClick={handleDeleteRpcProvider}
            disabled={deleteProviderLoading()}
            class="btn btn-md btn-interactive btn-disabled btn-danger"
          >
            <Show when={deleteProviderLoading()}>
              <LoadingSpinner class="size-3.5" />
            </Show>
            {deleteProviderLoading() ? "Deleting…" : "Delete"}
          </button>
        </div>
      </Modal>
    </>
  );
}
