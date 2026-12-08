import { A } from "@solidjs/router";
import { createMemo, createSignal, For, Show } from "solid-js";
import Popover from "../Popover";
import RpcTagChip from "../RpcTagChip";
import LoadingSpinner from "../LoadingSpinner";
import CheckmarkIcon from "../icons/CheckmarkIcon";
import { useAuth } from "../../lib/auth";
import {
  useApplicationData,
  type ApplicationRpc,
  type ApplicationRpcTag,
} from "../../lib/application-data";
import type { RpcProviderSummary } from "../../lib/reference-data";
import { apiRequest, errorMessage } from "../../lib/api";
import { describeUnmetConditions, isManuallyAssigned } from "../../lib/rpc-policy";

type ManualTagsPopoverProps = {
  open: boolean;
  onClose: () => void;
  anchor: HTMLElement | undefined;
  rpc: ApplicationRpc;
  providers: readonly RpcProviderSummary[];
  tags: readonly ApplicationRpcTag[];
  policyHref: string;
};

export default function ManualTagsPopover(props: ManualTagsPopoverProps) {
  const auth = useAuth();
  const applicationData = useApplicationData();
  const [busyTagId, setBusyTagId] = createSignal<string | null>(null);
  const [error, setError] = createSignal<string | null>(null);

  const manualTags = createMemo(() =>
    props.tags
      .filter((tag) => tag.type === "Manual")
      .sort((a, b) => a.name.localeCompare(b.name)),
  );

  const automaticTags = createMemo(() =>
    props.tags
      .filter((tag) => tag.type === "Automatic" && props.rpc.tagIds.includes(tag.id))
      .sort((a, b) => a.name.localeCompare(b.name)),
  );

  const toggle = async (tag: ApplicationRpcTag, assign: boolean) => {
    const token = auth.token;
    const applicationId = applicationData.applicationId();
    if (!token || !applicationId) return;

    setError(null);
    setBusyTagId(tag.id);
    try {
      await apiRequest(
        token,
        assign ? "PUT" : "DELETE",
        `/api/Applications/${applicationId}/Tags/${tag.id}/Rpcs/${props.rpc.id}`,
        { fallbackError: assign ? "Failed to assign tag" : "Failed to remove tag" },
      );
      await applicationData.refreshRpcs();
    } catch (err) {
      setError(errorMessage(err, "Failed to update tag"));
    } finally {
      setBusyTagId(null);
    }
  };

  const host = () => {
    try {
      return new URL(props.rpc.address).host;
    } catch {
      return props.rpc.address;
    }
  };

  return (
    <Popover
      open={props.open}
      onClose={() => {
        setError(null);
        props.onClose();
      }}
      anchor={props.anchor}
      class="w-80"
    >
      <div class="border-b border-b-border px-4 py-3">
        <p class="text-[0.6rem] font-bold uppercase tracking-[0.3em] text-b-accent">
          Manual tags
        </p>
        <p class="mt-0.5 truncate text-xs text-b-ink/50">{host()}</p>
      </div>

      <Show
        when={manualTags().length > 0}
        fallback={
          <p class="px-4 py-3 text-[0.7rem] leading-relaxed text-b-ink/50">
            No manual tags yet.{" "}
            <A href={props.policyHref} class="text-b-accent hover:underline">
              Create one in Policy
            </A>
            .
          </p>
        }
      >
        <div class="max-h-80 overflow-y-auto py-1">
          <For each={manualTags()}>
            {(tag) => {
              const assigned = () => isManuallyAssigned(props.rpc, tag.id);
              const stale = () => props.rpc.invalidTagIds.includes(tag.id);
              const unmet = () =>
                describeUnmetConditions(tag, props.rpc, props.providers);
              const disabled = () =>
                busyTagId() !== null || (!assigned() && unmet() !== null);
              return (
                <button
                  type="button"
                  onClick={() => void toggle(tag, !assigned())}
                  disabled={disabled()}
                  class={`flex w-full items-start gap-3 px-4 py-2.5 text-left transition-colors disabled:cursor-not-allowed ${
                    stale() ? "bg-amber-500/5 hover:bg-amber-500/10" : "hover:bg-b-stripe"
                  } disabled:hover:bg-transparent`}
                  title={tag.description || undefined}
                >
                  <span
                    class={`mt-0.5 flex size-4 shrink-0 items-center justify-center border ${
                      stale()
                        ? "border-amber-400/60 bg-amber-500/20 text-amber-300"
                        : assigned()
                          ? "border-b-accent bg-b-accent/30 text-b-ink"
                          : "border-b-border bg-b-paper"
                    }`}
                  >
                    <Show when={busyTagId() === tag.id} fallback={
                      <Show when={assigned()}>
                        <CheckmarkIcon class="size-3" />
                      </Show>
                    }>
                      <LoadingSpinner class="size-3" />
                    </Show>
                  </span>
                  <span
                    class={`min-w-0 flex-1 ${!assigned() && unmet() !== null ? "opacity-50" : ""}`}
                  >
                    <RpcTagChip tag={tag} invalid={stale()} />
                    <Show when={unmet()}>
                      {(reason) => (
                        <span
                          class={`mt-1 block text-[0.6rem] font-bold uppercase tracking-wider ${
                            stale() ? "text-amber-300/80" : "text-b-ink/50"
                          }`}
                        >
                          {stale() ? `Not applied · ${reason()}` : reason()}
                        </span>
                      )}
                    </Show>
                  </span>
                </button>
              );
            }}
          </For>
        </div>
      </Show>

      <Show when={error()}>
        <p class="border-t border-b-border bg-red-500/10 px-4 py-2.5 text-[0.65rem] font-bold uppercase leading-snug text-red-400">
          {error()}
        </p>
      </Show>

      <div class="border-t border-b-border px-4 py-2.5 text-[0.6rem] font-bold uppercase tracking-wider text-b-ink/35">
        Automatic:{" "}
        <Show when={automaticTags().length > 0} fallback={<span>none</span>}>
          <span class="text-b-ink/60">
            {automaticTags()
              .map((tag) => tag.name)
              .join(", ")}
          </span>
        </Show>
      </div>
    </Popover>
  );
}
