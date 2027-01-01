type Names<P extends string> = P extends `${string}:${infer Name}/${infer Rest}`
  ? Name | Names<`/${Rest}`>
  : P extends `${string}:${infer Name}` ? Name : never;

export type Params<P extends string> = { readonly [K in Names<P>]: string };

type Segment =
  | { readonly kind: "literal"; readonly text: string }
  | { readonly kind: "param"; readonly name: string }
  | { readonly kind: "rest" };

export class Pattern<P extends string> {
  private readonly segments: readonly Segment[];

  constructor(readonly source: P) {
    this.segments = split(source).map((part): Segment =>
      part === "*" ? { kind: "rest" } : part.startsWith(":") ? { kind: "param", name: part.slice(1) } : { kind: "literal", text: part });
  }

  /** Literal segments count more than parameters, and a rest counts least. */
  get weight(): number {
    return this.segments.reduce((sum, { kind }) => sum * 3 + (kind === "literal" ? 2 : kind === "param" ? 1 : 0), 1);
  }

  match(path: string): Record<string, string> | null {
    const parts = split(path);
    const params: Record<string, string> = {};
    for (let i = 0; i < this.segments.length; i++) {
      const segment = this.segments[i]!;
      const part = parts.at(i);
      switch (segment.kind) {
        case "rest":
          return params;
        case "literal":
          if (part !== segment.text) return null;
          break;
        case "param":
          if (part === undefined) return null;
          params[segment.name] = decodeURIComponent(part);
          break;
      }
    }
    return parts.length === this.segments.length ? params : null;
  }

  build(params: Params<P> & Readonly<Record<string, string>>): string {
    return "/" + this.segments.map(s => (s.kind === "param" ? encodeURIComponent(params[s.name] ?? "") : s.kind === "rest" ? "*" : s.text)).join("/");
  }
}

function split(path: string): string[] {
  return path.split("/").filter(part => part.length > 0);
}
