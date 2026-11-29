import { createMemo, createSignal, For, Show } from "solid-js";
import Popover from "../Popover";
import RpcTagChip from "../RpcTagChip";
import LoadingSpinner from "../LoadingSpinner";
import ChevronDownIcon from "../icons/ChevronDownIcon";
import CopyIcon from "../icons/CopyIcon";
import PencilIcon from "../icons/PencilIcon";
import PinIcon from "../icons/PinIcon";
import TrashIcon from "../icons/TrashIcon";
import WarningIcon from "../icons/WarningIcon";
import CapabilityList from "./CapabilityList";
import ImpactSummary from "./ImpactSummary";
import ManualTagsPopover from "./ManualTagsPopover";
import RpcEditPanel from "./RpcEditPanel";
import { useAuth } from "../../lib/auth";
import {
  useApplicationData,
  type ApplicationRpc,
  type ApplicationRpcCheck,
  type ApplicationRpcTag,
} from "../../lib/application-data";
import type { RpcProviderSummary } from "../../lib/reference-data";
import { apiRequest, errorMessage, formatRelativeTime } from "../../lib/api";
import { createCopyFeedback } from "../../lib/createCopyFeedback";
import { capabilityGroupsFor, sameCapabilities } from "../../lib/rpc-capabilities";
import { describeUnmetConditions, rpcChangeImpact } from "../../lib/rpc-policy";

export const rpcRowGrid =
  "grid grid-cols-[16px_22px_16px_96px_minmax(0,1fr)_minmax(0,22rem)_32px] items-center gap-x-3";

type RpcRowProps = {
  rpc: ApplicationRpc;
  index: number;
  providers: readonly RpcProviderSummary[];
  providersHref: string;
  policyHref: string;
  environmentRpcs: readonly ApplicationRpc[];
  tags: readonly ApplicationRpcTag[];
  tagsById: ReadonlyMap<string, ApplicationRpcTag>;
  checks: readonly ApplicationRpcCheck[];
  draggable: boolean;
  dragging: boolean;
  onDragStart: (event: DragEvent) => void;
  onDragEnd: () => void;
  onDelete: () => void;
};

function splitAddress(address: string) {
  try {
    const url = new URL(address);
    const path = url.pathname === "/" ? "" : url.pathname;
    return {
      scheme: url.protocol.startsWith("ws") ? "WS" : "HTTP",
      host: url.host,
      rest: `${path}${url.search}`,
    };
  } catch {
    return { scheme: "?", host: address, rest: "" };
  }
}

export default function RpcRow(props: RpcRowProps) {
  const auth = useAuth();
  const applicationData = useApplicationData();
  const { copied, copy } = createCopyFeedback();

  const [expanded, setExpanded] = createSignal(false);
  const [editing, setEditing] = createSignal(false);
  const [menuOpen, setMenuOpen] = createSignal(false);
  const [tagsOpen, setTagsOpen] = createSignal(false);
  const [probing, setProbing] = createSignal(false);
  // "fresh" right after a re-probe, "stored" when reviewing an older probe.
  const [reviewing, setReviewing] = createSignal<"fresh" | "stored" | null>(null);
  const [probeNote, setProbeNote] = createSignal<string | null>(null);
  const [actionError, setActionError] = createSignal<string | null>(null);
  const [applying, setApplying] = createSignal(false);

  let tagsCell: HTMLDivElement | undefined;
  let menuButton: HTMLButtonElement | undefined;

  const address = createMemo(() => splitAddress(props.rpc.address));
  const providerName = () =>
    props.providers.find((provider) => provider.id === props.rpc.providerId)?.name ??
    "Unknown";

  const validTags = () =>
    props.rpc.tagIds
      .map((tagId) => props.tagsById.get(tagId))
      .filter((tag): tag is ApplicationRpcTag => tag !== undefined)
      .sort((a, b) => a.name.localeCompare(b.name));

  const staleTags = () =>
    props.rpc.invalidTagIds
      .map((tagId) => props.tagsById.get(tagId))
      .filter((tag): tag is ApplicationRpcTag => tag !== undefined)
      .sort((a, b) => a.name.localeCompare(b.name));

  const probe = () => props.rpc.lastProbe;

  const differsFromProbe = createMemo(() => {
    const last = probe();
    if (!last) return false;
    if (!sameCapabilities(props.rpc.capabilities, last.capabilities)) return true;
    return (
      props.rpc.capabilities.includes("GetLogs") &&
      props.rpc.ethGetLogsLimit !== last.ethGetLogsLimit
    );
  });

  const showReview = () => reviewing() !== null && differsFromProbe() && !editing();

  const gained = () =>
    probe()?.capabilities.filter((capability) => !props.rpc.capabilities.includes(capability)) ?? [];
  const lost = () =>
    props.rpc.capabilities.filter((capability) => !probe()?.capabilities.includes(capability));

  const probeImpact = createMemo(() =>
    rpcChangeImpact(
      props.rpc,
      probe()?.capabilities ?? props.rpc.capabilities,
      props.environmentRpcs,
      props.tags,
      props.checks,
    ),
  );

  const capabilityTotal = () =>
    capabilityGroupsFor(props.rpc.capabilities, probe()?.capabilities ?? []).reduce(
      (count, group) => count + group.capabilities.length,
      0,
    );

  const toggleExpanded = () => {
    if (expanded()) {
      setEditing(false);
      setReviewing(null);
    }
    setExpanded(!expanded());
  };

  const startEditing = () => {
    setMenuOpen(false);
    setExpanded(true);
    setReviewing(null);
    setProbeNote(null);
    setActionError(null);
    setEditing(true);
  };

  const reprobe = async () => {
    const token = auth.token;
    const applicationId = applicationData.applicationId();
    if (!token || !applicationId || probing()) return;

    setMenuOpen(false);
    setExpanded(true);
    setEditing(false);
    setProbing(true);
    setProbeNote(null);
    setActionError(null);
    try {
      await apiRequest(
        token,
        "POST",
        `/api/Applications/${applicationId}/Rpcs/${props.rpc.id}/Probe`,
        { fallbackError: "Probe failed" },
      );
      await applicationData.refreshRpcs();
      setReviewing("fresh");
      if (!differsFromProbe()) setProbeNote("Probe matches the selected capabilities");
    } catch (err) {
      setActionError(errorMessage(err, "Probe failed"));
    } finally {
      setProbing(false);
    }
  };

  const applyProbe = async () => {
    const token = auth.token;
    const applicationId = applicationData.applicationId();
    const last = probe();
    if (!token || !applicationId || !last) return;

    const hasGetLogs = last.capabilities.includes("GetLogs");
    if (hasGetLogs && last.ethGetLogsLimit === null) {
      setActionError("The probe found eth_getLogs without a block limit. Edit the RPC to set one.");
      return;
    }

    setApplying(true);
    setActionError(null);
    try {
      await apiRequest(token, "PUT", `/api/Applications/${applicationId}/Rpcs/${props.rpc.id}`, {
        body: {
          capabilities: last.capabilities,
          ethGetLogsLimit: hasGetLogs ? last.ethGetLogsLimit : null,
        },
        fallbackError: "Failed to apply probe",
      });
      await applicationData.refreshRpcs();
      setReviewing(null);
    } catch (err) {
      setActionError(errorMessage(err, "Failed to apply probe"));
    } finally {
      setApplying(false);
    }
  };

  const menuItem =
    "flex w-full items-center gap-2 px-3 py-2 text-left text-[0.65rem] font-bold uppercase tracking-wider transition-colors hover:bg-b-stripe disabled:opacity-40";

  return (
    <div data-rpc-sort-item class={props.dragging ? "opacity-40" : ""}>
      <div
        draggable={props.draggable}
        onDragStart={(event) => props.onDragStart(event)}
        onDragEnd={() => props.onDragEnd()}
        onClick={(event) => {
          if ((event.target as HTMLElement).closest("button, a, [data-row-action]")) return;
          toggleExpanded();
        }}
        class={`${rpcRowGrid} min-h-12 cursor-pointer border-b border-b-border/50 px-6 py-2 transition-colors ${
          expanded() ? "bg-b-stripe" : "hover:bg-b-stripe/60"
        }`}
      >
        <span
          class={`select-none text-sm leading-none ${
            props.draggable ? "cursor-grab text-b-ink/25 hover:text-b-ink/60" : "text-b-ink/10"
          }`}
          title={props.draggable ? "Drag to change the priority" : "Clear the filters to reorder"}
        >
          ⠿
        </span>
        <span class="text-xs font-bold text-b-accent">{props.index + 1}</span>
        <span class={`text-b-ink/40 transition-transform ${expanded() ? "" : "-rotate-90"}`}>
          <ChevronDownIcon class="size-3.5" />
        </span>
        <span class="truncate text-xs font-semibold text-b-ink/60" title={providerName()}>
          {providerName()}
        </span>
        <span class="group/endpoint flex min-w-0 items-center gap-2 text-xs">
          <span
            class={`shrink-0 border px-1 text-[0.55rem] font-bold tracking-wider ${
              address().scheme === "WS"
                ? "border-violet-400/30 text-violet-300/80"
                : "border-b-ink/20 text-b-ink/50"
            }`}
          >
            {address().scheme}
          </span>
          <span class="truncate" title={props.rpc.address}>
            <span class="font-semibold text-b-ink">{address().host}</span>
            <span class="text-b-ink/30">{address().rest}</span>
          </span>
          <button
            type="button"
            onClick={() => copy(props.rpc.address)}
            class="shrink-0 text-b-ink/40 opacity-0 transition-opacity hover:text-b-ink focus-visible:opacity-100 group-hover/endpoint:opacity-100"
            title={copied() ? "Copied" : "Copy URL"}
          >
            <CopyIcon class={`size-3.5 ${copied() ? "text-b-accent" : ""}`} />
          </button>
          <Show when={differsFromProbe()}>
            <span
              class="size-1.5 shrink-0 rounded-full bg-amber-400/80"
              title="The selected capabilities differ from the last probe"
            />
          </Show>
        </span>
        <div
          ref={tagsCell}
          data-row-action
          role="button"
          tabindex="0"
          onClick={() => setTagsOpen(!tagsOpen())}
          onKeyDown={(event) => {
            if (event.key === "Enter" || event.key === " ") {
              event.preventDefault();
              setTagsOpen(!tagsOpen());
            }
          }}
          class={`-my-1 flex min-h-7 flex-wrap items-center gap-1 px-1 py-1 outline-offset-2 transition-colors hover:outline hover:outline-1 hover:outline-b-border-hover ${
            tagsOpen() ? "outline outline-1 outline-b-accent/60" : ""
          }`}
          title="Manual tags"
        >
          <For each={validTags()}>{(tag) => <RpcTagChip tag={tag} />}</For>
          <For each={staleTags()}>
            {(tag) => (
              <RpcTagChip
                tag={tag}
                invalid
                title={`Assigned, but not applied: ${
                  describeUnmetConditions(tag.conditions, props.rpc.capabilities) ?? "conditions fail"
                }`}
              />
            )}
          </For>
          <Show when={validTags().length === 0 && staleTags().length === 0}>
            <span class="inline-flex items-center gap-1 text-[0.65rem] font-bold uppercase tracking-wider text-b-ink/20">
              <PinIcon class="size-3" /> tag
            </span>
          </Show>
        </div>
        <button
          ref={menuButton}
          type="button"
          onClick={() => setMenuOpen(!menuOpen())}
          class={`flex h-7 items-center justify-center text-lg leading-none transition-colors ${
            menuOpen() ? "text-b-ink" : "text-b-ink/30 hover:text-b-ink"
          }`}
          title="Actions"
        >
          ⋯
        </button>
      </div>

      <ManualTagsPopover
        open={tagsOpen()}
        onClose={() => setTagsOpen(false)}
        anchor={tagsCell}
        rpc={props.rpc}
        tags={props.tags}
        policyHref={props.policyHref}
      />

      <Popover
        open={menuOpen()}
        onClose={() => setMenuOpen(false)}
        anchor={menuButton}
        align="right"
        class="w-44 py-1"
      >
        <button type="button" onClick={startEditing} class={`${menuItem} text-b-ink`}>
          <PencilIcon class="size-3.5" /> Edit
        </button>
        <button
          type="button"
          onClick={() => void reprobe()}
          disabled={probing()}
          class={`${menuItem} text-b-ink/80`}
        >
          <span class="inline-block w-3.5 text-center">↻</span> Re-probe
        </button>
        <button
          type="button"
          onClick={() => {
            copy(props.rpc.address);
            setMenuOpen(false);
          }}
          class={`${menuItem} text-b-ink/80`}
        >
          <CopyIcon class="size-3.5" /> Copy URL
        </button>
        <div class="my-1 border-t border-b-border" />
        <button
          type="button"
          onClick={() => {
            setMenuOpen(false);
            props.onDelete();
          }}
          class={`${menuItem} text-red-400`}
        >
          <TrashIcon class="size-3.5" /> Delete
        </button>
      </Popover>

      <Show when={expanded()}>
        <div class="border-b border-b-border bg-b-paper/40 px-6 py-5 pl-[90px]">
          <Show
            when={!editing()}
            fallback={
              <RpcEditPanel
                rpc={props.rpc}
                providers={props.providers}
                providersHref={props.providersHref}
                environmentRpcs={props.environmentRpcs}
                tags={props.tags}
                tagsById={props.tagsById}
                checks={props.checks}
                onDone={() => setEditing(false)}
              />
            }
          >
            <Show
              when={showReview()}
              fallback={
                <div class="mb-4 flex flex-wrap items-center justify-between gap-3">
                  <span class="text-[0.6rem] font-bold uppercase tracking-[0.3em] text-b-accent">
                    Capabilities{" "}
                    <span class="tracking-widest text-b-ink/30">
                      · {props.rpc.capabilities.length} of {capabilityTotal()}
                    </span>
                  </span>
                  <span class="flex flex-wrap items-center gap-3">
                    <Show when={probeNote()}>
                      <span class="text-[0.6rem] font-bold uppercase tracking-widest text-green-400/80">
                        {probeNote()}
                      </span>
                    </Show>
                    <span class="text-[0.6rem] font-bold uppercase tracking-widest text-b-ink/30">
                      <Show when={probe()} fallback="never probed">
                        {(last) => (
                          <span title={new Date(last().probedAt).toLocaleString()}>
                            probed {formatRelativeTime(last().probedAt)}
                          </span>
                        )}
                      </Show>
                      <Show when={differsFromProbe()}>
                        {" · "}
                        <button
                          type="button"
                          onClick={() => {
                            setProbeNote(null);
                            setReviewing("stored");
                          }}
                          class="font-bold uppercase tracking-widest text-amber-300/80 transition-colors hover:text-amber-200"
                        >
                          differs · review
                        </button>
                      </Show>
                    </span>
                    <button
                      type="button"
                      onClick={startEditing}
                      class="btn btn-sm btn-interactive btn-secondary"
                    >
                      Edit
                    </button>
                    <button
                      type="button"
                      onClick={() => void reprobe()}
                      disabled={probing()}
                      class="btn btn-sm btn-interactive btn-disabled btn-secondary"
                    >
                      <Show when={probing()}>
                        <LoadingSpinner class="size-3.5" />
                      </Show>
                      {probing() ? "Probing…" : "Re-probe"}
                    </button>
                  </span>
                </div>
              }
            >
              <div class="mb-5 flex flex-wrap items-center gap-4 border border-amber-500/30 bg-amber-500/5 px-4 py-3">
                <div class="min-w-0 flex-1">
                  <p class="text-xs font-bold text-b-ink">
                    {reviewing() === "fresh" ? "Probe found " : "Last probe found "}
                    <Show when={gained().length > 0}>
                      <span class="text-green-400">{gained().length} new</span>
                    </Show>
                    <Show when={gained().length > 0 && lost().length > 0}> and </Show>
                    <Show when={lost().length > 0}>
                      <span class="text-red-400">{lost().length} missing</span>
                    </Show>
                    <Show when={gained().length > 0 || lost().length > 0} fallback="a different eth_getLogs limit">
                      {" "}capabilit{gained().length + lost().length === 1 ? "y" : "ies"}
                    </Show>
                  </p>
                  <div class="mt-1 flex items-start gap-1.5 text-[0.7rem] text-b-ink/55">
                    <WarningIcon class="mt-0.5 size-3.5 shrink-0 text-amber-300" />
                    <ImpactSummary
                      verb="Applying"
                      impact={probeImpact()}
                      tagsById={props.tagsById}
                      chain={props.rpc.chain}
                    />
                  </div>
                </div>
                <button
                  type="button"
                  onClick={() => setReviewing(null)}
                  disabled={applying()}
                  class="btn btn-sm btn-interactive btn-disabled btn-secondary"
                >
                  Discard
                </button>
                <button
                  type="button"
                  onClick={() => void applyProbe()}
                  disabled={applying()}
                  class="btn btn-sm btn-interactive btn-disabled btn-primary"
                >
                  <Show when={applying()}>
                    <LoadingSpinner class="size-3.5 text-b-paper" />
                  </Show>
                  Apply
                </button>
              </div>
            </Show>

            <Show when={actionError()}>
              <p class="mb-4 border border-red-500/40 bg-red-500/10 px-3 py-2 text-[0.65rem] font-bold uppercase leading-snug text-red-400">
                {actionError()}
              </p>
            </Show>

            <CapabilityList
              selected={props.rpc.capabilities}
              selectedLimit={props.rpc.ethGetLogsLimit}
              probed={probe()?.capabilities ?? null}
              probedLimit={probe()?.ethGetLogsLimit ?? null}
              mode={showReview() ? "diff" : "markers"}
            />
          </Show>
        </div>
      </Show>
    </div>
  );
}
