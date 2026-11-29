import { For, Show, type JSX } from "solid-js";
import CheckmarkIcon from "./icons/CheckmarkIcon";
import { capabilityGroupsFor, formatRpcCapability } from "../lib/rpc-capabilities";

type CapabilityChecklistProps = {
  selected: readonly string[];
  onChange: (capabilities: string[]) => void;
  disabled?: boolean;
  class?: string;
  // Extra content after a capability's label, e.g. a probe marker.
  annotate?: (capability: string) => JSX.Element;
};

// Capabilities grouped by category, each group with a select-all toggle.
export default function CapabilityChecklist(props: CapabilityChecklistProps) {
  const toggle = (capability: string) =>
    props.onChange(
      props.selected.includes(capability)
        ? props.selected.filter((item) => item !== capability)
        : [...props.selected, capability],
    );

  const toggleGroup = (capabilities: readonly string[]) => {
    const allSelected = capabilities.every((capability) =>
      props.selected.includes(capability),
    );
    props.onChange(
      allSelected
        ? props.selected.filter((capability) => !capabilities.includes(capability))
        : [...new Set([...props.selected, ...capabilities])],
    );
  };

  return (
    <div class={`grid gap-x-10 gap-y-4 ${props.class ?? "grid-cols-2"}`}>
      <For each={capabilityGroupsFor(props.selected)}>
        {(group) => (
          <div>
            <div class="mb-1 flex items-center justify-between gap-3 text-[0.6rem] font-bold uppercase tracking-widest text-b-ink/45">
              {group.name}
              <button
                type="button"
                onClick={() => toggleGroup(group.capabilities)}
                disabled={props.disabled}
                class="text-[0.65rem] font-semibold normal-case tracking-normal text-b-ink/35 transition-colors hover:text-b-accent disabled:pointer-events-none"
              >
                {group.capabilities.every((capability) => props.selected.includes(capability))
                  ? "clear"
                  : "select all"}
              </button>
            </div>
            <For each={group.capabilities}>
              {(capability) => {
                const checked = () => props.selected.includes(capability);
                return (
                  <label
                    class={`flex cursor-pointer items-center gap-2 py-0.5 text-[0.7rem] transition-colors ${
                      checked() ? "text-b-ink" : "text-b-ink/60 hover:text-b-ink"
                    } ${props.disabled ? "pointer-events-none opacity-50" : ""}`}
                  >
                    <input
                      type="checkbox"
                      class="peer sr-only"
                      checked={checked()}
                      onChange={() => toggle(capability)}
                      disabled={props.disabled}
                    />
                    <span
                      class={`flex size-3.5 shrink-0 items-center justify-center border transition-colors peer-focus-visible:ring-2 peer-focus-visible:ring-b-accent/40 ${
                        checked()
                          ? "border-b-accent bg-b-accent/30 text-b-ink"
                          : "border-b-border"
                      }`}
                    >
                      <Show when={checked()}>
                        <CheckmarkIcon class="size-2.5" />
                      </Show>
                    </span>
                    {formatRpcCapability(capability)}
                    {props.annotate?.(capability)}
                  </label>
                );
              }}
            </For>
          </div>
        )}
      </For>
    </div>
  );
}
