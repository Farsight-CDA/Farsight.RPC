import type { RpcCheckSeverity } from "../lib/application-data";
import WarningIcon from "./icons/WarningIcon";

export default function CheckSeverityBadge(props: { severity: RpcCheckSeverity }) {
  return (
    <span
      class={`inline-flex w-fit shrink-0 items-center gap-1.5 border px-2 py-1 text-[0.65rem] font-bold uppercase tracking-wider ${
        props.severity === "Red"
          ? "border-red-500/30 bg-red-500/10 text-red-400"
          : "border-amber-500/30 bg-amber-500/10 text-amber-300"
      }`}
    >
      <WarningIcon class="size-3" />
      {props.severity}
    </span>
  );
}
