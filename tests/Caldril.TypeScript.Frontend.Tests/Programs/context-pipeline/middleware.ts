export type MaybePromise<T> = T | Promise<T>;

export class Halt {
  constructor(readonly status: number, readonly reason: string) {}
}

export const halt = (status: number, reason: string): Halt => new Halt(status, reason);

export const isHalt = (value: object): value is Halt => value instanceof Halt;

export type Middleware<In extends object, Adds extends object> = (context: In) => MaybePromise<Adds | Halt>;

export interface Layer<In extends object, Adds extends object> {
  readonly name: string;
  readonly run: Middleware<In, Adds>;
}

export const layer = <In extends object, Adds extends object>(name: string, run: Middleware<In, Adds>): Layer<In, Adds> => ({ name, run });
