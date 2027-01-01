// What holding the HIL against its source has found: each of these was wrong once.
declare function f(n: number): number;
declare function part(n: number): { a: number };
declare const handlers: Record<string, (n: number) => number>;
declare function styled(tag: string): (text: string) => string;

export const keyed = (block: { type: string; data: number }) => handlers[block.type](block.data);
export const twice = () => styled("div")("red");
export const inside = (parent: { parts?: { Kind: new () => object } }) => new parent.parts!.Kind();
export function places(o: { a: number }) {
  [part(1).a, o.a = f(2)] = [f(3), f(4)];
  ({ a: part(5).a } = { a: f(6) });
  Object.assign(o, { a: f(7) });
}
export const options = () => runIsolated(() => "x", { onRequest: text => text + "!", grants: [] });
// @ts-ignore: there is no such file, and only the call matters.
export const loaded = () => import("./no-such.json", { with: { type: "json" } });

// A constant kept here, and an interface of the same name that others see.
namespace Shared { export interface Kept { a: number } const Kept = f(8); export const seen = () => Kept; }
export const seen = Shared.seen();
