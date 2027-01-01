// spec: VM-FIBER-005(7), VM-GC-007(4)
async function echo(n: number): Promise<number> { return n; }
async function broken(a: number[]): Promise<number> { await 0; throw a; }
const jobs: Promise<number>[] = [];
const data = [7, 11];
const failure = broken(data);
try { await failure; } catch (e) { console.log(e === data); }
for (let i = 0; i < 2200; i++) jobs.push(echo(i));
let sum = 0;
for (let i = jobs.length - 1; i >= 0; i--) sum += await jobs[i];
console.log(sum, await jobs[3], await jobs[3]);
try { await failure; } catch (e) { console.log(e === data); }
// > true
// > 2418900 3 3
// > true
