import {
  createEffect,
  createSignal,
  onCleanup,
  Show,
  type JSX,
} from "solid-js";
import { Portal } from "solid-js/web";
import { useEscapeKey } from "../lib/useEscapeKey";

type PopoverProps = {
  open: boolean;
  onClose: () => void;
  // The element the panel is placed against; clicks on it do not count as outside clicks.
  anchor: HTMLElement | undefined;
  align?: "left" | "right";
  class?: string;
  children: JSX.Element;
};

// A floating panel rendered in a portal, so scroll containers and table rows do not clip it.
export default function Popover(props: PopoverProps) {
  let panel: HTMLDivElement | undefined;
  const [position, setPosition] = createSignal<{ top: number; left: number } | null>(
    null,
  );

  const place = () => {
    const anchor = props.anchor;
    if (!anchor || !panel) return;
    const rect = anchor.getBoundingClientRect();
    const width = panel.offsetWidth;
    const height = panel.offsetHeight;
    const gap = 6;
    const below = rect.bottom + gap;
    const top =
      below + height > window.innerHeight - 8 && rect.top - gap - height > 8
        ? rect.top - gap - height
        : below;
    const preferred = props.align === "right" ? rect.right - width : rect.left;
    const left = Math.min(Math.max(8, preferred), window.innerWidth - width - 8);
    setPosition({ top, left });
  };

  createEffect(() => {
    if (!props.open) {
      setPosition(null);
      return;
    }
    queueMicrotask(place);

    const handlePointerDown = (event: MouseEvent) => {
      const target = event.target as Node;
      if (panel?.contains(target) || props.anchor?.contains(target)) return;
      props.onClose();
    };
    document.addEventListener("mousedown", handlePointerDown);
    window.addEventListener("scroll", place, true);
    window.addEventListener("resize", place);
    onCleanup(() => {
      document.removeEventListener("mousedown", handlePointerDown);
      window.removeEventListener("scroll", place, true);
      window.removeEventListener("resize", place);
    });
  });

  useEscapeKey(() => props.open, props.onClose);

  return (
    <Show when={props.open}>
      <Portal>
        <div
          ref={panel}
          class={`fixed z-40 border border-b-border bg-b-field shadow-[0_25px_50px_rgba(0,0,0,0.6)] ${props.class ?? ""}`}
          style={{
            top: `${position()?.top ?? 0}px`,
            left: `${position()?.left ?? 0}px`,
            visibility: position() ? "visible" : "hidden",
          }}
        >
          {props.children}
        </div>
      </Portal>
    </Show>
  );
}
