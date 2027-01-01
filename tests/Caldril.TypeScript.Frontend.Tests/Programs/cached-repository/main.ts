import { CachedRepository } from "./data/cache.ts";
import type { Repository } from "./data/repository.ts";
import { products, SlowProducts, type Product } from "./products.ts";

let time = 0;
const slow = new SlowProducts(products());
const cached = new CachedRepository<Product>(slow, { capacity: 3, ttl: 100, now: () => time });

class Shop {
  constructor(private readonly repository: Repository<Product>) {}

  async price(...ids: string[]): Promise<number> {
    const found = await Promise.all(ids.map(id => this.repository.get(id)));
    return found.reduce((sum, product) => sum + (product?.price ?? 0), 0);
  }

  async names(where: Partial<Product>): Promise<string> {
    const items = await this.repository.find(where);
    const names = items.map(p => p.name).sort().join(", ");
    return names !== "" ? names : "none";
  }

  async raise(id: string, percent: number): Promise<Product> {
    const product = await this.repository.get(id);
    if (!product) throw new Error(`No product ${id}`);
    const next = { ...product, price: Math.round(product.price * (100 + percent)) / 100 };
    await this.repository.save(next);
    return next;
  }
}

const shop = new Shop(cached);

async function step(label: string, run: () => Promise<unknown>): Promise<void> {
  const before = slow.calls.length;
  const result = await run().catch((error: unknown) => (error instanceof Error ? `! ${error.message}` : error));
  const { hits, misses, evictions } = cached.byId.stats;
  console.log(`${label}: ${typeof result === "object" ? JSON.stringify(result) : String(result)}`);
  const calls = slow.calls.slice(before).join("; ");
  console.log(`  ${calls !== "" ? calls : "from the cache"} | ${cached.byId.keys().join(" ")} | ${hits}/${misses}/${evictions}`);
}

await step("price", () => shop.price("h1", "s1", "h1"));
await step("again", () => shop.price("s1", "h1"));
await step("missing", () => shop.price("zz"));
await step("still missing", () => shop.price("zz", "h1"));
await step("tools", () => shop.names({ category: "tools" }));
await step("tools again", () => shop.names({ category: "tools" }));
await step("both", () => shop.names({ category: "garden", price: 6 }));
await step("raise", () => shop.raise("h1", 10));
await step("raise nothing", () => shop.raise("zz", 10));
await step("tools after", () => shop.names({ category: "tools", price: 13.2 }));
time = 150;
await step("expired", () => shop.price("h1"));
await step("remove", () => cached.remove("h1"));
await step("remove again", () => cached.remove("h1"));
await step("gone", () => shop.price("h1"));
await step("everything", () => shop.names({}));
console.log(slow.size, slow.calls.length);
