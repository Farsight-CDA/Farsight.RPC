import { Match, Switch } from "solid-js";
import type { ApplicationRpcTag } from "../lib/application-data";
import PinIcon from "./icons/PinIcon";
import TagIcon from "./icons/TagIcon";
import WarningIcon from "./icons/WarningIcon";

// Red, amber, yellow and orange are left out: they signal check severity, stale assignments and the accent.
const tagPalette = [
  "border-blue-500/30 bg-blue-500/10 text-blue-400",
  "border-sky-500/30 bg-sky-500/10 text-sky-400",
  "border-cyan-500/30 bg-cyan-500/10 text-cyan-400",
  "border-teal-500/30 bg-teal-500/10 text-teal-400",
  "border-emerald-500/30 bg-emerald-500/10 text-emerald-400",
  "border-lime-500/30 bg-lime-500/10 text-lime-400",
  "border-indigo-500/30 bg-indigo-500/10 text-indigo-400",
  "border-violet-500/30 bg-violet-500/10 text-violet-400",
  "border-purple-500/30 bg-purple-500/10 text-purple-400",
  "border-fuchsia-500/30 bg-fuchsia-500/10 text-fuchsia-400",
  "border-pink-500/30 bg-pink-500/10 text-pink-400",
];

// Derived from the id so the color survives renames and stays the same everywhere.
export function rpcTagStyle(tag: ApplicationRpcTag, invalid = false): string {
  if (invalid) return "border-dashed border-amber-500/40 bg-amber-500/10 text-amber-300";
  let hash = 2166136261;
  for (let i = 0; i < tag.id.length; i++) {
    hash = Math.imul(hash ^ tag.id.charCodeAt(i), 16777619);
  }
  return tagPalette[(hash >>> 0) % tagPalette.length];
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
      <Switch fallback={<TagIcon class="size-3" />}>
        <Match when={props.invalid}>
          <WarningIcon class="size-3" />
        </Match>
        <Match when={props.tag.type === "Manual"}>
          <PinIcon class="size-3" />
        </Match>
      </Switch>
      {props.tag.name}
    </span>
  );
}
