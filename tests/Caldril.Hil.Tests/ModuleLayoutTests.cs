using Caldril.Diagnostics;
using Caldril.Modules;
using Caldril.TypeScript.Frontend;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-011(3), VM-LOAD-016(1)
    [Fact]
    public async Task ImportedClassUsesItsPublishedViewInAnArray()
    {
        await CheckLayouts("""
            export interface Measure { readonly unit: string; value: number; }
            export class Length implements Measure {
                readonly unit = "m";
                constructor(public value: number) {}
            }
            export function change(items: Measure[]): void {
                for (const item of items) item.value += 1;
            }
            """, """
            import { Length, change } from 'Parts/lib';
            const a = new Length(2);
            change([a, { unit: "ft", value: 1 }]);
            console.log(a.unit, a.value);
            """, "m 3\n");
    }

    // spec: CMP-HIL-007(1,5), TS-LINK-001(5), TS-LINK-007(3)
    [Fact]
    public async Task PublishedClassKeepsItsObjectAcrossLinkedFiles()
    {
        await CheckLayouts("""
            export class Box {
                #n: number = 1;
                x: number = 0;
                bump(v: number): number { this.#n += v; return this.#n; }
            }
            export function pass(b: Box): Box { return b; }
            export const one = new Box();
            """, """
            import { Box, pass, one } from 'Parts/lib';
            const b = new Box();
            const p = pass(b);
            p.x = 9;
            console.log(p === b, b.x, b.bump(5), p.bump(1), one === pass(one));
            """, "true 9 6 7 true\n");
    }

    // spec: TS-LINK-001(5), TS-CLASS-005(1)
    [Fact]
    public async Task PublishedAccessorsAndStaticStateShareSlots()
    {
        await CheckLayouts("""
            export class Box {
                static step = 2;
                static twice(n: number) { return n * 2; }
                constructor(private n: number) {}
                get value(): number { return this.n; }
                set value(v: number) { this.n = v; }
            }
            export function add(b: Box) { b.value += Box.step; return b; }
            """, """
            import { Box, add } from 'Parts/lib';
            const b = new Box(5);
            b.value = Box.twice(b.value);
            console.log(add(b) === b, b.value, Box.step);
            """, "true 12 2\n");
    }

    // spec: TS-LINK-007(3), TS-CLASS-015(2)
    [Fact]
    public async Task PublishedPlainClassHasOnlyTheDeclaredFieldsAndFlags()
    {
        await CheckLayouts("""
            export class Plain {
                private n: number = 1;
                x: number = 0;
                bump(v: number): number { return this.n += v; }
            }
            """, """
            import { Plain } from 'Parts/lib';
            const b = new Plain();
            b.x = 10;
            console.log(b.x, b.bump(2));
            """, "10 3\n");
    }

    // spec: TS-LINK-001(5), VM-VER-017(3)
    [Fact]
    public async Task PublishedOverrideUsesTheBaseSlotInBothModules()
    {
        await CheckLayouts("""
            export class Base {
                constructor(public n: number) {}
                text(): number { return this.n; }
            }
            export class Derived extends Base {
                extra = 5;
                override text(): number { return super.text() + this.extra; }
            }
            export function through(b: Base): number { return b.text(); }
            """, """
            import { Derived, Base, through } from 'Parts/lib';
            const d = new Derived(7);
            function f(n: Base) { return n.text(); }
            console.log(f(d), d.n, d.extra, d.text(), through(d));
            """, "12 7 5 12 12\n");
    }

    // spec: TS-LINK-007(3), CMP-OWNERSHIP-001(2)
    [Fact]
    public async Task PublishedInferredResultKeepsItsPrivateInstance()
    {
        await CheckLayouts("""
            class Item { x = 4; }
            const held = new Item();
            export function item() { return held; }
            """, """
            import { item } from 'Parts/lib';
            const x = item();
            x.x = 5;
            console.log(item() === x, item().x);
            """, "true 5\n");
    }

    // spec: CMP-HIL-005(2,6,7), CMP-HIL-006(1)
    [Theory]
    [InlineData("function edit(a: number[]) { a[0] += 2; }", "An indexed read that assumes the position exists")]
    [InlineData("function edit(a: number[]) { a[1] = 9; }", "An array operation that can leave a hole")]
    [InlineData("function read(a: { x: number }[]) { return a[1].x; }", "An indexed read that assumes the position exists")]
    [InlineData("function read(d: Record<string, number>) { const other = d; other[\"x\"] = 3; return d[\"x\"]; }", "A lookup that assumes the key exists")]
    public void UnprovedCollectionAccessIsRefused(string source, string reason)
    {
        OutOfProfile(4, source, reason);
        ImageOf(AtLevel(3, source));
    }

    // spec: CMP-HIL-005(6), CMP-HIL-011(3)
    [Fact]
    public async Task PublishedArrayUsesTheDeclaredStorageOnBothSides()
    {
        await CheckLayouts("""
            export function pass(a: number[]): number[] { if (a.length > 0) a[0] += 2; return a; }
            export const values = [1, 2];
            """, """
            import { pass, values } from 'Parts/lib';
            const a = pass(values);
            if (a.length > 1) a[1] = 9;
            console.log(a === values, values.at(0), values.at(1));
            """, "true 3 9\n");
    }

    // spec: CMP-HIL-007(1), TS-LINK-007(3)
    [Fact]
    public async Task PublishedOptionalRecordStillDistinguishesAbsence()
    {
        await CheckLayouts("""
            export interface Data { n?: number | undefined; }
            export function has(d: Data): boolean { return "n" in d; }
            """, """
            import { has, Data } from 'Parts/lib';
            const a: Data = {};
            const b: Data = { n: undefined };
            console.log(has(a), has(b));
            """, "false true\n");
    }

    // spec: TS-LINK-007(3), TS-MODULE-014(10)
    [Fact]
    public async Task PublishedReExportKeepsLiveBindingsAndFunctionIdentity()
    {
        await CheckLayouts("""
            export let n = 3;
            export function inc() { return ++n; }
            """, """
            import { n, inc } from 'Parts/index';
            const again = inc;
            console.log(n, again === inc, again(), n);
            """, "3 true 4 4\n", reExport: "export { n, inc } from './lib';");
    }

    // spec: CMP-HIL-006(1)
    [Fact]
    public async Task PublishedAssignmentFlagIsSharedAcrossTheBoundary()
    {
        await CheckLayouts("""
            export class Box {
                n!: number;
                k: number = 3;
                set(v: number) { this.n = v; }
            }
            export function read(b: Box) { return b.n; }
            """, """
            import { Box, read } from 'Parts/lib';
            const b = new Box();
            b.n = 5;
            console.log(read(b), b.k);
            b.set(7);
            console.log(b.n);
            """, "5 3\n7\n",
            libraryRefusal: "Reading a binding or field before it is known to be initialized is not in Caldril at level 4");
    }

    // spec: TS-LINK-007(3), CMP-HIL-013(1)
    [Fact]
    public async Task PublishedCallbackKeepsItsCapturedState()
    {
        await CheckLayouts("""
            export class Box { n = 0; }
            export function call(f: (b: Box) => number, b: Box): number { return f(b); }
            export function same(f: (b: Box) => number): (b: Box) => number { return f; }
            """, """
            import { Box, call, same } from 'Parts/lib';
            let step = 2;
            const f = (b: Box) => b.n += step;
            const b = new Box();
            console.log(same(f) === f, call(f, b));
            step = 3;
            console.log(call(same(f), b), b.n);
            """, "true 2\n5 5\n");
    }

    // spec: CMP-HIL-008(2), TS-LINK-007(3)
    [Fact]
    public async Task PublishedRecursiveFieldUsesTheOriginalClass()
    {
        await CheckLayouts("""
            export class Tree { child: Tree | undefined; constructor(public value: number) {} }
            export function first(x: Tree): Tree { return x.child ?? x; }
            """, """
            import { Tree, first } from 'Parts/lib';
            const x = new Tree(1);
            console.log(first(x) === x);
            const y = new Tree(2);
            x.child = y;
            console.log(first(x) === y);
            """, "true\ntrue\n");
    }

    // spec: CMP-HIL-007(5), TS-LINK-007(3)
    [Fact]
    public async Task PublishedCapturedCounter()
    {
        await CheckLayouts("""
            export function counter(n: number): () => number { return () => ++n; }
            """, """
            import { counter } from 'Parts/lib'; const c = counter(4); const d = c; console.log(c === d, d(), c());
            """, "true 5 6\n");
    }

    // spec: CMP-HIL-007(5), TS-LINK-007(3)
    [Fact]
    public async Task PublishedGeneratorFrames()
    {
        await CheckLayouts("""
            export function* series(start: number) { let n = start + 1; yield n; n += 4; yield n; }
            """, """
            import { series } from 'Parts/lib'; for (const x of series(2)) console.log(x);
            """, "3\n7\n");
    }

    // spec: CMP-HIL-007(5), TS-LINK-007(3)
    [Fact]
    public async Task PublishedMapAndTask()
    {
        await CheckLayouts("""
            export async function later(x: number) { return x + 3; }
            export const counts: Map<string, number> = new Map([["a", 1]]);
            export function read() { return counts.get("a"); }
            """, """
            import { later, counts, read } from 'Parts/lib'; counts.set("a", 7); console.log(await later(2), read());
            """, "5 7\n");
    }

    // spec: CMP-HIL-007(5), TS-LINK-007(3)
    [Fact]
    public async Task PublishedInheritedHandles()
    {
        await CheckLayouts("""
            /** @library sample */
            export interface Reader { read(...by: number[]): number; }
            /** @library sample */
            export interface View extends Reader { readonly title: string; }
            export function pass(v: View): View { return v; }
            """, """
            import { View, pass } from 'Parts/lib'; function through(v: View): View { return pass(v); } console.log(3);
            """, "3\n");
    }

    // spec: CMP-HIL-007(5), TS-LINK-007(3)
    [Fact]
    public async Task PublishedProvider()
    {
        await CheckLayouts("""
            export interface Part { size: number; }
            export const Parts: Provision<Part> = Symbol("parts");
            export class Plate implements Part { size: number = 4; }
            provide(Parts, Plate);
            """, """
            import { Plate, Parts } from 'Parts/lib';
            const all = providers(Parts);
            const key = all.at(0).key();
            const copy = ProviderKey.fromText(key.moduleName(), key.digest(), key.typeName());
            console.log(new Plate().size, all.count(), all.at(0).create().size, all.get(copy).create().size);
            """, "4 1 4 4\n");
    }

    // spec: CMP-HIL-007(5), TS-LINK-007(3)
    [Fact]
    public async Task PublishedGeneric()
    {
        await CheckLayouts("""
            export class Box<T> { constructor(public value: T) {} get(): T { return this.value; } set(v: T) { this.value = v; } }
            export function id<T>(v: T): T { return v; }
            """, """
            import { Box, id } from 'Parts/lib';
            const b = new Box<number>(4); const a = id(b); a.set(8); console.log(a === b, b.get(), id("ok"));
            """, "true 8 ok\n");
    }

    // spec: TS-CLASS-015(2), TS-LINK-007(3)
    [Fact]
    public async Task PublishedGenericFieldsAllocatePerInstance()
    {
        await CheckLayouts("""
            export class Bucket<T> {
                values: T[] = [];
                count = 0;
                active = false;
            }
            """, """
            import { Bucket } from 'Parts/lib';
            const a = new Bucket<number>();
            const b = new Bucket<number>();
            a.values.push(7);
            console.log(a.values.length, b.values.length, b.count, b.active);
            """, "1 0 0 false\n");
    }

    // spec: TS-CLASS-015(2), CMP-HIL-007(5)
    [Fact]
    public async Task GenericFieldEffectsPrecedeTheConstructor()
    {
        await CheckLayouts("""
            let n = 0;
            function next(): number { return ++n; }
            export class Counter<T> {
                first = next();
                second = this.first + next();
                constructor(public value: T) { this.second += next(); }
            }
            """, """
            import { Counter } from 'Parts/lib';
            const a = new Counter<number>(17);
            const b = new Counter<string>("ok");
            console.log(a.first, a.second, a.value, b.first, b.second, b.value);
            """, "1 6 17 4 15 ok\n");
    }

    // spec: CMP-HIL-014(6). The implicit constructor forwards its inherited arguments.
    [Fact]
    public async Task PublishedGenericImplicitBase()
    {
        await CheckLayouts("""
            class A<T> { constructor(public x: T) {} }
            export class B<T> extends A<T> { b = 3; get(): T { return this.x; } }
            """, """
            import { B } from 'Parts/lib';
            const b = new B<number>(12);
            console.log(b.get(), b.b);
            """, "12 3\n");
    }

    // spec: TS-CLASS-015(2). Collection helpers use the class binder.
    [Fact]
    public async Task PublishedGenericMap()
    {
        await CheckLayouts("""
            export class Store<T> {
                #items = new Map<string, T>();
                add(x: T) { this.#items.set("key", x); }
                size(): number { return this.#items.size; }
            }
            """, """
            import { Store } from 'Parts/lib';
            const a = new Store<string>();
            const b = new Store<string>();
            a.add("first");
            console.log(a.size(), b.size());
            """, "1 0\n");
    }

    // spec: CMP-HIL-007(5), TS-ARRAY-001(8). The helper receives both vectors in order.
    [Fact]
    public async Task PublishedGenericArrayCallbacks()
    {
        await CheckLayouts("""
            export class Box<T> {
                map<U>(xs: T[], f: (v: T) => U): U[] { return xs.map(f); }
                keep(xs: T[], f: (v: T) => boolean): T[] { return xs.filter(f); }
            }
            """, """
            import { Box } from 'Parts/lib';
            const numbers = new Box<number>();
            const strings = new Box<string>();
            console.log(numbers.map([1, 2], x => String(x + 3)).join(","));
            console.log(strings.map(["abc"], s => s.length).join(","));
            console.log(numbers.keep([1, 2, 3], x => x > 1).join(","));
            """, "4,5\n3\n2,3\n");
    }

    // spec: TS-ARRAY-001(8). A callback can observe every visited element.
    [Fact]
    public async Task PublishedGenericArrayVisits()
    {
        await CheckLayouts("""
            export class Box<T> {
                inspect(xs: T[], f: (x: T) => boolean, g: (x: T) => void): boolean {
                    xs.forEach(g);
                    return xs.some(f) && !xs.every(f);
                }
            }
            """, """
            import { Box } from "Parts/lib";
            console.log(new Box<number>().inspect([1, 2], n => n > 1, n => console.log(n)));
            """, "1\n2\ntrue\n");
    }

    // spec: CMP-GENERICS-014. An open table in the producer is not a closed type witness.
    [Fact]
    public async Task PublishedGenericMapOfInstances()
    {
        await CheckLayouts("""
            export class Box<T> { constructor(public value: T) {} }
            export class Store<T> {
                private items = new Map<string, Box<T>>();
                put(name: string, value: T) { this.items.set(name, new Box<T>(value)); }
                get(name: string) { return this.items.get(name); }
            }
            """, """
            import { Store } from "Parts/lib";
            const a = new Store<number>();
            a.put("k", 4);
            console.log(a.get("k")?.value, a.get("none")?.value);
            """, "4 undefined\n");
    }

    // spec: TS-LINK-007(3), CMP-GENERICS-015. Keep both instantiations of the local.
    [Fact]
    public async Task PublishedGenericConstructedLocal()
    {
        await CheckLayouts("""
            export class Pair<T> { constructor(public value: T) {} }
            export class Holder<T> {
                make(v: T): Pair<T> { const pair = new Pair<T>(v); return pair; }
            }
            """, """
            import { Holder } from 'Parts/lib';
            console.log(new Holder<number>().make(5).value, new Holder<string>().make("s").value);
            """, "5 s\n");
    }

    // spec: CMP-GENERICS-015. Even a capture-free arrow needs its parameter's class arguments.
    [Fact]
    public async Task PublishedGenericArrayOfInstances()
    {
        await CheckLayouts("""
            export class Role<T> {
                constructor(readonly name: string) {}
                names(roles: Role<T>[]): string[] { return roles.map(r => r.name); }
            }
            """, """
            import { Role } from 'Parts/lib';
            const a = new Role<number>("a");
            console.log(a.names([a, new Role<number>("b")]).join(","));
            """, "a,b\n");
    }

    // spec: TS-LINK-001(6), CMP-HIL-015(1). Only the consumer reads these names.
    [Fact]
    public async Task LinkedUnionKeys()
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", """
            export type Tag = { kind: "a"; text: string } | { kind: "b"; value: number };
            export function tags(): Tag[] { return [{ kind: "a", text: "ok" }, { kind: "b", value: 4 }]; }
            """)], null, [])));
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import { tags } from "Parts/lib";
            for (const t of tags()) console.log(t.kind, t.kind === "a" ? t.text : t.value);
            """)], "main.ts", [parts])));
        await CheckLinkedOutput(app, "a ok\nb 4\n");
    }

    // spec: CMP-GENERICS-014. Only super bypasses the override.
    [Fact]
    public async Task PublishedGenericOverride()
    {
        await CheckLayouts("""
            export class A<T> { constructor(public x: T) {} get(): T { return this.x; } }
            export function read(a: A<number>): number { return a.get(); }
            """, """
            import { A, read } from 'Parts/lib';
            class B extends A<number> { b = 4; override get() { return this.b + super.get(); } }
            const b = new B(5);
            console.log(b.get(), read(b));
            """, "9 9\n");
    }

    // spec: TS-LINK-007(3). Use the checked interface method at the call.
    [Fact]
    public async Task PublishedGenericInterfaceMethod()
    {
        await CheckLayouts("""
            export interface Guard<T> { can<K extends keyof T>(k: K, v: T[K]): boolean; }
            export function allow<T>(g: Guard<T>): Guard<T> { return g; }
            """, """
            import { allow, Guard } from 'Parts/lib';
            const g: Guard<{ x: string }> = { can(k, v) { return v === "ok"; } };
            console.log(allow(g).can("x", "ok"), allow(g).can("x", "no"));
            """, "true false\n");
    }

    // spec: CMP-HIL-017(3). Cleanup precedes the caller's catch.
    [Fact]
    public async Task PublishedGenericRejection()
    {
        await CheckLayouts("""
            export async function fail<T>(x: T): Promise<T> {
                try { await Promise.resolve(1); throw new Error("no"); }
                finally { console.log("clean"); }
            }
            """, """
            import { fail } from 'Parts/lib';
            try { console.log(await fail("wrong")); }
            catch (e) { console.log(e instanceof Error ? e.message : "bad"); }
            """, "clean\nno\n");
    }

    // spec: CMP-HIL-018(2). Close a suspended iterator exactly once.
    [Fact]
    public async Task PublishedGenericGenerator()
    {
        await CheckLayouts("""
            export function* echo<T>(x: T): Generator<T> {
                try { yield x; yield x; } finally { console.log("close"); }
            }
            """, """
            import { echo } from 'Parts/lib';
            for (const x of echo(4)) { console.log(x); break; }
            """, "4\nclose\n");
    }

    // spec: TS-LINK-007(3). An imported interface can be the only import.
    [Fact]
    public async Task PublishedGenericGuard()
    {
        await CheckLayouts("""
            export interface Guard<T extends { [k: string]: { actions: string; resource: unknown } }> {
                can<K extends keyof T>(action: T[K]["actions"], kind: K, value: T[K]["resource"]): boolean;
            }
            """, """
            import type { Guard } from 'Parts/lib';
            type Blog = {
                article: { actions: "read" | "write"; resource: string };
                comment: { actions: "hide"; resource: number };
            };
            const g: Guard<Blog> = { can(a, k, v) { return a === "read" && k === "article" && v === "ok"; } };
            console.log(g.can("read", "article", "ok"), g.can("hide", "comment", 2));
            """, "true false\n");
    }

    // spec: TS-CLASS-015(2), TS-LINK-007(3). The inner class owns its field type.
    [Fact]
    public async Task PublishedGenericNestedInitializer()
    {
        await CheckLayouts("""
            export class Box<T> { constructor(public x: T) {} }
            export class Holder<T> {
                box = new Box<number>(3);
                get(): number { return this.box.x; }
            }
            """, """
            import { Holder } from 'Parts/lib';
            const a = new Holder<string>();
            const b = new Holder<string>();
            a.box.x = 7;
            console.log(a.get(), b.box.x);
            """, "7 3\n");
    }

    // spec: CMP-HIL-014(6). Throwing out of super skips all derived fields.
    [Fact]
    public async Task PublishedGenericThrowingBase()
    {
        await CheckLayouts("""
            let n = 0;
            function next() { return ++n; }
            class A<T> {
                a = next();
                constructor(public x: T) { this.a += next(); if (n === 2) throw new Error("no"); }
            }
            export class B<T> extends A<T> {
                b = next();
                constructor(x: T) { super(x); this.b += next(); }
            }
            """, """
            import { B } from 'Parts/lib';
            try { new B<number>(0); } catch { console.log("caught"); }
            const b = new B<number>(3);
            console.log(b.a, b.x, b.b);
            """, "caught\n7 3 11\n");
    }

    // spec: CMP-HIL-017(3). Class and method binders survive await.
    [Fact]
    public async Task PublishedGenericAsyncMethod()
    {
        await CheckLayouts("""
            export class Box<T> {
                constructor(private x: T) {}
                async pick<U>(b: U): Promise<U> { await Promise.resolve(0); return b; }
            }
            """, """
            import { Box } from 'Parts/lib';
            const b = new Box<number>(2);
            console.log(await b.pick("abc"));
            """, "abc\n");
    }

    // spec: CMP-HIL-018(2). The worker reads this through the factory's class vector.
    [Fact]
    public async Task PublishedGenericGeneratorMethod()
    {
        await CheckLayouts("""
            export class Box<T> {
                constructor(public x: T) {}
                *values(): Generator<T> { try { yield this.x; yield this.x; } finally { console.log("close"); } }
            }
            """, """
            import { Box } from 'Parts/lib';
            for (const x of new Box<number>(6).values()) { console.log(x); break; }
            """, "6\nclose\n");
    }

    // spec: TS-FUNCTION-009(13). Defaults run in the callee.
    [Fact]
    public async Task PublishedGenericDefault()
    {
        await CheckLayouts("""
            function choose<T>(x: T, n = 2): T { console.log(n); return x; }
            export function use(): number { return choose(7); }
            """, """
            import { use } from 'Parts/lib';
            console.log(use());
            """, "2\n7\n");
    }

    // spec: CMP-HIL-007(5). Capture a number through a separate function binder.
    [Fact]
    public async Task PublishedGenericCapture()
    {
        await CheckLayouts("""
            export function outer<T>(x: T): T {
                function pair<U>(y: U): T { return x; }
                return pair(1);
            }
            """, """
            import { outer } from 'Parts/lib';
            console.log(outer(5));
            """, "5\n");
    }

    // spec: TS-FUNCTION-009(13), TS-LINK-007(3)
    [Fact]
    public async Task PublishedDefaultOptionalAndRest()
    {
        await CheckLayouts("""
            export function add(a = 1, b?: number, ...more: number[]): number {
                return a + (b ?? 0) + more.length;
            }
            """, """
            import { add } from 'Parts/lib';
            console.log(add(), add(undefined, 2), add(2, 7, 1, 3));
            """, "1 3 11\n");
    }

    // spec: TS-LINK-007(3)
    [Fact]
    public async Task PublishedOverloads()
    {
        await CheckLayouts("""
            export function id(x: number): number;
            export function id(x: string): string;
            export function id(x: number | string): number | string { return x; }
            """, """
            import { id } from 'Parts/lib';
            console.log(id(2), id("ok"));
            """, "2 ok\n");
    }

    // spec: CMP-HIL-008(2)
    [Fact]
    public async Task PublishedUnion()
    {
        await CheckLayouts("""
            export function use(v: number | string | undefined) { return v ?? 4; }
            """, """
            import { use } from 'Parts/lib';
            console.log(use(2), use("ok"), use(undefined));
            """, "2 ok 4\n");
    }

    // spec: TS-LINK-007(3)
    [Fact]
    public async Task PublishedExternalReExport()
    {
        await CheckLayouts("""
            import { inc } from 'Base/lib';
            export { inc, n } from 'Base/lib';
            export function twice() { inc(); return inc(); }
            """, """
            import { inc, n, twice } from 'Parts/lib';
            import { inc as original } from 'Base/lib';
            console.log(inc === original, n, twice(), n, inc());
            """, "true 2 4 4 5\n", dependency: "export let n = 2; export function inc() { return ++n; }");
    }

    // spec: TS-CLASS-010(5)
    [Fact]
    public async Task PublishedAbstractDispatch()
    {
        await CheckLayouts("""
            export abstract class Base { abstract read(): number; }
            export class Derived extends Base { read() { return 4; } }
            export function use(b: Base) { return b.read(); }
            """, """
            import { Derived, use } from 'Parts/lib';
            console.log(use(new Derived()));
            """, "4\n");
    }

    // spec: CMP-HIL-017(3)
    [Fact]
    public async Task PublishedSuspendedTask()
    {
        await CheckLayouts("""
            export async function later(x: number) { const v = await Promise.resolve(x); return v + 2; }
            """, """
            import { later } from 'Parts/lib';
            console.log(await later(3));
            """, "5\n");
    }

    // spec: CMP-HIL-005(2,7)
    [Fact]
    public async Task PublishedDictionary()
    {
        await CheckLayouts("""
            export function update(d: { [k: string]: number }) { d["x"] = 3; return d; }
            """, """
            import { update } from 'Parts/lib';
            const d: { [k: string]: number } = { a: 1 };
            const other = update(d);
            other["b"] = 5;
            console.log(d === other, d["x"] ?? -1, d["b"] ?? -1);
            """, "true 3 5\n");
    }

    // spec: CMP-GENERICS-014(4). The parent's arguments can change order and arity.
    [Fact]
    public async Task PublishedGenericBaseProjectsFieldsAndMethods()
    {
        await CheckLayouts("""
            export class A<T, U> {
                constructor(public x: T, public y: U) {}
                first(): T { return this.x; }
                second(): U { return this.y; }
            }
            export class B<V> extends A<string, V> { constructor(y: V) { super("ok", y); } }
            """, """
            import { B } from 'Parts/lib';
            class C extends B<number> {}
            const c = new C(7);
            console.log(c.x, c.y, c.first(), c.second());
            """, "ok 7 ok 7\n");
    }

    // spec: TS-LINK-007(3). Preserve the callback's result promise through argument adaptation.
    [Fact]
    public async Task PublishedGenericAsyncCallback()
    {
        await CheckLayouts("""
            export function run<T>(x: T, cb: (v: T) => Promise<T>): Promise<T> { return cb(x); }
            export async function retry<T>(run: (attempt: number) => Promise<T>): Promise<T> {
                try { return await run(1); } catch { return await run(2); }
            }
            """, """
            import { run, retry } from 'Parts/lib';
            console.log(await run(7, async () => 3));
            console.log(await retry(async (n: number) => {
                if (n === 1) throw new Error("bad");
                return n;
            }));
            """, "3\n2\n");
    }

    // spec: TS-ASSIGN-027(5). A hidden argument follows both the class and method substitutions.
    [Fact]
    public async Task PublishedGenericJoins()
    {
        await CheckLayouts("""
            export class Box<T> {
                constructor(public x: T) {}
                async read(): Promise<T | undefined> { return this.x; }
                async choose<U>(y: U): Promise<T | U> { return y; }
            }
            """, """
            import { Box } from 'Parts/lib';
            const box = new Box<number>(4);
            console.log(await box.read(), await new Box<string>("s").read(), await box.choose("ok"));
            """, "4 s ok\n");
    }

    // spec: CMP-GENERICS-014(2). A call through an abstract parent reaches the importing override.
    [Fact]
    public async Task PublishedGenericAbstractParent()
    {
        await CheckLayouts("""
            export class Box<T> { constructor(public x: T) {} }
            export abstract class A<T> {
                constructor(public box: Box<T>) {}
                abstract get(): T;
                async fetch(): Promise<T> { return this.get(); }
            }
            export class B<T> extends A<T> { get(): T { return this.box.x; } }
            """, """
            import { B, Box } from 'Parts/lib';
            class C extends B<number> { override get() { return super.get() + 1; } }
            const c = new C(new Box(4));
            console.log(c.box.x, await c.fetch());
            """, "4 5\n");
    }

    // spec: TS-ASSIGN-024(60). An empty mapped initializer creates a fresh object per instance.
    [Fact]
    public async Task PublishedGenericMappedField()
    {
        await CheckLayouts("""
            export class Store<T extends object> {
                items: { [K in keyof T]?: T[K][] } = {};
                add<K extends keyof T>(key: K, value: T[K]) { (this.items[key] ??= []).push(value); }
                count<K extends keyof T>(key: K): number { return this.items[key]?.length ?? 0; }
            }
            """, """
            import { Store } from 'Parts/lib';
            const a = new Store<{ x: number }>();
            const b = new Store<{ x: number }>();
            a.add("x", 1);
            a.add("x", 2);
            console.log(a.items === b.items, a.count("x"), b.count("x"));
            """, "false 2 0\n");
    }

    // spec: CMP-HIL-013(2). A generic binding and a nested writer share one cell.
    [Fact]
    public async Task PublishedGenericCell()
    {
        await CheckLayouts("""
            export function outer<T>(x: T, y: T): T {
                function change() { x = y; }
                change();
                return x;
            }
            """, """
            import { outer } from 'Parts/lib';
            console.log(outer(5, 8), outer("a", "b"));
            """, "8 b\n");
    }

    // spec: CMP-HIL-013(2). A returned arrow keeps the object, including later changes.
    [Fact]
    public async Task PublishedGenericReceiver()
    {
        await CheckLayouts("""
            export class Box<T> {
                constructor(public x: T) {}
                read(y: T): (useField: boolean) => T { return useField => useField ? this.x : y; }
                later(): () => Promise<T> { return async () => this.x; }
            }
            """, """
            import { Box } from 'Parts/lib';
            const box = new Box<number>(4);
            const read = box.read(3);
            const later = box.later();
            box.x = 8;
            console.log(read(false), read(true), await later(), await new Box<string>("s").later()());
            """, "3 8 8 s\n");
    }

    // spec: CMP-HIL-018(7). A delegated close unwinds both frames in order.
    [Fact]
    public async Task PublishedGenericDelegation()
    {
        await CheckLayouts("""
            export async function* inner<T>(x: T): AsyncGenerator<T> {
                try { yield* [x, x]; } finally { console.log("inner"); }
            }
            export async function* outer<T>(x: T): AsyncGenerator<T> {
                try { yield* inner(x); } finally { console.log("outer"); }
            }
            """, """
            import { outer } from 'Parts/lib';
            for await (const item of outer(7)) { console.log(item); break; }
            """, "7\ninner\nouter\n");
    }

    // spec: TS-ITERATION-004(14). Requests settle in order and early close runs the finalizer once.
    [Fact]
    public async Task PublishedGenericStream()
    {
        await CheckLayouts("""
            export async function* seq<T>(x: T, y: T): AsyncGenerator<T, T, undefined> {
                try { yield x; await Promise.resolve(0); yield y; return x; }
                finally { console.log("done"); }
            }
            """, """
            import { seq } from 'Parts/lib';
            const a = seq(4, 8);
            const first = a.next();
            const second = a.next();
            console.log((await first).value, (await second).value);
            const last = await a.return(Promise.resolve(9));
            console.log(last.done, last.value);
            """, "4 8\ndone\ntrue 9\n");
    }

    // spec: CMP-HIL-007(4). Debug and inspection share the same generator protocol.
    [Theory]
    [InlineData(2, false, false)]
    [InlineData(3, true, false)]
    [InlineData(4, false, true)]
    public void PublishedGenericGeneratorEntries(int level, bool debug, bool metadata)
    {
        const string text = """
            export async function* choose<T>(a: T): AsyncGenerator<T> { yield a; }
            export async function* other<T>(b: T): AsyncGenerator<T> { yield b; }
            """;
        var input = new TypeScriptProject("Parts", [new("lib.ts", text)], null, []) { RuntimeLibrary = Runtime, Debug = debug };
        var result = TypeScriptCompiler.CompileHil(input, level, HilTests.Library.Value, TestContext.Current.CancellationToken, metadata);
        Assert.True(result.Succeeded);
        Assert.Equal(metadata, result.Library == null);
        Assert.Null(result.Image);
        Assert.Null(result.DebugNames);
        Assert.Equal(metadata, !result.Sources.IsEmpty);
    }

    // spec: CMP-HIL-007(4). Inspection and emission reject every unsupported declaration.
    // A subclass of a typed array is not planned, so it stays an example of a missing form.
    [Theory]
    [InlineData(2, false, false)]
    [InlineData(3, true, false)]
    [InlineData(4, false, true)]
    public void PublishedGapsAreSourceErrors(int level, bool debug, bool metadata)
    {
        const string text = """
            export class Bytes extends Uint8Array { first() { return this.length; } }
            export class Words extends Uint16Array { first() { return this.length; } }
            """;
        var input = new TypeScriptProject("Parts", [new("lib.ts", text)], null, []) { RuntimeLibrary = Runtime, Debug = debug };
        var result = TypeScriptCompiler.CompileHil(input, level, HilTests.Library.Value, TestContext.Current.CancellationToken, metadata);
        Assert.False(result.Succeeded);
        Assert.Null(result.Image);
        Assert.Null(result.DebugNames);
        Assert.Equal(metadata, !result.Sources.IsEmpty);
        Assert.Equal([text.IndexOf("Uint8Array", StringComparison.Ordinal), text.IndexOf("Uint16Array", StringComparison.Ordinal)],
            result.Diagnostics.Items.Select(d => d.Span.Start));
        Assert.All(result.Diagnostics.Items, d =>
        {
            Assert.Equal(DiagnosticRefusal.NotBuiltYet, d.Refusal);
            Assert.Equal(metadata ? "lib.ts" : "Parts/lib.ts", result.SourcePaths[d.Span.Source.Value - 1]);
            Assert.True(d.Span.Length > 0);
            Assert.Contains("extends the library's", d.Message, StringComparison.Ordinal);
        });
    }

    // spec: CMP-HIL-007(4). An exception in the writer must never become a source refusal.
    [Fact]
    public void AcceptedBodyFailureNamesItsStage()
    {
        var input = new TypeScriptProject("App", [new("part.ts", "function id<T>(x: T): T { return x; } id(1);")],
            "part.ts", []) { RuntimeLibrary = Runtime };
        var result = TypeScriptCompiler.CompileHil(input, 2, HilTests.Library.Value, TestContext.Current.CancellationToken,
            beforeWrite: () => throw new NotSupportedException("injected writer failure"));
        Assert.Null(result.Image);
        var diagnostic = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticCode.InternalCompilerError, diagnostic.Code);
        Assert.Contains("module writer", diagnostic.Message, StringComparison.Ordinal);
        Assert.Contains("injected writer failure", diagnostic.Message, StringComparison.Ordinal);
    }

    // spec: CMP-HIL-026(1-4). A typed library and its client both name the actual HIL locals.
    [Fact]
    public void LinkedDebugNamesAndPositionsReferToTheirOwnFiles()
    {
        const string library = """
            export let count: number = 1;
            export function add(by: number): number {
                const total = count + by;
                return total;
            }
            """;
        var built = Project(new TypeScriptProject("Parts", [new("lib.ts", library)], null, []) { Debug = true });
        var parts = LibraryOf(built);
        const string app = "import { add } from 'Parts/lib'; function run(n: number) { return add(n); } console.log(run(2));";
        var client = Project(new TypeScriptProject("App", [new("app.ts", app)], "app.ts", [parts]) { Debug = true });
        var image = ImageOf(client).Image;
        var debug = client.DebugNames!;
        var add = Assert.Single(debug.Functions, fn => fn.Source.Name == "add");
        Assert.Contains(add.Locals, local => local.Name == "by");
        Assert.Contains(add.Locals, local => local.Name == "total");
        Assert.Contains(debug.Files, file => file.Variables.Variables.Any(variable => variable.Name == "count"));
        Assert.Contains(image.Functions[(int)add.FunctionIndex].Body.DebugSpans,
            span => span.Source.Start == library.IndexOf("count +", StringComparison.Ordinal));
        var run = Assert.Single(client.DebugNames!.Functions, fn => fn.Source.Name == "run");
        Assert.Contains(run.Locals, local => local.Name == "n");
        Assert.Contains(image.Functions[(int)run.FunctionIndex].Body.DebugSpans,
            span => span.Source.Start == app.IndexOf("add(n)", StringComparison.Ordinal));
    }

    // spec: TS-NATIVE-018(3), VM-NATIVE-001(1)
    [Fact]
    public async Task PublishedNativeAdapter()
    {
        await CheckLayouts("""
            /** @library sample */
            export interface Reader { read(...by: number[]): number; }
            /** @library sample */
            export interface View extends Reader { readonly title: string; }
            export function use(v: View) { return v.title + v.read(2, 3); }
            /** @library sample */
            export type Counts = ReadonlyMap<string, number>;
            export function count(m: Counts) {
                let n = m.size;
                for (const key of m.keys()) if (m.has(key)) n += m.get(key) ?? 0;
                return n;
            }
            """, """
            import { View, use } from 'Parts/lib';
            function through(v: View) { return use(v); }
            console.log(3);
            """, null);
    }

    // spec: TS-LINK-007(3), VM-VER-017(3)
    [Fact]
    public async Task PublishedImportedBase()
    {
        await CheckLayouts("""
            import { Count } from 'Base/lib';
            export class Triple extends Count {
                mark = 2;
                constructor(n: number) { super(n * 3); }
                override bump(x: number): number { return super.bump(x) + this.mark; }
            }
            """, """
            import { Triple } from 'Parts/lib';
            import { Count } from 'Base/lib';
            const t = new Triple(4);
            function through(base: Count) { return base.bump(2); }
            console.log(through(t), t.n, t.bump(1));
            """, "16 14 17\n", dependency: """
            export class Count {
                constructor(public n: number) {}
                bump(x: number): number { return this.n += x; }
            }
            """);
    }

    // spec: TS-LINK-007(3), TS-ASSIGN-024(10)
    [Fact]
    public async Task PublishedComputedNames()
    {
        await CheckLayouts("""
            export class Box {
                ["value"] = 2;
                ["read"](): number { return this.value; }
            }
            """, """
            import { Box } from 'Parts/lib';
            const x = new Box();
            x.value += 4;
            console.log(x.read());
            """, "6\n");
    }

    // spec: TS-RECORD-004(14), TS-LINK-007(3)
    [Fact]
    public async Task PublishedRecordFactory()
    {
        await CheckLayouts("""
            export interface RecordValue { key: string; n?: number | undefined; }
            export function make(fill: boolean): RecordValue {
                if (fill) return { n: undefined, key: 'x' };
                return { key: 'y' };
            }
            export function pass(r: RecordValue) { r.key += '!'; return r; }
            export function has(r: RecordValue) { return 'n' in r; }
            """, """
            import { make, pass, has } from 'Parts/lib';
            const x = make(true);
            const y = make(false);
            console.log('n' in x, 'n' in y, has(x), has(y), x === pass(x), x.key);
            y.n = 3;
            console.log(has(y), pass(y).n);
            """, "true false true false true x!\ntrue 3\n");
    }

    // spec: TS-LINK-007(3)
    [Fact]
    public async Task PublishedImportedClassAlias()
    {
        await CheckLayouts("""
            import { Value } from 'Base/lib';
            export function add(n: number) { return Value.add(n); }
            """, """
            import { add } from 'Parts/lib';
            console.log(add(4));
            """, "5\n", dependency: """
            export class Operations { static add(n: number): number { return n + 1; } }
            export const Value = Operations;
            """);
    }

    // spec: CMP-HIL-008(4), TS-RECORD-004(14,15)
    [Fact]
    public async Task PublishedAliasesRetainPresenceAndOrder()
    {
        await CheckLayouts("""
            export interface Row { key: string; n?: number | undefined; }
            interface Named { key: string; }
            export function make(): Row {
                const original: Row = { key: 'a' };
                const second: Row = original;
                const named: Named = second;
                named.key += 'b';
                return original;
            }
            export function write(row: Row) { const alias: Named = row; row.n = undefined; alias.key += '!'; return row; }
            export function names(row: Row) { return Object.keys(row).join(','); }
            export function has(row: Row) { return 'n' in row; }
            """, """
            import { make, write, names, has, Row } from 'Parts/lib';
            const x = make();
            console.log(x.key, has(x), 'n' in x, names(x));
            x.key = 'c';
            console.log(write(x) === x, x.key, has(x), 'n' in x, x.n === undefined);
            console.log(names(x), Object.keys(x).join(','));
            x.n = 5;
            console.log(x.n);
            const local: Row = { n: 3, key: 'x' };
            console.log(names(local), has(local), write(local) === local, local.key);
            """, "ab false false key\ntrue c! true true true\nkey,n key,n\n5\nn,key true true x!\n");
    }

    // spec: CMP-HIL-011(2,3), CMP-HIL-005(6)
    [Fact]
    public async Task PublishedUnionProjectsEachPrivateArrayItem()
    {
        await CheckLayouts("""
            export interface Label { text: string; }
            interface Left { kind: 'left'; text: string; }
            interface Right { kind: 'right'; text: string; }
            export function choose(left: boolean): Label {
                const a: Left = { kind: 'left', text: 'a' };
                const b: Right = { kind: 'right', text: 'b' };
                const list: (Left | Right)[] = [a, b];
                const row = list.at(left ? 0 : 1);
                if (row === undefined) throw new Error("missing label");
                row.text += row.kind;
                return row;
            }
            export function change(row: Label) { row.text += '!'; return row; }
            """, """
            import { choose, change } from 'Parts/lib';
            const a = choose(true);
            const b = choose(false);
            console.log(a.text, b.text);
            b.text = 'new';
            console.log(change(b) === b, b.text);
            """, "aleft bright\ntrue new!\n");
    }

    // spec: CMP-HIL-011(3), TS-LINK-007(3)
    [Fact]
    public async Task PublishedClassAsRecordSharesWrites()
    {
        await CheckLayouts("""
            export interface Row { n: number; }
            export class Item { n = 1; }
            export function asRow(item: Item): Row { const r: Row = item; r.n++; return r; }
            export function change(r: Row) { r.n *= 2; return r; }
            """, """
            import { Item, asRow, change } from 'Parts/lib';
            const item = new Item();
            const row = asRow(item);
            console.log(row === item, item.n);
            row.n = 7;
            console.log(change(row) === item, item.n);
            """, "true 2\ntrue 14\n");
    }

    // spec: CMP-HIL-007(5), TS-LINK-007(3)
    [Fact]
    public async Task PublishedOpenControlFlow()
    {
        await CheckLayouts("""
            export function choose<T>(a: T, b: T, yes: boolean): T { if (yes) return a; return b; }
            export function select<T>(a: T, b: T, count: number): T {
                let first = false;
                for (let i = 0; i < count; i++) first = !first;
                try { return choose(a, b, first); } catch (error) { throw error; }
            }
            """, """
            import { select } from 'Parts/lib';
            console.log(select(4, 7, 3), select('a', 'b', 2));
            """, "4 b\n");
    }

    // spec: CMP-HIL-007(5), TS-LINK-007(3)
    [Fact]
    public async Task PublishedFactoryForwardsItsOpenArgument()
    {
        await CheckLayouts("""
            export class Item {
                n = 1;
                step() { this.n++; }
            }
            export function run<T extends Item>(make: () => T, other: T): T {
                const result = attempt(make, other);
                result.step();
                return result;
            }
            function attempt<T extends Item>(make: () => T, other: T): T {
                try { return make(); } catch (error) { return other; }
            }
            """, """
            import { Item, run } from 'Parts/lib';
            const a = new Item();
            const b = new Item();
            function fail(): Item { throw new Error('no item'); }
            console.log(run(() => a, b) === a, a.n, b.n);
            console.log(run(fail, b) === b, a.n, b.n);
            """, "true 2 1\ntrue 2 2\n");
    }

    // spec: CMP-HIL-011(3), VM-LOAD-016(1)
    private static async Task CheckLayouts(string library, string consumer, string? output,
        string? reExport = null, string? dependency = null, Action<ModuleImage>? checkLibrary = null,
        string? libraryRefusal = null)
    {
        var runtime = Runtime;
        TypeScriptLibrary[] dependencies = dependency == null ? [] :
            [LibraryOf(TypeScriptCompiler.CompileProject(new TypeScriptProject("Base", [new("lib.ts", dependency)], null, [])
                { RuntimeLibrary = runtime }))];
        var source = new TypeScriptProject("Parts", [new("lib.ts", library)], null, [.. dependencies]) { RuntimeLibrary = runtime };
        if (reExport != null) source = source with { Files = [.. source.Files, new("index.ts", reExport)] };
        if (libraryRefusal != null)
        {
            var refused = TypeScriptCompiler.CompileProject(source);
            Assert.Null(refused.Library);
            Assert.Contains(refused.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
                d.Message.Contains(libraryRefusal, StringComparison.Ordinal));
        }

        foreach (var level in new[] { 2, libraryRefusal == null ? 4 : 3 })
        {
            var parts = LibraryOf(TypeScriptCompiler.CompileHil(source, level, HilTests.Library.Value, TestContext.Current.CancellationToken));
            var project = new TypeScriptProject("App", [new("main.ts", consumer)], "main.ts", [.. dependencies, parts])
                { RuntimeLibrary = runtime };
            var app = ImageOf(TypeScriptCompiler.CompileHil(project, level, HilTests.Library.Value, TestContext.Current.CancellationToken));
            checkLibrary?.Invoke(app.Image);
            await CheckLinkedOutput(app, output);
        }
    }
}
