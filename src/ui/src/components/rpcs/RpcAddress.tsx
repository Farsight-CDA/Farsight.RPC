import { createMemo, type ParentProps } from "solid-js";
import CopyIcon from "../icons/CopyIcon";
import { createCopyFeedback } from "../../lib/createCopyFeedback";
import { splitRpcAddress } from "../../lib/rpc-address";

// Endpoint column of the RPC tables.
export default function RpcAddress(props: ParentProps<{ address: string }>) {
  const { copied, copy } = createCopyFeedback();
  const parts = createMemo(() => splitRpcAddress(props.address));

  return (
    <span class="group/endpoint flex min-w-0 items-center gap-2 text-xs">
      <span
        class={`shrink-0 border px-1 text-[0.55rem] font-bold tracking-wider ${
          parts().scheme === "WS"
            ? "border-violet-400/30 text-violet-300/80"
            : "border-b-ink/20 text-b-ink/50"
        }`}
      >
        {parts().scheme}
      </span>
      <span class="truncate" title={props.address}>
        <span class="font-semibold text-b-ink">{parts().host}</span>
        <span class="text-b-ink/30">{parts().rest}</span>
      </span>
      <button
        type="button"
        onClick={() => copy(props.address)}
        class="shrink-0 text-b-ink/40 opacity-0 transition-opacity hover:text-b-ink focus-visible:opacity-100 group-hover/endpoint:opacity-100"
        title={copied() ? "Copied" : "Copy URL"}
      >
        <CopyIcon class={`size-3.5 ${copied() ? "text-b-accent" : ""}`} />
      </button>
      {props.children}
    </span>
  );
}
