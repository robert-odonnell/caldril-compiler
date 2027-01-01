import { Parser } from "./parser.ts";
import { evaluate, show, type Expr } from "./ast.ts";

function references(expr: Expr, out: Set<string>): void {
  switch (expr.kind) {
    case "var":
      out.add(expr.name);
      break;
    case "call":
      for (const arg of expr.args) references(arg, out);
      break;
    case "neg":
      references(expr.operand, out);
      break;
    case "bin":
      references(expr.left, out);
      references(expr.right, out);
      break;
  }
}

class Sheet {
  private cells = new Map<string, Expr>();
  set(name: string, formula: string): void {
    this.cells.set(name, new Parser(formula).parse());
  }
  calculate(name: string): number {
    const values = new Map<string, number>();
    const active = new Set<string>();
    const visit = (key: string): number => {
      const cached = values.get(key);
      if (cached !== undefined) return cached;
      const formula = this.cells.get(key);
      if (formula === undefined) throw new Error("missing cell " + key);
      if (active.has(key)) throw new Error("circular reference to " + key);
      active.add(key);
      const deps = new Set<string>();
      references(formula, deps);
      for (const dep of deps) visit(dep);
      const result = evaluate(formula, values);
      active.delete(key);
      values.set(key, result);
      return result;
    };
    return visit(name);
  }
  report(): void {
    for (const [key, formula] of this.cells) {
      try {
        console.log(`${key} = ${show(formula)} -> ${this.calculate(key)}`);
      } catch (error) {
        if (!(error instanceof Error)) throw error;
        console.log(key + " error: " + error.message);
      }
    }
  }
}

const budget = new Sheet();

budget.set("total", "net + tax");
budget.set("net", "max(0, gross - discount)");
budget.set("gross", "units * rate");
budget.set("units", "14");
budget.set("rate", "25");
budget.set("discount", "gross / 10");
budget.set("tax", "net / 5");
budget.report();
budget.set("units", "8");
budget.set("discount", "min(gross, 60)");
budget.report();
budget.set("units", "net");
budget.report();
