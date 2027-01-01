export interface Token {
  kind: "word" | "phrase" | "separator";
  value: string;
  column: number;
}

export function tokenize(query: string): Token[] {
  const tokens: Token[] = [];
  let pos = 0;
  while (pos < query.length) {
    const start = pos;
    const ch = query[pos++];
    if (ch.trim() === "") {
      continue;
    }
    if (":()".includes(ch)) {
      tokens.push({ kind: "separator", value: ch, column: start + 1 });
      continue;
    }
    if (ch === '"') {
      let value = "";
      let closed = false;
      while (pos < query.length) {
        const next = query[pos++];
        if (next === '"') {
          closed = true;
          break;
        }
        if (next === "\\") {
          if (pos === query.length) {
            throw new Error(`unfinished escape at ${pos}`);
          }
          value += query[pos++];
        } else {
          value += next;
        }
      }
      if (!closed) {
        throw new Error(`unfinished phrase at ${start + 1}`);
      }
      tokens.push({ kind: "phrase", value, column: start + 1 });
      continue;
    }
    while (pos < query.length) {
      const next = query[pos];
      if (next.trim() === "" || ':()"'.includes(next)) {
        break;
      }
      pos++;
    }
    tokens.push({
      kind: "word",
      value: query.slice(start, pos),
      column: start + 1,
    });
  }
  return tokens;
}
