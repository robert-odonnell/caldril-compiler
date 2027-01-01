// spec: TS-ASYNC-005(24)
const tasks = new Map<string, Promise<number> | null>([["empty", null]]);
console.log(tasks.get("empty") === null, tasks.get("unknown") === undefined);
// > true true

function empty<T>(): { all: (Promise<T> | null | undefined)[] } {
    return { all: [null, undefined] };
}
console.log(empty<number>().all.map(p => p === null).join(), empty<string>().all);
// > true,false [null, undefined]
