let seen = 0;
const limit = 3;

async function load(id: string): Promise<{ id: string }> {
  await new Promise<void>(done => setTimeout(done, 10));
  if (Math.random() > 0.5) throw new Error("no " + id);
  seen++;
  return { id };
}

export async function main() {
  const both = [load("a"), load("b")];
  const one = await load("c");
  for (const x of await Promise.all(both)) console.log(x.id);
  return one;
}

export function apart() {
  return runIsolated(() => { console.log("in"); return `${limit}`; }, { grants: ["console"], heapBytes: 1000 });
}

export function apply(f: (n: number) => void) { f(seen); }
export const applied = () => apply(n => console.log(n));
