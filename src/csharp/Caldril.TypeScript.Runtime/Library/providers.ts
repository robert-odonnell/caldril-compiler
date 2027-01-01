// spec: CMP-TOKEN-003
// The providers of a provision token, what `providers(token)` returns. The compiler finds
// `providers` by its shape, a function of the VM's provider collection that returns a type of the
// Providers role, and shows it as the ambient declarations of the same names (lib.profile.d.ts).
//
// The collection is an array of text the VM makes: two elements that name the token, then a
// module, its content digest and a type for each provider.

import { isInteger } from "./math.ts";
import { Error, RangeError } from "./errors.ts";

/** @intrinsic provider_create */
declare function providerCreate<T>(data: string[], index: number): T;

export function providers<T>(data: string[]): Providers<T> {
  return new Providers<T>(data);
}

export class ProviderKey {
  constructor(readonly providerModule: string, readonly contentDigest: string, readonly providerType: string) {}

  static fromText(moduleName: string, digest: string, typeName: string): ProviderKey {
    return new ProviderKey(moduleName, digest, typeName);
  }

  moduleName(): string { return this.providerModule; }
  digest(): string { return this.contentDigest; }
  typeName(): string { return this.providerType; }

  equals(other: ProviderKey): boolean {
    return this.providerModule === other.providerModule &&
      this.contentDigest === other.contentDigest && this.providerType === other.providerType;
  }

  toString(): string {
    return `${this.providerModule}@${this.contentDigest}:${this.providerType}`;
  }
}

/** @intrinsic role(Providers) */
export class Providers<T> {
  constructor(readonly data: string[]) {}

  count(): number { return (this.data.length - 2) / 3; }

  at(index: number): Provider<T> {
    return new Provider<T>(this.data, index);
  }

  get(key: ProviderKey): Provider<T> {
    for (let index = 0; index < this.count(); index++) {
      if (new Provider<T>(this.data, index).key().equals(key)) return this.at(index);
    }
    // CMP-TOKEN-003(4). An ordinary error, so the program that was given the key can answer for it.
    throw new Error(`no provider ${key.toString()} for ${this.data[0]!}:${this.data[1]!}`);
  }
}

export class Provider<T> {
  constructor(readonly data: string[], readonly index: number) {
    if (!isInteger(index) || index < 0 || index >= (data.length - 2) / 3) {
      throw new RangeError(`There is no provider ${index}: there are ${(data.length - 2) / 3}.`);
    }
  }

  key(): ProviderKey {
    const offset = 2 + 3 * this.index;
    return new ProviderKey(this.data[offset]!, this.data[offset + 1]!, this.data[offset + 2]!);
  }

  create(): T {
    return providerCreate<T>(this.data, this.index);
  }
}
