import { analyze } from "./text.ts";

export interface Document {
  readonly id: number;
  readonly title: string;
  readonly body: string;
}

export type Ranking = "tf-idf" | "bm25";

const K1 = 1.2;
const B = 0.75;

export class InvertedIndex {
  /** term -> document id -> the positions of the term in that document, ascending. */
  private readonly postings = new Map<string, Map<number, number[]>>();
  private readonly documents = new Map<number, Document>();
  /** Indexed terms per document (stop words do not count). */
  private readonly lengths = new Map<number, number>();
  private totalLength = 0;

  add(document: Document): void {
    if (this.documents.has(document.id)) {
      throw new Error(`document ${document.id} is already indexed`);
    }
    const tokens = analyze(document.body);
    this.documents.set(document.id, document);
    this.lengths.set(document.id, tokens.length);
    this.totalLength += tokens.length;
    for (const token of tokens) {
      let byDocument = this.postings.get(token.term);
      if (byDocument === undefined) {
        byDocument = new Map<number, number[]>();
        this.postings.set(token.term, byDocument);
      }
      const positions = byDocument.get(document.id);
      if (positions === undefined) {
        byDocument.set(document.id, [token.position]);
      } else {
        positions.push(token.position);
      }
    }
  }

  get size(): number {
    return this.documents.size;
  }

  get termCount(): number {
    return this.postings.size;
  }

  get averageLength(): number {
    return this.totalLength / this.documents.size;
  }

  ids(): number[] {
    return [...this.documents.keys()];
  }

  document(id: number): Document {
    const document = this.documents.get(id);
    if (document === undefined) {
      throw new Error(`no document ${id}`);
    }
    return document;
  }

  /** The positions of a term in a document; empty when it does not occur there. */
  positions(term: string, id: number): readonly number[] {
    return this.postings.get(term)?.get(id) ?? [];
  }

  /** The documents that contain a term, in the order they were indexed. */
  documentsWith(term: string): number[] {
    const byDocument = this.postings.get(term);
    return byDocument === undefined ? [] : [...byDocument.keys()];
  }

  /** Every indexed term that starts with the prefix, sorted. */
  termsWithPrefix(prefix: string): string[] {
    return [...this.postings.keys()].filter((term) => term.startsWith(prefix)).sort();
  }

  /** [term, number of documents, number of occurrences] for every term, most widespread first. */
  statistics(): [string, number, number][] {
    const rows: [string, number, number][] = [];
    for (const [term, byDocument] of this.postings) {
      let occurrences = 0;
      for (const positions of byDocument.values()) {
        occurrences += positions.length;
      }
      rows.push([term, byDocument.size, occurrences]);
    }
    return rows.sort((a, b) => (b[1] !== a[1] ? b[1] - a[1] : b[2] !== a[2] ? b[2] - a[2] : a[0] < b[0] ? -1 : 1));
  }

  /** The weight of one term in one document; zero when the term does not occur in it. */
  score(term: string, id: number, ranking: Ranking): number {
    const frequency = this.positions(term, id).length;
    if (frequency === 0) {
      return 0;
    }
    const count = this.documents.size;
    const spread = this.documentsWith(term).length;
    const length = this.lengths.get(id) ?? 0;
    switch (ranking) {
      case "tf-idf":
        return (frequency / length) * Math.log(count / spread);
      case "bm25": {
        const idf = Math.log(1 + (count - spread + 0.5) / (spread + 0.5));
        const lengthNorm = 1 - B + B * (length / this.averageLength);
        return (idf * frequency * (K1 + 1)) / (frequency + K1 * lengthNorm);
      }
      default: {
        const unreachable: never = ranking;
        return unreachable;
      }
    }
  }
}
