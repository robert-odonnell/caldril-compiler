export function count(list: (string | null)[]) {
  let n = 0;
  outer: for (const item of list) {
    if (item === null) continue;
    for (const c of item) { if (c === " ") continue outer; }
    n++;
  }
  return n;
}

export function* ids(limit: number) {
  let i = 0;
  while (i < limit) yield i++;
  do { i--; } while (i > 0);
  return "done";
}

export function safely(text: string): number {
  try {
    if (text === "") throw new RangeError("empty");
    return Number(text);
  } catch (error) {
    return error instanceof RangeError ? -1 : -2;
  } finally {
    text.trim();
  }
}

export function fall(n: number) {
  let out = "";
  switch (n) {
    case 1: out += "one";
    case 2: out += "two"; break;
    default: out = `${n}!`;
  }
  return out;
}
