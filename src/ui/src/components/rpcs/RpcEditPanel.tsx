import { A } from "@solidjs/router";
import { createMemo, createSignal, Show } from "solid-js";
import CapabilityChecklist from "../CapabilityChecklist";
import LoadingSpinner from "../LoadingSpinner";
import WarningIcon from "../icons/WarningIcon";
import ImpactSummary from "./ImpactSummary";
import { useAuth } from "../../lib/auth";
import {
  useApplicationData,
  type ApplicationRpc,
  type ApplicationRpcCheck,
  type ApplicationRpcTag,
} from "../../lib/application-data";
import type { RpcProviderSummary } from "../../lib/reference-data";
import { apiRequest, errorMessage } from "../../lib/api";
import { formatBlockCount, sameCapabilities } from "../../lib/rpc-capabilities";
import { rpcChangeImpact } from "../../lib/rpc-policy";

type RpcEditPanelProps = {
  rpc: ApplicationRpc;
  providers: readonly RpcProviderSummary[];
  providersHref: string;
  environmentRpcs: readonly ApplicationRpc[];
  tags: readonly ApplicationRpcTag[];
  tagsById: ReadonlyMap<string, ApplicationRpcTag>;
  checks: readonly ApplicationRpcCheck[];
  onDone: () => void;
};

function parseLimit(value: string): number | null {
  if (!/^\d+$/.test(value.trim())) return null;
  const parsed = Number(value);
  return Number.isSafeInteger(parsed) && parsed > 0 ? parsed : null;
}

// Manual override of the selected capabilities. Providers are detected automatically from the URL.
export default function RpcEditPanel(props: RpcEditPanelProps) {
  const auth = useAuth();
  const applicationData = useApplicationData();
  const probe = () => props.rpc.lastProbe;

  const [capabilities, setCapabilities] = createSignal<string[]>([
    ...props.rpc.capabilities,
  ]);
  const [limit, setLimit] = createSignal(
    String(props.rpc.ethGetLogsLimit ?? probe()?.ethGetLogsLimit ?? ""),
  );
  const [saving, setSaving] = createSignal(false);
  const [error, setError] = createSignal<string | null>(null);

  const detectedProvider = () =>
    props.rpc.providerId
      ? (props.providers.find((provider) => provider.id === props.rpc.providerId) ?? null)
      : null;
  const isFallbackProvider = () => detectedProvider() === null;

  const hasGetLogs = () => capabilities().includes("GetLogs");
  const limitValid = () => !hasGetLogs() || parseLimit(limit()) !== null;

  const changed = () =>
    !sameCapabilities(capabilities(), props.rpc.capabilities) ||
    (hasGetLogs() ? parseLimit(limit()) : null) !== props.rpc.ethGetLogsLimit;

  const impact = createMemo(() =>
    rpcChangeImpact(
      props.rpc,
      capabilities(),
      props.environmentRpcs,
      props.tags,
      props.checks,
    ),
  );

  const matchesProbe = () => {
    const last = probe();
    return (
      last !== null &&
      sameCapabilities(capabilities(), last.capabilities) &&
      (!hasGetLogs() || parseLimit(limit()) === last.ethGetLogsLimit)
    );
  };

  const resetToProbe = () => {
    const last = probe();
    if (!last) return;
    setCapabilities([...last.capabilities]);
    setLimit(String(last.ethGetLogsLimit ?? ""));
    setError(null);
  };

  const save = async () => {
    const token = auth.token;
    const applicationId = applicationData.applicationId();
    if (!token || !applicationId) return;
    if (!limitValid()) {
      setError("eth_getLogs needs a block limit greater than zero.");
      return;
    }

    setSaving(true);
    setError(null);
    try {
      await apiRequest(
        token,
        "PUT",
        `/api/Applications/${applicationId}/Rpcs/${props.rpc.id}`,
        {
          body: {
            capabilities: capabilities(),
            ethGetLogsLimit: hasGetLogs() ? parseLimit(limit()) : null,
          },
          fallbackError: "Failed to update RPC",
        },
      );
      await applicationData.refreshRpcs();
      props.onDone();
    } catch (err) {
      setError(errorMessage(err, "Failed to update RPC"));
    } finally {
      setSaving(false);
    }
  };

  const annotate = (capability: string) => {
    const last = probe();
    if (!last) return null;
    const detected = last.capabilities.includes(capability);
    const selected = capabilities().includes(capability);
    if (detected === selected) return null;
    return detected ? (
      <span class="border border-green-500/30 px-1 text-[0.55rem] font-bold uppercase tracking-wider text-green-400/70">
        detected
      </span>
    ) : (
      <span class="border border-amber-500/30 px-1 text-[0.55rem] font-bold uppercase tracking-wider text-amber-300/80">
        not detected
      </span>
    );
  };

  return (
    <div class="flex flex-col gap-5">
      <div class="flex flex-wrap items-center justify-between gap-3">
        <span class="text-[0.6rem] font-bold uppercase tracking-[0.3em] text-b-accent">
          Edit RPC
        </span>
        <Show when={probe() && !matchesProbe()}>
          <button
            type="button"
            onClick={resetToProbe}
            disabled={saving()}
            class="text-[0.6rem] font-bold uppercase tracking-widest text-b-ink/50 transition-colors hover:text-b-accent"
          >
            Reset to last probe
          </button>
        </Show>
      </div>

      <div class="grid gap-6 lg:grid-cols-[220px_minmax(0,1fr)]">
        <div class="flex flex-col gap-4">
          <div class="flex flex-col gap-1.5">
            <span class="text-[0.6rem] font-bold uppercase tracking-widest text-b-ink/50">
              Detected provider
            </span>
            <div
              class={`flex items-center gap-2 border px-3 py-2 text-xs font-semibold ${
                isFallbackProvider()
                  ? "border-amber-500/40 bg-amber-500/10 text-amber-300"
                  : "border-b-border bg-b-paper/50 text-b-ink"
              }`}
            >
              <Show when={isFallbackProvider()}>
                <WarningIcon class="size-3.5 shrink-0" />
              </Show>
              <span class="truncate">{detectedProvider()?.name ?? "Public"}</span>
            </div>
            <p class="text-[0.6rem] leading-relaxed text-b-ink/40">
              <Show
                when={isFallbackProvider()}
                fallback={
                  <>
                    Matched automatically from the URL.{" "}
                    <A href={props.providersHref} class="text-b-accent hover:underline">
                      Edit patterns
                    </A>
                  </>
                }
              >
                No provider regex matched this URL — using Public fallback.{" "}
                <A href={props.providersHref} class="text-b-accent hover:underline">
                  Configure providers
                </A>
              </Show>
            </p>
          </div>

          <Show when={hasGetLogs()}>
            <label class="flex flex-col gap-2">
              <span class="text-[0.6rem] font-bold uppercase tracking-widest text-b-ink/50">
                eth_getLogs block limit
              </span>
              <input
                type="text"
                inputmode="numeric"
                value={limit()}
                onInput={(event) => {
                  setLimit(event.currentTarget.value);
                  setError(null);
                }}
                disabled={saving()}
                class={`h-9 w-full border bg-b-paper px-3 text-xs font-semibold text-b-ink outline-none transition-colors focus-visible:border-b-accent/50 ${
                  limitValid() ? "border-b-border hover:border-b-border-hover" : "border-red-500/50"
                }`}
                placeholder="10000"
              />
              <Show when={probe()?.ethGetLogsLimit}>
                {(probed) => (
                  <span class="text-[0.6rem] font-bold uppercase tracking-wider text-b-ink/35">
                    Last probe: {formatBlockCount(probed())}
                  </span>
                )}
              </Show>
            </label>
          </Show>
        </div>

        <CapabilityChecklist
          selected={capabilities()}
          onChange={(next) => {
            setCapabilities(next);
            setError(null);
          }}
          disabled={saving()}
          annotate={annotate}
          class="grid-cols-1 sm:grid-cols-2"
        />
      </div>

      <div class="flex flex-wrap items-center gap-4 border-t border-b-border/60 pt-4">
        <p class="min-w-0 flex-1 text-[0.7rem] leading-relaxed text-b-ink/55">
          <Show
            when={changed()}
            fallback={<span class="text-b-ink/35">No changes yet.</span>}
          >
            <ImpactSummary
              verb="Saving"
              impact={impact()}
              tagsById={props.tagsById}
              chain={props.rpc.chain}
            />
          </Show>
        </p>
        <Show when={error()}>
          <p class="w-full border border-red-500/40 bg-red-500/10 px-3 py-2 text-[0.65rem] font-bold uppercase leading-snug text-red-400">
            {error()}
          </p>
        </Show>
        <div class="flex gap-2">
          <button
            type="button"
            onClick={props.onDone}
            disabled={saving()}
            class="btn btn-sm btn-interactive btn-disabled btn-secondary"
          >
            Cancel
          </button>
          <button
            type="button"
            onClick={() => void save()}
            disabled={saving() || !changed() || !limitValid()}
            class="btn btn-sm btn-interactive btn-disabled btn-primary"
          >
            <Show when={saving()}>
              <LoadingSpinner class="size-3.5 text-b-paper" />
            </Show>
            {saving() ? "Saving…" : "Save"}
          </button>
        </div>
      </div>
    </div>
  );
}
