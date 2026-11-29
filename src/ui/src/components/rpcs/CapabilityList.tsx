import { For, Show } from "solid-js";
import CheckmarkIcon from "../icons/CheckmarkIcon";
import {
  capabilityGroupsFor,
  formatBlockCount,
  formatRpcCapability,
} from "../../lib/rpc-capabilities";

type CapabilityListProps = {
  selected: readonly string[];
  selectedLimit: number | null;
  // Capabilities of the last probe; null when the RPC was never probed.
  probed: readonly string[] | null;
  probedLimit: number | null;
  // "diff" highlights what applying the probe would change, "markers" annotates
  // capabilities that were selected or deselected by hand.
  mode: "diff" | "markers";
  // Why capabilities were not detected, shown on hover.
  reasons?: ReadonlyMap<string, string>;
  class?: string;
};

export default function CapabilityList(props: CapabilityListProps) {
  const groups = () => capabilityGroupsFor(props.selected, props.probed ?? []);
  const isSelected = (capability: string) => props.selected.includes(capability);
  const isDetected = (capability: string) => props.probed?.includes(capability) ?? false;
  const isProbed = () => props.probed !== null;

  const limitLabel = (capability: string) => {
    if (capability !== "GetLogs") return null;
    const selected = isSelected(capability) ? props.selectedLimit : null;
    const probed = isDetected(capability) ? props.probedLimit : null;
    if (props.mode === "diff" && isProbed() && selected !== probed) {
      if (selected !== null && probed !== null)
        return `${selected.toLocaleString("en-US")} → ${formatBlockCount(probed)}`;
      return probed !== null ? formatBlockCount(probed) : null;
    }
    return selected !== null ? formatBlockCount(selected) : null;
  };

  return (
    <div class={`grid gap-x-6 gap-y-4 ${props.class ?? "grid-cols-2 xl:grid-cols-4"}`}>
      <For each={groups()}>
        {(group) => (
          <div>
            <p class="mb-1.5 text-[0.6rem] font-bold uppercase tracking-widest text-b-ink/45">
              {group.name}{" "}
              <span class="text-b-ink/25">
                {group.capabilities.filter(isSelected).length}/{group.capabilities.length}
              </span>
            </p>
            <For each={group.capabilities}>
              {(capability) => {
                const gained = () =>
                  props.mode === "diff" && isProbed() && isDetected(capability) && !isSelected(capability);
                const lost = () =>
                  props.mode === "diff" && isProbed() && !isDetected(capability) && isSelected(capability);
                const limitChanged = () =>
                  props.mode === "diff" &&
                  capability === "GetLogs" &&
                  isSelected(capability) &&
                  isDetected(capability) &&
                  props.selectedLimit !== props.probedLimit;
                const manual = () =>
                  props.mode === "markers" && isProbed() && isSelected(capability) && !isDetected(capability);
                const undetectedReason = () =>
                  isDetected(capability) ? undefined : props.reasons?.get(capability);
                return (
                  <Show
                    when={!gained() && !lost()}
                    fallback={
                      <p
                        class={`-mx-1 flex items-center gap-1.5 px-1 py-0.5 text-[0.7rem] ${
                          gained()
                            ? "bg-green-500/10 text-green-300"
                            : "bg-red-500/10 text-red-300"
                        }`}
                      >
                        <span class="inline-block w-3 text-center font-bold">
                          {gained() ? "+" : "−"}
                        </span>
                        <span class={lost() ? "line-through decoration-red-400/50" : ""}>
                          {formatRpcCapability(capability)}
                        </span>
                        <Show when={gained() && limitLabel(capability)}>
                          <span class="text-green-300/60">· {limitLabel(capability)}</span>
                        </Show>
                      </p>
                    }
                  >
                    <p
                      class={`-mx-1 flex items-center gap-1.5 px-1 py-0.5 text-[0.7rem] ${
                        isSelected(capability)
                          ? "text-b-ink/85"
                          : "text-b-ink/25"
                      } ${limitChanged() ? "bg-amber-500/10" : ""}`}
                      title={undetectedReason()}
                    >
                      <Show
                        when={isSelected(capability)}
                        fallback={<span class="inline-block w-3 text-center">·</span>}
                      >
                        <CheckmarkIcon class="size-3 shrink-0 text-green-400/80" />
                      </Show>
                      <span
                        class={isSelected(capability) ? "" : "line-through decoration-b-ink/15"}
                      >
                        {formatRpcCapability(capability)}
                      </span>
                      <Show when={limitLabel(capability)}>
                        <span class={limitChanged() ? "text-amber-300" : "text-b-ink/40"}>
                          · {limitLabel(capability)}
                        </span>
                      </Show>
                      <Show when={manual()}>
                        <span
                          class="border border-b-ink/20 px-1 text-[0.55rem] font-bold uppercase tracking-wider text-b-ink/45"
                          title="Selected by hand; the last probe did not detect it"
                        >
                          manual
                        </span>
                      </Show>
                      <Show
                        when={
                          props.mode === "markers" &&
                          isProbed() &&
                          !isSelected(capability) &&
                          isDetected(capability)
                        }
                      >
                        <span
                          class="border border-green-500/30 px-1 text-[0.55rem] font-bold uppercase tracking-wider text-green-400/70"
                          title="Detected by the last probe but deselected by hand"
                        >
                          detected
                        </span>
                      </Show>
                    </p>
                  </Show>
                );
              }}
            </For>
          </div>
        )}
      </For>
    </div>
  );
}
