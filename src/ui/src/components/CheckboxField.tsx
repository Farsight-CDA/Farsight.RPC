import { Show } from "solid-js";
import CheckmarkIcon from "./icons/CheckmarkIcon";

type CheckboxFieldProps = {
  label: string;
  hint: string;
  checked: boolean;
  onChange: (checked: boolean) => void;
  disabled?: boolean;
};

export default function CheckboxField(props: CheckboxFieldProps) {
  return (
    <label
      class={`flex cursor-pointer items-start gap-3 ${
        props.disabled ? "pointer-events-none opacity-50" : ""
      }`}
    >
      <input
        type="checkbox"
        class="peer sr-only"
        checked={props.checked}
        onChange={(e) => props.onChange(e.currentTarget.checked)}
        disabled={props.disabled}
      />
      <span
        class={`flex size-4 shrink-0 items-center justify-center border transition-colors peer-focus-visible:ring-2 peer-focus-visible:ring-b-accent/40 ${
          props.checked
            ? "border-b-accent bg-b-accent/30 text-b-ink"
            : "border-b-border"
        }`}
      >
        <Show when={props.checked}>
          <CheckmarkIcon class="size-3" />
        </Show>
      </span>
      <span class="flex flex-col gap-1">
        <span class="text-xs font-bold uppercase leading-4 tracking-widest text-b-ink/70">
          {props.label}
        </span>
        <span class="text-xs font-semibold uppercase tracking-wider text-b-ink/40">
          {props.hint}
        </span>
      </span>
    </label>
  );
}
