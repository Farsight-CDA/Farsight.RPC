import { A } from "@solidjs/router";
import { createEffect, createMemo, createSignal, For, on, Show } from "solid-js";
import Modal from "../Modal";
import RpcTagChip from "../RpcTagChip";
import LoadingSpinner from "../LoadingSpinner";
import CheckmarkIcon from "../icons/CheckmarkIcon";
import ChevronDownIcon from "../icons/ChevronDownIcon";
import WarningIcon from "../icons/WarningIcon";
import CapabilityList from "./CapabilityList";
import { useAuth } from "../../lib/auth";
import {
  useApplicationData,
  type ApplicationRpc,
  type ApplicationRpcCheck,
  type ApplicationRpcTag,
} from "../../lib/application-data";
import type { RpcProviderSummary } from "../../lib/reference-data";
import { apiRequest, errorMessage } from "../../lib/api";
import type { RpcCapabilityError } from "../../lib/rpc-capabilities";
import { evaluateChainChecks, resolveTags } from "../../lib/rpc-policy";

type ProbeResult = {
  chainId: number;
  latestBlockNumber: number;
  compatibility: {
    supportsPush0: boolean;
    supportsMCopy: boolean;
    supportsTStore: boolean;
    supportsBaseFee: boolean;
  };
  capabilities: string[];
  ethGetLogsLimit: number | null;
  errors?: RpcCapabilityError[];
};

type CreateRpcModalProps = {
  open: boolean;
  onClose: () => void;
  onCreated: () => void;
  chain: string;
  environmentId: string;
  environmentName: string;
  providers: readonly RpcProviderSummary[];
  providersHref: string;
  environmentRpcs: readonly ApplicationRpc[];
  tags: readonly ApplicationRpcTag[];
  tagsById: ReadonlyMap<string, ApplicationRpcTag>;
  checks: readonly ApplicationRpcCheck[];
};

// The server gives up after 20 seconds; the client waits a little longer to see its answer.
const probeTimeoutMs = 25_000;

function isRpcAddress(value: string): boolean {
  try {
    return ["http:", "https:", "ws:", "wss:"].includes(new URL(value.trim()).protocol);
  } catch {
    return false;
  }
}

// RPCs are created from a probe: the detected capabilities are stored as they are and can be
// overridden afterwards, so a typo in the address never needs a create-then-delete cycle.
export default function CreateRpcModal(props: CreateRpcModalProps) {
  const auth = useAuth();
  const applicationData = useApplicationData();

  const [address, setAddress] = createSignal("");
  const [providerId, setProviderId] = createSignal("");
  const [probing, setProbing] = createSignal(false);
  const [result, setResult] = createSignal<ProbeResult | null>(null);
  const [probeError, setProbeError] = createSignal<string | null>(null);
  const [creating, setCreating] = createSignal(false);
  const [createError, setCreateError] = createSignal<string | null>(null);

  createEffect(
    on(
      () => props.open,
      (open) => {
        if (!open) return;
        setAddress("");
        setProviderId("");
        setResult(null);
        setProbeError(null);
        setCreateError(null);
      },
    ),
  );

  const close = () => {
    if (!creating()) props.onClose();
  };

  const probe = async () => {
    const token = auth.token;
    const value = address().trim();
    if (!token || probing()) return;
    if (!isRpcAddress(value)) {
      setProbeError("Enter a valid HTTP, HTTPS, WS or WSS URL.");
      return;
    }

    setProbing(true);
    setResult(null);
    setProbeError(null);
    setCreateError(null);
    const controller = new AbortController();
    const timeout = globalThis.setTimeout(() => controller.abort(), probeTimeoutMs);
    try {
      const response = await apiRequest(token, "POST", "/api/Rpcs/Validate", {
        body: { address: value, chain: props.chain },
        fallbackError: "Probe failed",
        signal: controller.signal,
      });
      setResult((await response.json()) as ProbeResult);
      if (!providerId()) {
        const host = new URL(value).host.toLowerCase();
        const inferred = props.providers.find((provider) =>
          host.includes(provider.name.toLowerCase()),
        );
        if (inferred) setProviderId(inferred.id);
      }
    } catch (err) {
      setProbeError(
        err instanceof DOMException && err.name === "AbortError"
          ? "RPC validation timed out."
          : errorMessage(err, "Probe failed"),
      );
    } finally {
      globalThis.clearTimeout(timeout);
      setProbing(false);
    }
  };

  const missingLimit = () => {
    const probed = result();
    return probed !== null && probed.capabilities.includes("GetLogs") && !probed.ethGetLogsLimit;
  };

  const create = async () => {
    const token = auth.token;
    const applicationId = applicationData.applicationId();
    const probed = result();
    if (!token || !applicationId || !probed || !providerId() || missingLimit()) return;

    setCreating(true);
    setCreateError(null);
    try {
      await apiRequest(token, "POST", `/api/Applications/${applicationId}/Rpcs`, {
        body: {
          environmentId: props.environmentId,
          chain: props.chain,
          address: address().trim(),
          providerId: providerId(),
          capabilities: probed.capabilities,
          ethGetLogsLimit: probed.capabilities.includes("GetLogs") ? probed.ethGetLogsLimit : null,
          order: props.environmentRpcs
            .filter((rpc) => rpc.chain === props.chain)
            .reduce((max, rpc) => Math.max(max, rpc.order + 1), 0),
        },
        fallbackError: "Failed to create RPC",
      });
      await applicationData.refreshRpcs();
      props.onCreated();
    } catch (err) {
      setCreateError(errorMessage(err, "Failed to create RPC"));
    } finally {
      setCreating(false);
    }
  };

  // Tags the new RPC would get and checks it would fix, as the lowest-priority RPC of the chain.
  const preview = createMemo(() => {
    const probed = result();
    if (!probed) return null;
    const candidate: ApplicationRpc = {
      id: "new-rpc",
      environmentId: props.environmentId,
      chain: props.chain,
      address: address(),
      providerId: providerId(),
      applicationId: applicationData.applicationId() ?? "",
      capabilities: probed.capabilities,
      ethGetLogsLimit: probed.ethGetLogsLimit,
      order: Number.MAX_SAFE_INTEGER,
      tagIds: [],
      invalidTagIds: [],
      lastProbe: null,
    };
    const after = resolveTags([...props.environmentRpcs, candidate], props.tags);
    const failingBefore = evaluateChainChecks(
      props.chain,
      props.environmentId,
      props.environmentRpcs,
      props.checks,
    );
    const failingAfter = evaluateChainChecks(props.chain, props.environmentId, after, props.checks);
    return {
      tags: after
        .find((rpc) => rpc.id === candidate.id)!
        .tagIds.map((tagId) => props.tagsById.get(tagId)!)
        .sort((a, b) => a.name.localeCompare(b.name)),
      fixed: failingBefore.filter(
        (failure) => !failingAfter.some((item) => item.check.id === failure.check.id),
      ),
    };
  });

  const compatibility = () => {
    const report = result()?.compatibility;
    if (!report) return [];
    return [
      ["PUSH0", report.supportsPush0],
      ["MCOPY", report.supportsMCopy],
      ["TSTORE", report.supportsTStore],
      ["BASEFEE", report.supportsBaseFee],
    ] as const;
  };

  const reasons = () =>
    new Map((result()?.errors ?? []).map((error) => [error.capability as string, error.error]));

  const label = "mb-2 block text-[0.6rem] font-bold uppercase tracking-widest text-b-ink/50";

  return (
    <Modal open={() => props.open} onClose={close} width="max-w-3xl" flush labelledBy="create-rpc-title">
      <div class="flex items-start justify-between border-b border-b-border px-8 py-5">
        <div>
          <p class="text-[0.65rem] font-bold uppercase tracking-[0.35em] text-b-accent">New RPC</p>
          <h3
            id="create-rpc-title"
            class="mt-1 font-['Anton',sans-serif] text-3xl tracking-wide text-b-ink"
          >
            {props.chain}
            <span class="ml-3 text-sm uppercase tracking-widest text-b-ink/40">
              {props.environmentName}
            </span>
          </h3>
        </div>
      </div>

      <div class="flex flex-col gap-6 px-8 py-6">
        <div>
          <label for="new-rpc-address" class={label}>
            Address
          </label>
          <div class="flex gap-2">
            <input
              id="new-rpc-address"
              type="url"
              value={address()}
              onInput={(event) => {
                setAddress(event.currentTarget.value);
                setResult(null);
                setProbeError(null);
              }}
              onKeyDown={(event) => {
                if (event.key === "Enter") {
                  event.preventDefault();
                  void probe();
                }
              }}
              readOnly={probing()}
              placeholder="https://rpc.example.com"
              autocomplete="off"
              class="h-10 min-w-0 flex-1 border border-b-border bg-b-paper px-3 text-sm font-semibold text-b-ink outline-none transition-colors placeholder:text-b-ink/25 hover:border-b-border-hover focus-visible:border-b-accent/50 read-only:text-b-ink/50"
            />
            <button
              type="button"
              onClick={() => void probe()}
              disabled={probing() || address().trim().length === 0}
              class={`btn btn-sm btn-interactive btn-disabled ${result() ? "btn-secondary" : "btn-primary"}`}
            >
              <Show when={probing()}>
                <LoadingSpinner class="size-3.5" />
              </Show>
              {probing() ? "Probing…" : result() ? "Probe again" : "Probe"}
            </button>
          </div>
          <p class="mt-2 text-[0.65rem] text-b-ink/35">
            The probe checks the chain id and detects capabilities. You can override them once the RPC exists.
          </p>
          <Show when={probeError()}>
            <p class="mt-3 flex items-start gap-2 border border-red-500/40 bg-red-500/10 px-3 py-2 text-[0.7rem] font-semibold leading-snug text-red-300">
              <WarningIcon class="mt-0.5 size-3.5 shrink-0" />
              {probeError()}
            </p>
          </Show>
        </div>

        <Show when={result()}>
          {(probed) => (
            <>
              <div class="border border-b-border bg-b-paper/40 px-5 py-4">
                <div class="mb-4 flex flex-wrap items-center gap-x-4 gap-y-1 text-[0.6rem] font-bold uppercase tracking-widest text-b-ink/40">
                  <span class="inline-flex items-center gap-1.5 text-green-400/90">
                    <CheckmarkIcon class="size-3.5" /> Probe passed
                  </span>
                  <span>chain id {probed().chainId}</span>
                  <span>block #{probed().latestBlockNumber.toLocaleString("en-US")}</span>
                  <span>
                    {compatibility()
                      .filter(([, supported]) => supported)
                      .map(([name]) => name)
                      .join(" · ") || "no recent opcodes"}
                  </span>
                </div>
                <CapabilityList
                  selected={probed().capabilities}
                  selectedLimit={probed().ethGetLogsLimit}
                  probed={null}
                  probedLimit={null}
                  mode="markers"
                  reasons={reasons()}
                  class="grid-cols-2"
                />
                <Show when={missingLimit()}>
                  <p class="mt-3 text-[0.65rem] font-bold uppercase tracking-wider text-amber-300">
                    eth_getLogs works but no block limit was found. Probe again to create this RPC.
                  </p>
                </Show>
              </div>

              <div class="grid gap-6 sm:grid-cols-2">
                <div>
                  <label for="new-rpc-provider" class={label}>
                    Provider
                  </label>
                  <Show
                    when={props.providers.length > 0}
                    fallback={
                      <A href={props.providersHref} class="text-xs text-b-accent hover:underline">
                        Create a provider first
                      </A>
                    }
                  >
                    <div class="relative">
                      <select
                        id="new-rpc-provider"
                        value={providerId()}
                        onChange={(event) => setProviderId(event.currentTarget.value)}
                        class="h-10 w-full cursor-pointer appearance-none border border-b-border bg-b-paper px-3 pr-8 text-sm font-semibold text-b-ink outline-none transition-colors hover:border-b-border-hover focus-visible:border-b-accent/50"
                      >
                        <option value="" disabled class="bg-b-field">
                          Select a provider
                        </option>
                        <For each={props.providers}>
                          {(provider) => (
                            <option value={provider.id} class="bg-b-field">
                              {provider.name}
                            </option>
                          )}
                        </For>
                      </select>
                      <ChevronDownIcon class="pointer-events-none absolute right-3 top-1/2 size-4 -translate-y-1/2 text-b-ink/50" />
                    </div>
                  </Show>
                </div>

                <div>
                  <p class={label}>Once created</p>
                  <div class="flex flex-wrap items-center gap-1.5 text-[0.7rem] text-b-ink/55">
                    <Show
                      when={(preview()?.tags.length ?? 0) > 0}
                      fallback={<span class="text-b-ink/35">Gets no automatic tags.</span>}
                    >
                      Gets
                      <For each={preview()!.tags}>{(tag) => <RpcTagChip tag={tag} />}</For>
                    </Show>
                  </div>
                  <For each={preview()?.fixed ?? []}>
                    {(failure) => (
                      <p class="mt-1.5 text-[0.7rem] text-b-ink/55">
                        Fixes{" "}
                        <span class="font-bold text-green-400">
                          {failure.check.requirements
                            .map(
                              (requirement) =>
                                `≥${requirement.minCount} ${props.tagsById.get(requirement.tagId)?.name ?? "unknown tag"}`,
                            )
                            .join(" + ")}
                        </span>{" "}
                        on {props.chain}
                      </p>
                    )}
                  </For>
                </div>
              </div>
            </>
          )}
        </Show>

        <Show when={createError()}>
          <p class="border border-red-500/40 bg-red-500/10 px-3 py-2 text-[0.65rem] font-bold uppercase leading-snug text-red-400">
            {createError()}
          </p>
        </Show>
      </div>

      <div class="flex justify-end gap-3 border-t border-b-border px-8 py-4">
        <button
          type="button"
          onClick={close}
          disabled={creating()}
          class="btn btn-md btn-interactive btn-disabled btn-secondary"
        >
          Cancel
        </button>
        <button
          type="button"
          onClick={() => void create()}
          disabled={creating() || probing() || !result() || !providerId() || missingLimit()}
          class="btn btn-md btn-interactive btn-disabled btn-primary"
        >
          <Show when={creating()}>
            <LoadingSpinner class="size-3.5 text-b-paper" />
          </Show>
          {creating() ? "Creating…" : "Create RPC"}
        </button>
      </div>
    </Modal>
  );
}
