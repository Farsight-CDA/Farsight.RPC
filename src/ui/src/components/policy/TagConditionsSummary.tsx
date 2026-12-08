import { For, Show } from "solid-js";
import type {
  RpcTagCondition,
  RpcTagProviderFilterMode,
} from "../../lib/application-data";
import type { RpcProviderSummary } from "../../lib/reference-data";
import { formatRpcCapability } from "../../lib/rpc-capabilities";
import { providerNameFor } from "../../lib/rpc-policy";

// Renders provider filters and capability conditions as a compact formula,
// e.g. "only RouteMesh Eco ∧ Archive ∧ ( State Overrides ∨ Block Overrides )".
export default function TagConditionsSummary(props: {
  providerFilterMode: RpcTagProviderFilterMode;
  providerIds: readonly string[];
  providers: readonly RpcProviderSummary[];
  conditions: readonly RpcTagCondition[];
}) {
  const hasProviderFilter = () =>
    props.providerFilterMode !== "Any" && props.providerIds.length > 0;

  const providerNames = () =>
    props.providerIds.map((id) => providerNameFor(id, props.providers)).join(", ");

  const operator = (text: string) => (
    <span class="px-0.5 text-[0.6rem] font-bold text-b-ink/35">{text}</span>
  );

  return (
    <Show
      when={hasProviderFilter() || props.conditions.length > 0}
      fallback={
        <span class="text-[0.65rem] font-bold uppercase tracking-wider text-b-ink/30">
          any RPC
        </span>
      }
    >
      <span class="inline-flex flex-wrap items-center gap-x-1 gap-y-0.5 text-[0.7rem] text-b-ink/75">
        <Show when={hasProviderFilter()}>
          <span
            class={`inline-flex items-center gap-1 border px-1.5 py-px text-[0.6rem] font-bold uppercase tracking-wider ${
              props.providerFilterMode === "Except"
                ? "border-amber-500/35 bg-amber-500/10 text-amber-300/90"
                : "border-b-accent/35 bg-b-accent/10 text-b-ink"
            }`}
          >
            <span>{props.providerFilterMode === "Only" ? "only" : "except"}</span>
            <span class="normal-case tracking-normal">{providerNames()}</span>
          </span>
        </Show>
        <For each={props.conditions}>
          {(condition, index) => {
            const grouped = () =>
              (props.conditions.length > 1 || hasProviderFilter()) &&
              condition.mode === "AnyOf" &&
              condition.capabilities.length > 1;
            return (
              <>
                <Show when={index() > 0 || hasProviderFilter()}>{operator("∧")}</Show>
                <Show when={grouped()}>{operator("(")}</Show>
                <For each={condition.capabilities}>
                  {(capability, capabilityIndex) => (
                    <>
                      <Show when={capabilityIndex() > 0}>
                        {operator(condition.mode === "AllOf" ? "∧" : "∨")}
                      </Show>
                      <span class="whitespace-nowrap">{formatRpcCapability(capability)}</span>
                    </>
                  )}
                </For>
                <Show when={grouped()}>{operator(")")}</Show>
              </>
            );
          }}
        </For>
      </span>
    </Show>
  );
}
