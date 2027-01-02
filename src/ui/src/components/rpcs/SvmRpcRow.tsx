import RpcAddress from "./RpcAddress";
import RpcProviderName from "./RpcProviderName";
import TrashIcon from "../icons/TrashIcon";
import type { ApplicationRpc, RpcProviderSummary } from "../../lib/application-data";

export const svmRpcRowGrid =
  "grid grid-cols-[16px_minmax(0,1fr)_16px] items-center gap-x-3 gap-y-1 sm:grid-cols-[16px_22%_minmax(0,1fr)_16px]";

type SvmRpcRowProps = {
  rpc: ApplicationRpc;
  providers: readonly RpcProviderSummary[];
  draggable: boolean;
  dragging: boolean;
  onDragStart: (event: DragEvent) => void;
  onDragEnd: () => void;
  onDelete: () => void;
};

// SVM RPCs have no capabilities, probes or tags, so there is nothing to expand or edit.
export default function SvmRpcRow(props: SvmRpcRowProps) {
  const provider = () =>
    props.providers.find((item) => item.id === props.rpc.providerId) ?? null;

  return (
    <div data-rpc-sort-item class={props.dragging ? "opacity-40" : ""}>
      <div
        draggable={props.draggable}
        onDragStart={(event) => props.onDragStart(event)}
        onDragEnd={() => props.onDragEnd()}
        class={`${svmRpcRowGrid} min-h-12 border-b border-b-border/50 px-6 py-2 transition-colors hover:bg-b-stripe/60`}
      >
        <span
          class={`select-none text-sm leading-none max-sm:row-span-2 ${
            props.draggable ? "cursor-grab text-b-ink/25 hover:text-b-ink/60" : "text-b-ink/10"
          }`}
          title={props.draggable ? "Drag to change the priority" : "Clear the filters to reorder"}
        >
          ⠿
        </span>
        <RpcProviderName provider={provider()} />
        <RpcAddress address={props.rpc.address} />
        <button
          type="button"
          onClick={() => props.onDelete()}
          class="text-b-ink/30 transition-colors hover:text-red-400 max-sm:col-start-3 max-sm:row-span-2 max-sm:row-start-1"
          title="Delete RPC"
        >
          <TrashIcon class="size-3.5" />
        </button>
      </div>
    </div>
  );
}
