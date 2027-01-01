// Names that come from a package nobody could find: each member of them is read in its place all the same.
// @ts-ignore: there is no such package.
import * as ns from "nowhere";
// @ts-ignore: there is no such package.
import { Adapter, State } from "nowhere";
export const found = ns.find(ns.sys.dir(), ns.sys.exists, "x");
export const isOpen = (state: number) => state === State.OPEN || typeof ns.sys.now === "function";
Adapter.prototype.addAll = ns.sys.exists;
Adapter.prototype[ns.key] = function () { return new ns.parts.Wheel(ns.sys.size); };
export const { sent } = Adapter.prototype;
