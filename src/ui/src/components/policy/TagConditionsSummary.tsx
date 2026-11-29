import { For, Show } from "solid-js";
import type { RpcTagCondition } from "../../lib/application-data";
import { formatRpcCapability } from "../../lib/rpc-capabilities";

// Renders conditions as a formula, e.g. "Subscriptions ∧ ( State Overrides ∨ Block Overrides )".
export default function TagConditionsSummary(props: {
  conditions: readonly RpcTagCondition[];
}) {
  const operator = (text: string) => (
    <span class="px-0.5 text-[0.6rem] font-bold text-b-ink/35">{text}</span>
  );

  return (
    <Show
      when={props.conditions.length > 0}
      fallback={
        <span class="text-[0.65rem] font-bold uppercase tracking-wider text-b-ink/30">
          any RPC
        </span>
      }
    >
      <span class="inline-flex flex-wrap items-center gap-x-1 gap-y-0.5 text-[0.7rem] text-b-ink/75">
        <For each={props.conditions}>
          {(condition, index) => {
            const grouped = () =>
              props.conditions.length > 1 &&
              condition.mode === "AnyOf" &&
              condition.capabilities.length > 1;
            return (
              <>
                <Show when={index() > 0}>{operator("∧")}</Show>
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
