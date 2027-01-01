/** Identifies a service. The type parameter is what the container hands back. */
export class Key<T> {
  private readonly _type?: T;
  constructor(readonly name: string) {}
  toString(): string {
    return `Key(${this.name})`;
  }
}

export function key<T>(name: string): Key<T> {
  return new Key<T>(name);
}
