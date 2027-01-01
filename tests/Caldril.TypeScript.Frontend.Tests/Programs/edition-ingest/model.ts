export interface Request {
  edition: string;
  language: string;
}

export interface Manuscript {
  request: Request;
  body: string;
  attempt: number;
}

export interface Article {
  slug: string;
  headline: string;
  words: number;
}

export interface Edition {
  request: Request;
  articles: Article[];
  attempt: number;
}

export type Result =
  | { ok: true; edition: Edition }
  | { ok: false; request: Request; reason: string };
