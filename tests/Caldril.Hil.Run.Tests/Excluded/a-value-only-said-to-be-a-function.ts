// excludes: a value only said to be a function
export {};
const said: unknown = "no function", run = said as () => void; try { run(); } catch (e) { console.log((e as Error).name); }
// > TypeError
