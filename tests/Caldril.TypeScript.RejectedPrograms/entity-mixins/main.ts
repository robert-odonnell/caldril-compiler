// Behaviour added to classes by mixins: timestamps, tags and soft deletion, in any combination.
type Constructor<T = object> = abstract new (...args: any[]) => T;

function Tagged<TBase extends Constructor>(Base: TBase) {
  abstract class TaggedEntity extends Base {
    readonly tags = new Set<string>();
    tag(...names: string[]): this {
      for (const name of names) this.tags.add(name.toLowerCase());
      return this;
    }
  }
  return TaggedEntity;
}

function Deletable<TBase extends Constructor<{ describe(): string }>>(Base: TBase) {
  abstract class DeletableEntity extends Base {
    deleted = false;
    remove(): void {
      this.deleted = true;
    }
    override describe(): string {
      return this.deleted ? `[deleted] ${super.describe()}` : super.describe();
    }
  }
  return DeletableEntity;
}

class Entity {
  static #next = 1;
  readonly id: number;
  constructor(readonly name: string) {
    this.id = Entity.#next++;
  }
  describe(): string {
    return `${this.id}:${this.name}`;
  }
}

class Article extends Tagged(Deletable(Entity)) {
  constructor(name: string, readonly words: number) {
    super(name);
  }
  override describe(): string {
    return `${super.describe()} (${this.words} words)`;
  }
}

const first = new Article("Tides", 1200).tag("Sea", "science", "SEA");
const second = new Article("Kelp", 800).tag("sea");
first.remove();
for (const article of [first, second]) console.log(article.describe(), [...article.tags].join("/"));
console.log(first instanceof Entity, second.deleted);
