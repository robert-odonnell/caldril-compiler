import { print } from "Syntax/ast.ts";
import { Parser } from "Syntax/parser.ts";
import type { Diagnostic, Span } from "Syntax/tokens.ts";
import { Environment, EvaluationError } from "./evaluator.ts";

function underline(source: string, { start, end }: Span, message: string): string {
  return `  ${source}\n  ${" ".repeat(start)}${"^".repeat(Math.max(1, end - start))} ${message}`;
}

function execute(source: string, environment = new Environment({ pi: 3.5, greeting: "hi" })): void {
  console.log(`> ${source}`);
  const { statements, diagnostics } = Parser.parse(source);
  diagnostics.forEach((diagnostic: Diagnostic) => console.log(underline(source, diagnostic, diagnostic.message)));
  for (const statement of statements) {
    try {
      const value = environment.run(statement);
      if (value !== undefined) console.log(`  ${typeof value === "string" ? JSON.stringify(value) : value}`);
    } catch (error) {
      if (!(error instanceof EvaluationError)) throw error;
      console.log(underline(source, error.span, error.message));
    }
  }
}

for (const source of ["1 + 2 * 3 - 4", "2 ^ 3 ^ 2", "-a ^ 2 < b == c", "f(x, 1 + 2) ? (a) : \"b\""]) {
  const first = Parser.parse(source).statements.at(0);
  if (first?.kind === "expression") console.log(`${source}  =>  ${print(first.value)} @${first.start}-${first.end}`);
}

execute("x = 4; y = x * pi; y; x > y ? \"big\" : \"small\"");
execute("area(w, h) = w * h; area(3, 4) + max(1, 9, 5); area(2)");
execute("fact(n) = n < 2 ? 1 : n * fact(n - 1); fact(10); fact(\"a\")");
execute("greeting + \", \" + upper(\"you\"); len(greeting) == 2; greeting * 2");
execute("1 + ; 2 $ + 3; (4; 5 5; 1.2.3; \"open");
execute("nope; nope(1); g(1, z) = z; g(8, 9)");
const shared = new Environment();
execute("total = 1", shared);
execute("total = total + 41; total", shared);
