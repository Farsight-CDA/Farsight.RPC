import { createEffect, createMemo, createSignal, on, Show } from "solid-js";
import Modal from "../Modal";
import LoadingSpinner from "../LoadingSpinner";
import DetectedProvider from "./DetectedProvider";
import { useAuth } from "../../lib/auth";
import {
  useApplicationData,
  type ApplicationRpc,
  type RpcProviderSummary,
} from "../../lib/application-data";
import { apiRequest, errorMessage } from "../../lib/api";
import { isRpcAddress } from "../../lib/rpc-address";
import { resolveProvider } from "../../lib/rpc-policy";

type CreateSvmRpcModalProps = {
  open: boolean;
  onClose: () => void;
  onCreated: () => void;
  chain: string;
  environmentId: string;
  environmentName: string;
  providers: readonly RpcProviderSummary[];
  providersHref: string;
  chainRpcs: readonly ApplicationRpc[];
};

// SVM RPCs are stored as entered: there is no probe that could verify the URL.
export default function CreateSvmRpcModal(props: CreateSvmRpcModalProps) {
  const auth = useAuth();
  const applicationData = useApplicationData();

  const [address, setAddress] = createSignal("");
  const [creating, setCreating] = createSignal(false);
  const [error, setError] = createSignal<string | null>(null);

  createEffect(
    on(
      () => props.open,
      (open) => {
        if (!open) return;
        setAddress("");
        setError(null);
      },
    ),
  );

  const validAddress = () => isRpcAddress(address());
  const detectedProvider = createMemo(() => resolveProvider(address(), props.providers));

  const close = () => {
    if (!creating()) props.onClose();
  };

  const create = async () => {
    const token = auth.token;
    const applicationId = applicationData.applicationId();
    if (!token || !applicationId || !validAddress() || creating()) return;

    setCreating(true);
    setError(null);
    try {
      await apiRequest(token, "POST", `/api/Applications/${applicationId}/Rpcs/Svm`, {
        body: {
          environmentId: props.environmentId,
          chain: props.chain,
          address: address().trim(),
          order: props.chainRpcs.reduce((max, rpc) => Math.max(max, rpc.order + 1), 0),
        },
        fallbackError: "Failed to create RPC",
      });
      await applicationData.refreshRpcs();
      props.onCreated();
    } catch (err) {
      setError(errorMessage(err, "Failed to create RPC"));
    } finally {
      setCreating(false);
    }
  };

  const label = "mb-2 block text-[0.6rem] font-bold uppercase tracking-widest text-b-ink/50";

  return (
    <Modal open={() => props.open} onClose={close} width="max-w-2xl" flush labelledBy="create-svm-rpc-title">
      <div class="border-b border-b-border px-8 py-5">
        <p class="text-[0.65rem] font-bold uppercase tracking-[0.35em] text-b-accent">New RPC</p>
        <h3
          id="create-svm-rpc-title"
          class="mt-1 font-['Anton',sans-serif] text-3xl tracking-wide text-b-ink"
        >
          {props.chain}
          <span class="ml-3 text-sm uppercase tracking-widest text-b-ink/40">
            {props.environmentName}
          </span>
        </h3>
      </div>

      <div class="flex flex-col gap-6 px-8 py-6">
        <div>
          <label for="new-svm-rpc-address" class={label}>
            Address
          </label>
          <input
            id="new-svm-rpc-address"
            type="url"
            value={address()}
            onInput={(event) => {
              setAddress(event.currentTarget.value);
              setError(null);
            }}
            onKeyDown={(event) => {
              if (event.key === "Enter") {
                event.preventDefault();
                void create();
              }
            }}
            readOnly={creating()}
            placeholder="https://rpc.example.com"
            autocomplete="off"
            class="h-10 w-full border border-b-border bg-b-paper px-3 text-sm font-semibold text-b-ink outline-none transition-colors placeholder:text-b-ink/25 hover:border-b-border-hover focus-visible:border-b-accent/50 read-only:text-b-ink/50"
          />
          <p class="mt-2 text-[0.65rem] text-b-ink/35">
            SVM RPCs are not probed. Make sure the URL works before you create it.
          </p>
        </div>

        <div>
          <p class={label}>Detected provider</p>
          <Show
            when={validAddress()}
            fallback={
              <p class="text-[0.7rem] text-b-ink/35">Enter a valid HTTP, HTTPS, WS or WSS URL.</p>
            }
          >
            <DetectedProvider provider={detectedProvider()} providersHref={props.providersHref} />
          </Show>
        </div>

        <Show when={error()}>
          <p class="border border-red-500/40 bg-red-500/10 px-3 py-2 text-[0.65rem] font-bold uppercase leading-snug text-red-400">
            {error()}
          </p>
        </Show>
      </div>

      <div class="flex justify-end gap-3 border-t border-b-border px-8 py-4">
        <button
          type="button"
          onClick={close}
          disabled={creating()}
          class="btn btn-md btn-interactive btn-disabled btn-secondary"
        >
          Cancel
        </button>
        <button
          type="button"
          onClick={() => void create()}
          disabled={creating() || !validAddress()}
          class="btn btn-md btn-interactive btn-disabled btn-primary"
        >
          <Show when={creating()}>
            <LoadingSpinner class="size-3.5 text-b-paper" />
          </Show>
          {creating() ? "Creating…" : "Create RPC"}
        </button>
      </div>
    </Modal>
  );
}
