export type Control = "bell" | "backspace" | "tab" | "linefeed" | "return";

// What the parser hands to the screen. A parameter the sequence left out is OMITTED.
export type Action =
  | { readonly kind: "print"; readonly ch: string }
  | { readonly kind: "control"; readonly control: Control }
  | { readonly kind: "escape"; readonly final: string }
  | { readonly kind: "csi"; readonly final: string; readonly params: ReadonlyArray<number>; readonly isPrivate: boolean }
  | { readonly kind: "malformed"; readonly offset: number; readonly text: string; readonly reason: string };

export const OMITTED = -1;
const ESC = 0x1b;
const MAX_PARAMS = 8;
const MAX_VALUE = 9999;

interface CsiState {
  readonly kind: "csi";
  readonly start: number;
  readonly raw: string;
  readonly params: ReadonlyArray<number>;
  readonly current: number;
  readonly isPrivate: boolean;
}

interface IgnoreState {
  readonly kind: "ignore";
  readonly start: number;
  readonly raw: string;
  readonly reason: string;
}

type State =
  | { readonly kind: "ground" }
  | { readonly kind: "escape"; readonly start: number }
  | CsiState
  | IgnoreState;

const GROUND: State = { kind: "ground" };

function controlFor(code: number): Control | undefined {
  switch (code) {
    case 0x07:
      return "bell";
    case 0x08:
      return "backspace";
    case 0x09:
      return "tab";
    case 0x0a:
    case 0x0b:
    case 0x0c:
      return "linefeed";
    case 0x0d:
      return "return";
    default:
      return undefined;
  }
}

function visible(ch: string, code: number): string {
  if (code === ESC) {
    return "ESC";
  }
  return code < 0x20 || code === 0x7f ? `0x${code.toString(16).padStart(2, "0")}` : ch;
}

// A state machine over code points. It keeps its state between calls of feed, so a sequence
// may be split across chunks anywhere.
export class Parser {
  private readonly emit: (action: Action) => void;
  private state: State = GROUND;
  private offset = 0;

  constructor(emit: (action: Action) => void) {
    this.emit = emit;
  }

  feed(text: string): void {
    for (const ch of text) {
      this.state = this.step(this.state, ch, ch.codePointAt(0) ?? 0);
      this.offset += 1;
    }
  }

  // Ends the input: a sequence still open is reported.
  finish(): void {
    const state = this.state;
    if (state.kind !== "ground") {
      const raw = state.kind === "escape" ? "" : state.raw;
      this.malformed(state.start, `ESC${raw}`, "the input ends inside the sequence");
      this.state = GROUND;
    }
  }

  private malformed(offset: number, text: string, reason: string): void {
    this.emit({ kind: "malformed", offset, text, reason });
  }

  private step(state: State, ch: string, code: number): State {
    switch (state.kind) {
      case "ground":
        return this.ground(ch, code);
      case "escape":
        return this.escape(state.start, ch, code);
      case "csi":
        return this.csi(state, ch, code);
      case "ignore":
        return this.ignore(state, ch, code);
      default: {
        const unreachable: never = state;
        return unreachable;
      }
    }
  }

  private ground(ch: string, code: number): State {
    if (code === ESC) {
      return { kind: "escape", start: this.offset };
    }
    if (code >= 0x20 && code !== 0x7f) {
      this.emit({ kind: "print", ch });
      return GROUND;
    }
    const control = controlFor(code);
    if (control === undefined) {
      this.malformed(this.offset, visible(ch, code), "unsupported control character");
    } else {
      this.emit({ kind: "control", control });
    }
    return GROUND;
  }

  // After a broken sequence, a control character or printable non-ASCII character that
  // interrupted it is processed afresh; anything else belonged to the sequence and is dropped.
  private resume(ch: string, code: number): State {
    return code < 0x20 || code > 0x7e ? this.ground(ch, code) : GROUND;
  }

  private escape(start: number, ch: string, code: number): State {
    if (ch === "[") {
      return { kind: "csi", start, raw: "[", params: [], current: OMITTED, isPrivate: false };
    }
    if (ch === "7" || ch === "8" || ch === "M") {
      this.emit({ kind: "escape", final: ch });
      return GROUND;
    }
    this.malformed(start, `ESC ${visible(ch, code)}`, "unknown escape sequence");
    return this.resume(ch, code);
  }

  private csi(state: CsiState, ch: string, code: number): State {
    const raw = state.raw + ch;
    if (ch >= "0" && ch <= "9") {
      const before = state.current === OMITTED ? 0 : state.current;
      return { ...state, raw, current: Math.min(MAX_VALUE, before * 10 + (code - 0x30)) };
    }
    if (ch === ";") {
      if (state.params.length + 1 === MAX_PARAMS) {
        return { kind: "ignore", start: state.start, raw, reason: `more than ${MAX_PARAMS} parameters` };
      }
      return { ...state, raw, params: [...state.params, state.current], current: OMITTED };
    }
    if (ch === "?" && state.raw === "[") {
      return { ...state, raw, isPrivate: true };
    }
    if (code >= 0x40 && code <= 0x7e) {
      const bare = state.params.length === 0 && state.current === OMITTED;
      const params = bare ? [] : [...state.params, state.current];
      this.emit({ kind: "csi", final: ch, params, isPrivate: state.isPrivate });
      return GROUND;
    }
    if (code >= 0x20 && code <= 0x3f) {
      return { kind: "ignore", start: state.start, raw, reason: `unexpected "${ch}"` };
    }
    this.malformed(state.start, `ESC${state.raw}`, `interrupted by ${visible(ch, code)}`);
    return this.resume(ch, code);
  }

  // Skips the rest of a sequence already known to be bad, up to its final character.
  private ignore(state: IgnoreState, ch: string, code: number): State {
    if (code >= 0x40 && code <= 0x7e) {
      this.malformed(state.start, `ESC${state.raw}${ch}`, state.reason);
      return GROUND;
    }
    if (code < 0x20 || code > 0x7e) {
      this.malformed(state.start, `ESC${state.raw}`, `${state.reason}, then interrupted by ${visible(ch, code)}`);
      return this.resume(ch, code);
    }
    return { ...state, raw: state.raw + ch };
  }
}
