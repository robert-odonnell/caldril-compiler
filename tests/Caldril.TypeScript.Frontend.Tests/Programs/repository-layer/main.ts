import { CachedRepository } from "./cache.ts";
import { NotFoundError, type Page, type Repository } from "./repository.ts";
import { ProductRepository, type Product } from "./model.ts";

let time = 0;
const clock = () => time;

function* seed(): Generator<Product> {
  const rows: [name: string, price: number, category: Product["category"], stock: number][] = [
    ["Hammer", 12.5, "tool", 7],
    ["Robot", 40, "toy", 2],
    ["Atlas", 25, "book", 4],
    ["Saw", 18, "tool", 0],
    ["Kite", 9.99, "toy", 11],
    ["Pliers", 7, "tool", 5],
    ["Novel", 8, "book", 9],
  ];
  for (const [index, [name, price, category, stock]] of rows.entries()) {
    yield { id: `p${index + 1}`, name, price, category, stock, createdAt: index };
  }
}

const products = new ProductRepository(clock, seed());
const describe = ({ items, next }: Page<Product>) => `${items.map(p => `${p.name}:${p.price}`).join(" ")}${next !== undefined && next !== "" ? ` -> ${next}` : ""}`;

let page = await products.query({ orderBy: { by: p => p.price, direction: "desc" }, limit: 3 });
console.log(describe(page));
while ((page.next ?? "") !== "") {
  page = await products.query({ orderBy: { by: p => p.price, direction: "desc" }, limit: 3, after: page.next });
  console.log(describe(page));
}
console.log((await products.inCategory("tool")).join(", "));
console.log(JSON.stringify(await products.stockByCategory()));

time = 100;
console.log(await products.update("p4", { stock: 3 }).then(p => `${p.name} ${p.stock} ${p.updatedAt}`));
console.log((await products.update("p4", ({ id, name, price, category, stock, createdAt, updatedAt }) =>
  ({ id, name, price: price * 2, category, stock, createdAt, updatedAt }))).price);
await products.update("p99", { stock: 1 }).catch((error: unknown) => {
  if (error instanceof NotFoundError) console.log(error.name, error.message, error.collection);
});

async function sumPrices(source: Repository<Product>, ...ids: string[]): Promise<number> {
  const found = await Promise.all(ids.map(id => source.find(id)));
  return found.filter(p => p !== undefined).reduce((sum, { price }) => sum + price, 0);
}

const cached = new CachedRepository(products, { ttl: 50, capacity: 3, now: clock });
products.reads = 0;
console.log(await sumPrices(cached, "p1", "p2", "p3"), products.reads);
console.log(await sumPrices(cached, "p1", "p2", "p3", "none"), products.reads);
time += 60;
await cached.find("p1");
await cached.save({ id: "p8", name: "Drone", price: 99, category: "toy", stock: 1, createdAt: 8 });
console.log((await cached.find("p8"))?.updatedAt, await cached.remove("p8"), await cached.remove("p8"), await cached.find("p8"));
await cached.query({ where: p => p.category === "book" });
const { hits, misses, evictions, expired } = cached.cache.stats;
console.log(hits, JSON.stringify({ misses, evictions, expired }), cached.cache.size, products.reads);
