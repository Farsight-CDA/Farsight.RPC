import { createSignal } from "solid-js";

/** Copies text to the clipboard and exposes a `copied` flag that resets after 2s. */
export function createCopyFeedback() {
  const [copied, setCopied] = createSignal(false);
  let timer: ReturnType<typeof setTimeout> | undefined;

  const reset = () => {
    clearTimeout(timer);
    setCopied(false);
  };

  const copy = (value: string) => {
    void navigator.clipboard.writeText(value);
    clearTimeout(timer);
    setCopied(true);
    timer = setTimeout(() => setCopied(false), 2000);
  };

  return { copied, copy, reset };
}
