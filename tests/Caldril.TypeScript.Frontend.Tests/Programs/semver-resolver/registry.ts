import { Range } from "./range.ts";
import { Version } from "./version.ts";

export interface Dependency {
  readonly name: string;
  readonly range: Range;
}

export interface PackageVersion {
  readonly name: string;
  readonly version: Version;
  /** `name@version`. */
  readonly id: string;
  readonly dependencies: readonly Dependency[];
}

interface PackageSpec {
  readonly name: string;
  readonly version: string;
  readonly needs: readonly (readonly [string, string])[];
}

export const CATALOG: readonly PackageSpec[] = [
  { name: "http", version: "2.0.0", needs: [["json", "^2.0.0"]] },
  { name: "http", version: "2.1.0", needs: [["json", "^2.1.0"], ["log", "^1.0.0"]] },
  { name: "http", version: "2.3.0", needs: [["json", "^3.0.0"], ["log", "^1.2.0"]] },
  { name: "orm", version: "1.0.0", needs: [["json", ">=1.0.0 <3.0.0"]] },
  { name: "orm", version: "1.2.0", needs: [["json", "^2.0.0"], ["pool", "~0.4.0"]] },
  { name: "orm", version: "1.3.0-beta.1", needs: [["json", "^3.0.0"]] },
  { name: "json", version: "2.0.0", needs: [] },
  { name: "json", version: "2.1.3", needs: [] },
  { name: "json", version: "2.4.1", needs: [["log", "1.x"]] },
  { name: "json", version: "3.0.0", needs: [] },
  { name: "json", version: "3.2.0", needs: [] },
  { name: "log", version: "1.0.0", needs: [] },
  { name: "log", version: "1.2.5", needs: [] },
  { name: "log", version: "1.4.0", needs: [["json", ">=2.0.0"]] },
  { name: "log", version: "2.0.0-rc.1", needs: [] },
  { name: "pool", version: "0.4.0", needs: [] },
  { name: "pool", version: "0.4.7", needs: [["log", "~1.2.0 || ~1.3.0"]] },
  { name: "pool", version: "0.5.0", needs: [["log", "^1.4.0"]] },
];

export class Registry {
  private readonly packages = new Map<string, PackageVersion[]>();

  constructor(specs: readonly PackageSpec[]) {
    for (const spec of specs) {
      this.publish(spec.name, spec.version, spec.needs);
    }
  }

  publish(name: string, versionText: string, needs: readonly (readonly [string, string])[]): void {
    const version = Version.parse(versionText);
    const dependencies = needs.map(([dependency, range]) => ({ name: dependency, range: Range.parse(range) }));
    const list = this.packages.get(name) ?? [];
    list.push({ name, version, id: `${name}@${version}`, dependencies });
    // Highest first, which is the order the resolver tries them in.
    list.sort((a, b) => Version.compare(b.version, a.version));
    this.packages.set(name, list);
  }

  /** Every published version of a package, highest first; none for an unknown package. */
  versions(name: string): readonly PackageVersion[] {
    return this.packages.get(name) ?? [];
  }
}
