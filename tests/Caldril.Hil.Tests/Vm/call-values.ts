// spec: TS-ASYNC-005(24), TS-ASSIGN-024(32), TS-PATTERN-013(9)
type Read = (() => Promise<string>) | (() => string);
const reads: Read[] = [async () => "later", () => "now"];
for (const read of reads) console.log(await read());
let write;
const show = (x: string) => console.log(x);
write = show;
write("stored");
function row(data?: { n: number }) { return { id: 1, ...(data && { n: data.n }) }; }
console.log(row().n, row({ n: 2 }).n);
// > later
// > now
// > stored
// > undefined 2
export {};
