import { Show } from "solid-js";
import type { ApplicationRpcTag } from "../lib/application-data";
import TagIcon from "./icons/TagIcon";
import WarningIcon from "./icons/WarningIcon";

export function rpcTagStyle(tag: ApplicationRpcTag, invalid = false): string {
  if (invalid) return "border-dashed border-amber-500/40 bg-amber-500/10 text-amber-300";
  return tag.type === "Manual"
    ? "border-b-accent/30 bg-b-accent/10 text-b-accent"
    : "border-b-ink/20 bg-b-ink/5 text-b-ink/80";
}

export default function RpcTagChip(props: {
  tag: ApplicationRpcTag;
  invalid?: boolean;
  title?: string;
}) {
  return (
    <span
      class={`inline-flex items-center gap-1 border px-2 py-0.5 text-[0.65rem] font-bold uppercase tracking-wider ${rpcTagStyle(
        props.tag,
        props.invalid,
      )}`}
      title={props.title ?? props.tag.description}
    >
      <Show when={props.invalid} fallback={<TagIcon class="size-3" />}>
        <WarningIcon class="size-3" />
      </Show>
      {props.tag.name}
    </span>
  );
}
