// excludes: a promise dropped without a word
export {};
const log: string[] = []; const save = async () => { log.push("begin"); await null; log.push("saved"); }; save(); log.push("after"); setTimeout(() => console.log(log.join()), 0);
// > begin,after,saved
