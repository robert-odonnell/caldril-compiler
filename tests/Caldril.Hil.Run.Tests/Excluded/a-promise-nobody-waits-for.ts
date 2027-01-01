// excludes: a promise nobody waits for
export {};
const log: string[] = []; const save = async () => { await null; log.push("saved"); }; void save(); log.push("after"); setTimeout(() => console.log(log.join()), 0);
// > after,saved
