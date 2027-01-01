import { ActionError, TransientError } from "./graph.ts";
import type { Action, ActionContext, TaskSpec } from "./graph.ts";

// The source tree of a small application. A source file is a list of "use <symbol>" and
// "fn <symbol>" lines; the schema declares records and the spec the symbols the tests call.
export function sourceTree(): Map<string, string> {
  return new Map([
    ["schema.idl", "record user id name\nrecord order id total"],
    ["core.src", "use user_new\nuse order_new\nfn parse\nfn validate"],
    ["util.src", "fn pad\nfn slug"],
    ["app.src", "use parse\nuse validate\nuse slug\nfn main\nfn report"],
    ["tests.spec", "expect main\nexpect report\nexpect validate"],
    ["docs.md", "# Guide\nCall main to start.\nCall report for the totals."],
  ]);
}

// The second word of every line that starts with the keyword.
function directives(text: string, keyword: string): string[] {
  const found: string[] = [];
  for (const line of text.split("\n")) {
    const words = line.trim().split(" ");
    if (words.length >= 2 && words[0] === keyword) {
      found.push(words[1]);
    }
  }
  return found;
}

function symbolsOf(context: ActionContext): Set<string> {
  const symbols = new Set<string>();
  for (const dependency of context.deps) {
    for (const symbol of context.output(dependency).split(" ")) {
      symbols.add(symbol);
    }
  }
  return symbols;
}

// Compiling a unit checks what it uses against its dependencies' symbols and gives its own.
function compile(source: string): Action {
  return async (context) => {
    const text = context.input(source);
    const available = symbolsOf(context);
    for (const symbol of directives(text, "use")) {
      if (!available.has(symbol)) {
        throw new ActionError(`${source} uses '${symbol}', which no dependency defines`);
      }
    }
    return directives(text, "fn").join(" ");
  };
}

// Fails with a transient error on its first attempts, then does the real work.
export function flaky(failures: number, action: Action): Action {
  return async (context) => {
    if (context.attempt <= failures) {
      throw new TransientError(`${context.task} timed out on attempt ${context.attempt}`);
    }
    return await action(context);
  };
}

const codegen: Action = async (context) => {
  const records = directives(context.input("schema.idl"), "record");
  return records.map((record) => `${record}_new`).join(" ");
};

const lint: Action = async (context) => {
  const owner = new Map<string, string>();
  let lines = 0;
  for (const source of ["core.src", "util.src", "app.src"]) {
    const text = context.input(source);
    lines += text.split("\n").length;
    for (const symbol of directives(text, "fn")) {
      const earlier = owner.get(symbol);
      if (earlier !== undefined) {
        throw new ActionError(`'${symbol}' is defined in ${earlier} and in ${source}`);
      }
      owner.set(symbol, source);
    }
  }
  return `${lines} lines, ${owner.size} functions`;
};

const runTests: Action = async (context) => {
  const defined = symbolsOf(context);
  const expected = directives(context.input("tests.spec"), "expect");
  const missing = expected.filter((symbol) => !defined.has(symbol));
  if (missing.length > 0) {
    throw new ActionError(`${missing.length} of ${expected.length} tests failed: no '${missing.join("', '")}'`);
  }
  return `${expected.length} tests passed`;
};

const writeDocs: Action = async (context) => {
  const words = context.input("docs.md").split("\n").flatMap((line) => line.split(" ")).length;
  return `docs of ${words} words and ${symbolsOf(context).size} constructors`;
};

const link: Action = async (context) => `app.bin with ${symbolsOf(context).size} symbols`;

const bundle: Action = async (context) => `release [${context.deps.map((dependency) => context.output(dependency)).join("; ")}]`;

export function buildTasks(): TaskSpec[] {
  return [
    { name: "package", deps: ["link", "docs", "test"], inputs: [], cost: 2, action: bundle },
    { name: "codegen", deps: [], inputs: ["schema.idl"], cost: 3, action: codegen },
    { name: "compile-core", deps: ["codegen"], inputs: ["core.src"], cost: 6, action: compile("core.src") },
    { name: "compile-util", deps: [], inputs: ["util.src"], cost: 4, action: compile("util.src") },
    { name: "compile-app", deps: ["compile-core", "compile-util"], inputs: ["app.src"], cost: 5, action: compile("app.src") },
    { name: "lint", deps: [], inputs: ["core.src", "util.src", "app.src"], cost: 2, action: lint },
    { name: "test", deps: ["compile-app", "compile-core"], inputs: ["tests.spec"], cost: 7, action: flaky(1, runTests) },
    { name: "docs", deps: ["codegen"], inputs: ["docs.md"], cost: 2, action: writeDocs },
    { name: "link", deps: ["compile-core", "compile-util", "compile-app"], inputs: [], cost: 3, action: link },
  ];
}
