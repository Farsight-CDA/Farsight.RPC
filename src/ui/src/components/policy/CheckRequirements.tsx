import { For, Show } from "solid-js";
import RpcTagChip from "../RpcTagChip";
import type {
  ApplicationRpcCheck,
  ApplicationRpcTag,
} from "../../lib/application-data";

// "≥2 [tracing] ≥1 [archive]": what a check requires on every chain.
export default function CheckRequirements(props: {
  check: ApplicationRpcCheck;
  tagsById: ReadonlyMap<string, ApplicationRpcTag>;
}) {
  return (
    <span class="inline-flex flex-wrap items-center gap-x-2 gap-y-1">
      <For each={props.check.requirements}>
        {(requirement) => (
          <span class="inline-flex items-center gap-1.5 text-[0.65rem] font-bold text-b-ink/50">
            ≥{requirement.minCount}
            <Show
              when={props.tagsById.get(requirement.tagId)}
              fallback={<span class="uppercase text-b-ink/40">unknown tag</span>}
            >
              {(tag) => <RpcTagChip tag={tag()} />}
            </Show>
          </span>
        )}
      </For>
    </span>
  );
}
