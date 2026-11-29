import { createMemo, For, Show, type JSX } from "solid-js";
import RpcTagChip from "../RpcTagChip";
import type {
  ApplicationRpcCheck,
  ApplicationRpcTag,
} from "../../lib/application-data";
import type { RpcChangeImpact } from "../../lib/rpc-policy";

// One sentence on what a capability change does, e.g.
// "Applying removes [archive] from this RPC, leaves [pinned] stale and fails ≥2 tracing on Arbitrum."
export default function ImpactSummary(props: {
  verb: string;
  impact: RpcChangeImpact;
  tagsById: ReadonlyMap<string, ApplicationRpcTag>;
  chain: string;
}) {
  const tagList = (tagIds: readonly string[], stale = false) => (
    <For each={tagIds}>
      {(tagId, index) => (
        <>
          <Show when={index() > 0}>{index() === tagIds.length - 1 ? " and " : ", "}</Show>
          <Show when={props.tagsById.get(tagId)}>
            {(tag) => <RpcTagChip tag={tag()} invalid={stale} />}
          </Show>
        </>
      )}
    </For>
  );

  const requirementText = (check: ApplicationRpcCheck) =>
    check.requirements
      .map(
        (requirement) =>
          `≥${requirement.minCount} ${props.tagsById.get(requirement.tagId)?.name ?? "unknown tag"}`,
      )
      .join(" + ");

  const clauses = createMemo((): JSX.Element[] => {
    const impact = props.impact;
    const result: JSX.Element[] = [];
    if (impact.removedTagIds.length > 0)
      result.push(<>removes {tagList(impact.removedTagIds)} from this RPC</>);
    if (impact.addedTagIds.length > 0)
      result.push(<>adds {tagList(impact.addedTagIds)}</>);
    if (impact.staleTagIds.length > 0)
      result.push(<>leaves {tagList(impact.staleTagIds, true)} stale</>);
    for (const failure of impact.newlyFailing)
      result.push(
        <>
          fails{" "}
          <span
            class={`font-bold ${failure.check.severity === "Red" ? "text-red-400" : "text-amber-300"}`}
          >
            {requirementText(failure.check)}
          </span>{" "}
          on {props.chain}
        </>,
      );
    for (const check of impact.newlyPassing)
      result.push(
        <>
          fixes <span class="font-bold text-green-400">{requirementText(check)}</span>
        </>,
      );
    return result;
  });

  return (
    <Show
      when={clauses().length > 0}
      fallback={<>{props.verb} does not change any tags or checks.</>}
    >
      <span class="inline-flex flex-wrap items-center gap-x-1.5 gap-y-1">
        {props.verb}{" "}
        <For each={clauses()}>
          {(clause, index) => (
            <>
              <Show when={index() > 0}>
                {index() === clauses().length - 1 ? " and " : ", "}
              </Show>
              {clause}
            </>
          )}
        </For>
        .
      </span>
    </Show>
  );
}
