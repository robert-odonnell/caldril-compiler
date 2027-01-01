// spec: TS-STATIC-010(6), TS-PATTERN-025(4)
const local: Pick<Math, "abs"> = { abs: n => n + 1 };
const logger: Pick<Console, "log"> = { log: (...xs: unknown[]) => console.log(xs.length) };
console.log(local.abs(-3), Math.abs(-3));
logger.log(1, "b");
class Options {
    static limit = 2;
    static copy() { return { ...this }; }
}
const updated: { limit: number | string } = { ...Options };
updated.limit = "all";
console.log(Options.copy().limit, updated.limit, Options.limit);
// > -2 3
// > 2
// > 2 all 2
export {};
