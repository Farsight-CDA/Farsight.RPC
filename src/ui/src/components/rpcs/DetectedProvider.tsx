import { A } from "@solidjs/router";
import { Show } from "solid-js";
import WarningIcon from "../icons/WarningIcon";
import type { RpcProviderSummary } from "../../lib/application-data";

type DetectedProviderProps = {
  provider: RpcProviderSummary | null;
  providersHref: string;
};

// Provider a new RPC resolves to from its URL.
export default function DetectedProvider(props: DetectedProviderProps) {
  return (
    <Show
      when={props.provider}
      fallback={
        <div class="border border-amber-500/40 bg-amber-500/10 px-3 py-2.5 text-xs text-amber-300">
          <p class="flex items-center gap-1.5 font-bold uppercase tracking-wider">
            <WarningIcon class="size-3.5 shrink-0" />
            Public (fallback)
          </p>
          <p class="mt-1 text-[0.65rem] leading-relaxed text-amber-200/80">
            No provider regex matched this URL.{" "}
            <A href={props.providersHref} class="underline hover:text-amber-100">
              Manage provider patterns
            </A>
          </p>
        </div>
      }
    >
      {(provider) => (
        <div class="flex items-center justify-between gap-2 border border-b-border bg-b-paper px-3 py-2 text-sm font-semibold text-b-ink">
          <span class="truncate">{provider().name}</span>
          <span class="shrink-0 text-[0.65rem] font-bold uppercase tracking-wider text-b-ink/40">
            {provider().rateLimit} req/s
          </span>
        </div>
      )}
    </Show>
  );
}
