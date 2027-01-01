interface OptionBase {
  readonly short?: string;
  readonly description?: string;
}

export interface StringOption extends OptionBase {
  readonly type: "string";
  readonly default?: string;
  readonly required?: boolean;
  readonly choices?: readonly string[];
}

export interface NumberOption extends OptionBase {
  readonly type: "number";
  readonly default?: number;
  readonly required?: boolean;
}

export interface BooleanOption extends OptionBase {
  readonly type: "boolean";
  readonly default?: boolean;
}

export interface ListOption extends OptionBase {
  readonly type: "list";
}

export type Option = StringOption | NumberOption | BooleanOption | ListOption;
export type Options = Readonly<Record<string, Option>>;

/** What was given for the options, read by the type that each was declared with. */
export interface Values {
  text(name: string): string | undefined;
  number(name: string): number | undefined;
  flag(name: string): boolean;
  list(name: string): string[];
}

export interface Parsed<V> {
  readonly options: V;
  readonly positionals: string[];
}

export class UsageError extends Error {
  override name = "UsageError";
}

export interface Command<V> {
  readonly name: string;
  readonly summary?: string;
  readonly usage?: string;
  readonly options: Options;
  /** Makes the typed options of the program out of what was given. */
  readonly read: (values: Values) => V;
}

export interface Parser<V> {
  parse(argv: readonly string[]): Parsed<V>;
  help(width?: number): string;
}

const kebab = (name: string) => name.replace(/[A-Z]/g, (letter) => `-${letter.toLowerCase()}`);

function convert(flag: string, option: Option, text: string): string | number | boolean {
  switch (option.type) {
    case "number": {
      const value = Number(text);
      if (text === "" || !Number.isFinite(value)) throw new UsageError(`${flag} needs a number, and got "${text}"`);
      return value;
    }
    case "boolean":
      if (text !== "true" && text !== "false") throw new UsageError(`${flag} is true or false, and got "${text}"`);
      return text === "true";
    case "string":
      if (option.choices && !option.choices.includes(text)) {
        throw new UsageError(`${flag} is one of ${option.choices.join(", ")}, and got "${text}"`);
      }
      return text;
    case "list":
      return text;
  }
}

function wrap(text: string, width: number): string[] {
  const lines: string[] = [];
  let line = "";
  for (const word of text.split(/\s+/)) {
    if (line !== "" && line.length + word.length + 1 > width) {
      lines.push(line);
      line = word;
    } else {
      line = line !== "" ? `${line} ${word}` : word;
    }
  }
  return [...lines, line];
}

type Given = string | number | boolean;

function valuesOf(single: ReadonlyMap<string, Given>, lists: ReadonlyMap<string, string[]>): Values {
  return {
    text: (name) => { const value = single.get(name); return typeof value === "string" ? value : undefined; },
    number: (name) => { const value = single.get(name); return typeof value === "number" ? value : undefined; },
    flag: (name) => single.get(name) === true,
    list: (name) => lists.get(name) ?? [],
  };
}

export function command<V>(definition: Command<V>): Parser<V> {
  const { name, summary, usage = "[options]", options, read } = definition;
  const byFlag = new Map<string, [key: string, option: Option]>();
  for (const [key, option] of Object.entries(options)) {
    byFlag.set(`--${kebab(key)}`, [key, option]);
    if (option.short !== undefined) byFlag.set(`-${option.short}`, [key, option]);
  }

  const lookup = (flag: string): [key: string, option: Option] => {
    const found = byFlag.get(flag);
    if (found) return found;
    const close = [...byFlag.keys()].find((known) => known.startsWith(flag) && known !== flag);
    throw new UsageError(`Unknown option ${flag}${close !== undefined ? `. Did you mean ${close}?` : ""}`);
  };

  return {
    parse(argv) {
      const single = new Map<string, Given>();
      const lists = new Map<string, string[]>();
      const positionals: string[] = [];
      const store = (key: string, option: Option, value: Given) => {
        if (option.type === "list") lists.set(key, [...(lists.get(key) ?? []), String(value)]);
        else single.set(key, value);
      };

      const rest = [...argv];
      let arg: string | undefined;
      while ((arg = rest.shift()) !== undefined) {
        if (arg === "--") {
          positionals.push(...rest.splice(0));
        } else if (arg.startsWith("--")) {
          const at = arg.indexOf("=");
          const flag = at < 0 ? arg : arg.slice(0, at);
          const inline = at < 0 ? undefined : arg.slice(at + 1);
          if (flag.startsWith("--no-") && byFlag.get(`--${flag.slice(5)}`)?.[1].type === "boolean") {
            const [key, option] = lookup(`--${flag.slice(5)}`);
            store(key, option, false);
            continue;
          }
          const [key, option] = lookup(flag);
          if (option.type === "boolean" && inline === undefined) store(key, option, true);
          else {
            const text = inline ?? rest.shift();
            if (text === undefined) throw new UsageError(`${flag} needs a value`);
            store(key, option, convert(flag, option, text));
          }
        } else if (/^-[a-z]/i.test(arg)) {
          const letters = arg.slice(1);
          for (let i = 0; i < letters.length; i++) {
            const flag = `-${letters[i]}`;
            const [key, option] = lookup(flag);
            if (option.type === "boolean") {
              store(key, option, true);
              continue;
            }
            const text = i + 1 < letters.length ? letters.slice(i + 1) : rest.shift();
            if (text === undefined) throw new UsageError(`${flag} needs a value`);
            store(key, option, convert(flag, option, text));
            break;
          }
        } else {
          positionals.push(arg);
        }
      }

      for (const [key, option] of Object.entries(options)) {
        if (single.has(key) || option.type === "list") continue;
        if (option.default !== undefined) single.set(key, option.default);
        else if (option.type !== "boolean" && option.required === true) throw new UsageError(`--${kebab(key)} is required`);
      }
      return { options: read(valuesOf(single, lists)), positionals };
    },

    help(width = 72) {
      const rows = Object.entries(options).map(([key, option]): [string, string] => {
        const value = option.type === "boolean" ? "" : ` <${option.type === "list" ? "value..." : option.type}>`;
        const flags = `${option.short !== undefined ? `-${option.short}, ` : "    "}--${kebab(key)}${value}`;
        const notes = [
          option.type === "string" && option.choices ? `one of: ${option.choices.join(", ")}` : undefined,
          (option.type === "string" || option.type === "number") && option.required === true ? "required" : undefined,
          option.type !== "list" && option.default !== undefined ? `default: ${option.default}` : undefined,
        ].filter((note) => note !== undefined);
        return [flags, [option.description ?? "", notes.length > 0 ? `(${notes.join("; ")})` : ""].filter((part) => part !== "").join(" ")];
      });
      const left = Math.max(...rows.map(([flags]) => flags.length)) + 4;
      const lines = rows.flatMap(([flags, text]) =>
        wrap(text, width - left).map((line, i) => `${(i === 0 ? `  ${flags}` : "").padEnd(left)}${line}`.trimEnd()));
      return [`Usage: ${name} ${usage}`, ...(summary !== undefined ? ["", ...wrap(summary, width)] : []), "", "Options:", ...lines].join("\n");
    },
  };
}
