import { execute } from "Pipeline/execute.ts";
import { isHalt, type Halt, type Layer, type MaybePromise } from "./middleware.ts";

export type Outcome<R> = { readonly ok: true; readonly value: R } | { readonly ok: false; readonly status: number; readonly reason: string };

export interface Tracer {
  enter(name: string): void;
  leave(name: string, result: "ok" | "halt" | "error"): void;
}

type Merge<C, A> = (context: C, added: A) => C & A;

const silent: Tracer = { enter() {}, leave() {} };

export class Pipeline<Start extends object, Context extends Start> {
  private constructor(private readonly names: readonly string[], private readonly run: (start: Start, tracer: Tracer) => Promise<Context | Halt>) {}

  static start<S extends object>(): Pipeline<S, S> {
    return new Pipeline<S, S>([], async start => start);
  }

  use<Adds extends object>(next: Layer<Context, Adds>, merge: Merge<Context, Adds>): Pipeline<Start, Context & Adds> {
    const { name, run: step } = next;
    return new Pipeline<Start, Context & Adds>([...this.names, name], async (start, tracer) => {
      const context = await this.run(start, tracer);
      if (isHalt(context)) return context;
      tracer.enter(name);
      try {
        const added = await step(context);
        tracer.leave(name, isHalt(added) ? "halt" : "ok");
        return isHalt(added) ? added : merge(context, added);
      } catch (error) {
        tracer.leave(name, "error");
        throw error;
      }
    });
  }

  handle<R>(handler: (context: Context) => MaybePromise<R>, tracer: Tracer = silent): (start: Start) => Promise<Outcome<R>> {
    return async start => {
      try {
        const context = await this.run(start, tracer);
        if (isHalt(context)) return { ok: false, status: context.status, reason: context.reason };
        return { ok: true, value: await execute<Context, R>(context, async c => handler(c)) };
      } catch (error) {
        return { ok: false, status: 500, reason: error instanceof Error ? error.message : String(error) };
      }
    };
  }

  toString(): string {
    return this.names.length === 0 ? "(empty)" : this.names.join(" -> ");
  }
}
