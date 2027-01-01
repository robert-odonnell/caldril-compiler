import { InfiniteTypeError, MismatchError, UnboundVariableError } from "./errors.ts";
import { Parser } from "./syntax.ts";
import type { Expr } from "./syntax.ts";
import { BOOL, INT, Substitution, TypePrinter, fn, list, pair } from "./types.ts";
import type { Type } from "./types.ts";

/** A type with some variables quantified: each use of the name gets its own copy of them. */
interface Scheme {
  readonly quantified: readonly number[];
  readonly type: Type;
}

type Environment = ReadonlyMap<string, Scheme>;

function extend(env: Environment, name: string, scheme: Scheme): Environment {
  const extended = new Map<string, Scheme>(env);
  extended.set(name, scheme);
  return extended;
}

/** Algorithm W: the substitution is kept in one place and grows as unification solves variables. */
export class Inferencer {
  private readonly substitution = new Substitution();
  private readonly builtins: Environment;

  constructor() {
    const empty = new Map<string, Scheme>();
    const scheme = (build: (a: Type, b: Type) => Type): Scheme => {
      return this.generalize(empty, build(this.substitution.fresh(), this.substitution.fresh()));
    };
    const arithmetic = scheme(() => fn(INT, fn(INT, INT)));
    this.builtins = new Map<string, Scheme>([
      ["+", arithmetic],
      ["-", arithmetic],
      ["*", arithmetic],
      ["<", scheme(() => fn(INT, fn(INT, BOOL)))],
      ["=", scheme((a) => fn(a, fn(a, BOOL)))],
      ["not", scheme(() => fn(BOOL, BOOL))],
      ["::", scheme((a) => fn(a, fn(list(a), list(a))))],
      ["head", scheme((a) => fn(list(a), a))],
      ["tail", scheme((a) => fn(list(a), list(a)))],
      ["null", scheme((a) => fn(list(a), BOOL))],
      ["fst", scheme((a, b) => fn(pair(a, b), a))],
      ["snd", scheme((a, b) => fn(pair(a, b), b))],
    ]);
  }

  /** Type variables created so far, by this and every earlier inference. */
  get variableCount(): number {
    return this.substitution.variableCount;
  }

  /** The principal type of a closed expression, with its variables named from 'a. */
  typeOf(source: string): string {
    const type = this.infer(new Parser(source).parse(), this.builtins);
    return new TypePrinter().show(this.substitution.resolve(type));
  }

  private unify(expected: Type, found: Type, context: string): void {
    const failure = this.substitution.unify(expected, found);
    if (failure === undefined) return;
    const printer = new TypePrinter();
    if (failure.kind === "occurs") {
      const variable = printer.show(failure.variable);
      throw new InfiniteTypeError(context, variable, printer.show(this.substitution.resolve(failure.inside)));
    }
    const wanted = printer.show(this.substitution.resolve(expected));
    throw new MismatchError(context, wanted, printer.show(this.substitution.resolve(found)));
  }

  /** Quantifies the variables of the type that the environment does not mention. */
  private generalize(env: Environment, type: Type): Scheme {
    const fixed = new Set<number>();
    for (const scheme of env.values()) {
      for (const id of this.substitution.freeVariables(scheme.type)) {
        if (!scheme.quantified.includes(id)) fixed.add(id);
      }
    }
    return { quantified: Array.from(this.substitution.freeVariables(type)).filter((id) => !fixed.has(id)), type };
  }

  /** A copy of the scheme's type with a fresh variable for each quantified one. */
  private instantiate(scheme: Scheme): Type {
    const fresh = new Map<number, Type>();
    for (const id of scheme.quantified) fresh.set(id, this.substitution.fresh());
    const copy = (type: Type): Type => {
      const head = this.substitution.prune(type);
      if (head.kind === "var") return fresh.get(head.id) ?? head;
      return { kind: "con", name: head.name, args: head.args.map(copy) };
    };
    return copy(scheme.type);
  }

  private infer(expr: Expr, env: Environment): Type {
    switch (expr.kind) {
      case "int":
        return INT;
      case "bool":
        return BOOL;
      case "nil":
        return list(this.substitution.fresh());
      case "var": {
        const scheme = env.get(expr.name);
        if (scheme === undefined) throw new UnboundVariableError(expr.name, expr.column);
        return this.instantiate(scheme);
      }
      case "lambda": {
        // A lambda's parameter is not generalized: every use in the body shares one type.
        const param = this.substitution.fresh();
        return fn(param, this.infer(expr.body, extend(env, expr.param, { quantified: [], type: param })));
      }
      case "apply": {
        const callee = this.infer(expr.fn, env);
        const argument = this.infer(expr.arg, env);
        const result = this.substitution.fresh();
        this.unify(fn(argument, result), callee, "application");
        return result;
      }
      case "let": {
        let value: Type;
        if (expr.recursive) {
          // The name is in scope in its own definition, at one type.
          const self = this.substitution.fresh();
          value = this.infer(expr.value, extend(env, expr.name, { quantified: [], type: self }));
          this.unify(self, value, `recursive definition of ${expr.name}`);
        } else {
          value = this.infer(expr.value, env);
        }
        return this.infer(expr.body, extend(env, expr.name, this.generalize(env, value)));
      }
      case "if": {
        this.unify(BOOL, this.infer(expr.test, env), "condition of if");
        const consequent = this.infer(expr.consequent, env);
        this.unify(consequent, this.infer(expr.alternative, env), "branches of if");
        return consequent;
      }
      case "pair":
        return pair(this.infer(expr.first, env), this.infer(expr.second, env));
      default: {
        const unreachable: never = expr;
        return unreachable;
      }
    }
  }
}
