export interface Document {
  id: number;
  title: string;
  body: string;
}

export interface Tokens {
  document: Document;
  tokens: string[];
}

export interface Analysis {
  id: number;
  title: string;
  words: number;
  keywords: string[];
}

const store = new Map<number, Document>([
  [1, { id: 1, title: "Rivers", body: "rivers flow to the sea and the sea feeds the rain" }],
  [2, { id: 2, title: "Mountains", body: "mountains rise slowly and erode slowly over ages" }],
  [3, { id: 3, title: "Deserts", body: "deserts are dry and the sand moves with the wind" }],
]);

const failures = new Map<number, number>();

export class FetchError extends Error {
  constructor(readonly id: number, attempt: number) {
    super(`document ${id} unavailable (attempt ${attempt})`);
  }
}

export async function fetchDocument(id: number): Promise<Document> {
  const document = store.get(id);
  if (document === undefined) {
    throw new FetchError(id, 1);
  }
  return document;
}

// Fails the first `times` calls for an id, as a flaky service would.
export function flakyFetch(times: number): (id: number) => Promise<Document> {
  return async (id: number) => {
    const count = (failures.get(id) ?? 0) + 1;
    failures.set(id, count);
    if (count <= times) {
      throw new FetchError(id, count);
    }
    return await fetchDocument(id);
  };
}

export async function tokenize(document: Document): Promise<Tokens> {
  return { document, tokens: document.body.split(" ").filter((t) => t.length > 0) };
}

const STOP = new Set(["the", "and", "to", "are", "with", "over"]);

export async function analyse(input: Tokens): Promise<Analysis> {
  const counts = new Map<string, number>();
  for (const token of input.tokens) {
    if (!STOP.has(token)) {
      counts.set(token, (counts.get(token) ?? 0) + 1);
    }
  }
  const keywords = [...counts.keys()]
    .sort((a, b) => {
      const byCount = (counts.get(b) ?? 0) - (counts.get(a) ?? 0);
      return byCount !== 0 ? byCount : a < b ? -1 : 1;
    })
    .slice(0, 3);
  return { id: input.document.id, title: input.document.title, words: input.tokens.length, keywords };
}
