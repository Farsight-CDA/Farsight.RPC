import { Show, type Accessor, type JSX } from "solid-js";
import { createModalBackdropHandlers } from "../lib/createModalBackdropHandlers";
import { useEscapeKey } from "../lib/useEscapeKey";

const toneBorder = {
  danger: "border-red-500/30",
  warning: "border-amber-500/30",
};

type ModalProps = {
  open: Accessor<boolean>;
  onClose: () => void;
  children: JSX.Element;
  tone?: keyof typeof toneBorder;
  /** Wider, vertically scrollable dialog for long forms. */
  wide?: boolean;
  /** Max-width class replacing the default width, e.g. `max-w-5xl`. Implies a scrollable dialog. */
  width?: string;
  /** Drops the padding so the content can lay out its own header, body and footer bars. */
  flush?: boolean;
  /** Overrides the default `z-50` of the overlay. */
  zClass?: string;
  labelledBy?: string;
  class?: string;
};

export default function Modal(props: ModalProps) {
  useEscapeKey(props.open, props.onClose);
  const backdropHandlers = createModalBackdropHandlers(props.onClose);

  return (
    <Show when={props.open()}>
      <div
        class={`fixed inset-0 ${props.zClass ?? "z-50"} flex items-center justify-center bg-black/80 backdrop-blur-sm px-4 py-8`}
        role="presentation"
        {...backdropHandlers}
      >
        <div
          role="dialog"
          aria-modal="true"
          aria-labelledby={props.labelledBy}
          class={`w-full border ${
            props.tone ? toneBorder[props.tone] : "border-b-border"
          } ${
            props.width
              ? `max-h-[calc(100vh-4rem)] ${props.width} overflow-y-auto`
              : props.wide
                ? "max-h-[calc(100vh-4rem)] max-w-lg overflow-y-auto"
                : "max-w-md"
          } bg-b-field ${props.flush ? "" : "p-8"} shadow-[0_25px_50px_rgba(0,0,0,0.5)] ${props.class ?? ""}`}
          onClick={(e) => e.stopPropagation()}
        >
          {props.children}
        </div>
      </div>
    </Show>
  );
}
