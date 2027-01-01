import type { InvertedIndex, Ranking } from "./inverted.ts";
import type { PhraseTerm, Query } from "./query.ts";
import { analyze } from "./text.ts";

export interface Hit {
  readonly id: number;
  readonly score: number;
}

function intersect<T>(a: ReadonlySet<T>, b: ReadonlySet<T>): Set<T> {
  return new Set([...a].filter((item) => b.has(item)));
}

function union<T>(a: ReadonlySet<T>, b: ReadonlySet<T>): Set<T> {
  return new Set([...a, ...b]);
}

export class Searcher {
  private readonly index: InvertedIndex;

  constructor(index: InvertedIndex) {
    this.index = index;
  }

  /** The documents a query selects, with no regard to ranking. */
  matches(query: Query): Set<number> {
    switch (query.kind) {
      case "term":
        return new Set(this.index.documentsWith(query.term));
      case "prefix":
        return new Set(this.index.termsWithPrefix(query.prefix).flatMap((term) => this.index.documentsWith(term)));
      case "phrase":
        return this.phrase(query.terms);
      case "and":
        return query.operands.map((operand) => this.matches(operand)).reduce((a, b) => intersect(a, b));
      case "or":
        return query.operands.map((operand) => this.matches(operand)).reduce((a, b) => union(a, b));
      case "not": {
        const excluded = this.matches(query.operand);
        return new Set(this.index.ids().filter((id) => !excluded.has(id)));
      }
      default: {
        const unreachable: never = query;
        return unreachable;
      }
    }
  }

  /** Documents where every term of the phrase occurs at its offset from one common start. */
  private phrase(terms: readonly PhraseTerm[]): Set<number> {
    const found = new Set<number>();
    const [first, ...rest] = terms;
    for (const id of this.index.documentsWith(first.term)) {
      const starts = this.index.positions(first.term, id);
      if (starts.some((start) => rest.every((part) => this.index.positions(part.term, id).includes(start + part.offset)))) {
        found.add(id);
      }
    }
    return found;
  }

  /** The terms that speak for a document: all but those under a NOT, prefixes expanded, sorted. */
  terms(query: Query): string[] {
    const terms = new Set<string>();
    const collect = (node: Query): void => {
      switch (node.kind) {
        case "term":
          terms.add(node.term);
          break;
        case "prefix":
          this.index.termsWithPrefix(node.prefix).forEach((term) => terms.add(term));
          break;
        case "phrase":
          node.terms.forEach((part) => terms.add(part.term));
          break;
        case "and":
        case "or":
          node.operands.forEach(collect);
          break;
        case "not":
          break;
        default: {
          const unreachable: never = node;
          return unreachable;
        }
      }
    };
    collect(query);
    return [...terms].sort();
  }

  /** The matching documents, best first; equal scores keep the lower id first. */
  search(query: Query, ranking: Ranking): Hit[] {
    const terms = this.terms(query);
    const hits: Hit[] = [...this.matches(query)].map((id) => ({
      id,
      score: terms.reduce((sum, term) => sum + this.index.score(term, id, ranking), 0),
    }));
    return hits.sort((a, b) => (b.score !== a.score ? b.score - a.score : a.id - b.id));
  }

  /** A few words around the first occurrence of any of the terms, with every occurrence in brackets. */
  snippet(id: number, terms: readonly string[], radius: number): string {
    const body = this.index.document(id).body;
    const tokens = analyze(body);
    if (tokens.length === 0) {
      return "";
    }
    const firstMatch = tokens.findIndex((token) => terms.includes(token.term));
    const centre = firstMatch < 0 ? Math.min(radius, tokens.length - 1) : firstMatch;
    const low = Math.max(0, centre - radius);
    const high = Math.min(tokens.length - 1, centre + radius);
    let text = low > 0 ? "... " : body.slice(0, tokens[low].start);
    for (let i = low; i <= high; i++) {
      const token = tokens[i];
      const word = body.slice(token.start, token.end);
      text += terms.includes(token.term) ? `[${word}]` : word;
      if (i < high) {
        text += body.slice(token.end, tokens[i + 1].start);
      }
    }
    return high < tokens.length - 1 ? `${text} ...` : text + body.slice(tokens[high].end);
  }
}
