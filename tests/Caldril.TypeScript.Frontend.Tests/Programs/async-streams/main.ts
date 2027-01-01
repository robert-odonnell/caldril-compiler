// Lines, batches and a running total over asynchronous sources, each pulling only what it needs.
class Channel<T> implements AsyncIterable<T> {
  private readonly items: T[] = [];
  private readonly readers: ((result: IteratorResult<T, undefined>) => void)[] = [];
  private closed = false;

  send(item: T): void {
    if (this.closed) throw new Error("channel is closed");
    const reader = this.readers.shift();
    if (reader !== undefined) reader({ done: false, value: item });
    else this.items.push(item);
  }

  close(): void {
    this.closed = true;
    for (const reader of this.readers.splice(0)) reader({ done: true, value: undefined });
  }

  [Symbol.asyncIterator](): AsyncIterator<T, undefined> {
    return {
      next: () => {
        if (this.items.length > 0) return Promise.resolve({ done: false, value: this.items.shift()! });
        if (this.closed) return Promise.resolve({ done: true, value: undefined });
        return new Promise(resolve => this.readers.push(resolve));
      },
    };
  }
}

async function* lines(chunks: AsyncIterable<string, undefined>): AsyncGenerator<string> {
  let rest = "";
  for await (const chunk of chunks) {
    const parts = (rest + chunk).split("\n");
    rest = parts.pop() ?? "";
    yield* parts;
  }
  if (rest !== "") yield rest;
}

async function* batch<T>(source: AsyncIterable<T>, size: number): AsyncGenerator<T[]> {
  let group: T[] = [];
  for await (const item of source) {
    group.push(item);
    if (group.length === size) {
      yield group;
      group = [];
    }
  }
  if (group.length > 0) yield group;
}

async function* take<T>(source: AsyncIterable<T>, count: number): AsyncGenerator<T> {
  if (count <= 0) return;
  let left = count;
  for await (const item of source) {
    yield item;
    if (--left === 0) return;
  }
}

async function* ticks(log: string[]): AsyncGenerator<number> {
  try {
    for (let n = 1; ; n++) yield n;
  } finally {
    log.push("ticks released");
  }
}

async function main(): Promise<void> {
  const channel = new Channel<string>();
  const reading = (async () => {
    const seen: string[] = [];
    for await (const group of batch(lines(channel), 2)) seen.push(group.join("+"));
    return seen;
  })();
  for (const chunk of ["al", "pha\nbeta\nga", "mma", "\ndelta\nepsilon"]) {
    channel.send(chunk);
    await Promise.resolve();
  }
  channel.close();
  console.log((await reading).join(" | "));

  const log: string[] = [];
  let total = 0;
  for await (const n of take(ticks(log), 4)) total += n;
  console.log(total, log.join());
  try {
    channel.send("late");
  } catch (error) {
    if (error instanceof Error) console.log(error.message);
  }
}

await main();
