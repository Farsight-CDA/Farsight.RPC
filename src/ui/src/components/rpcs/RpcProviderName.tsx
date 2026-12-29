import { Show } from "solid-js";
import WarningIcon from "../icons/WarningIcon";
import type { RpcProviderSummary } from "../../lib/application-data";

// Provider column of the RPC tables; null means that no provider regex matched the URL.
export default function RpcProviderName(props: { provider: RpcProviderSummary | null }) {
  const name = () => props.provider?.name ?? "Public";

  return (
    <span
      class={`flex min-w-0 items-center gap-1 text-xs font-semibold ${
        props.provider === null ? "text-amber-300/90" : "text-b-ink/60"
      }`}
      title={
        props.provider === null
          ? "No provider regex matched this URL — falling back to Public"
          : name()
      }
    >
      <Show when={props.provider === null}>
        <WarningIcon class="size-3 shrink-0" />
      </Show>
      <span class="truncate">{name()}</span>
    </span>
  );
}
