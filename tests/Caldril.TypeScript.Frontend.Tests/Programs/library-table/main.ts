import { diff, diffTables, formatDiff, Table, type Border } from "./table";

interface Item { sku: string; name: string; price: number; stock: number; since?: Date; tags: string[] }
const items: Item[] = [
  { sku: "A-1", name: "Kettle", price: 24.5, stock: 12, since: new Date("2024-03-01"), tags: ["kitchen"] },
  { sku: "B-22", name: "Extension cable, 5 m", price: 9, stock: 0, tags: ["power", "outdoor"] },
  { sku: "C-3", name: "Lämpchen ☀", price: 3.333, stock: 140, since: new Date("2023-11-20"), tags: [] },
];

const inventory = (border: Border, rows: Item[]) =>
  new Table<Item>(
    [
      { title: "SKU", value: (item) => item.sku },
      { title: "Article", value: (item) => item.name, maxWidth: 12 },
      { title: "Price", value: ({ price }) => `€${price.toFixed(2)}`, align: "right" },
      { title: "stock", value: ({ stock, name }) => (stock === 0 ? `none (${name.length})` : stock), align: "right" },
      { title: "Since", value: (item) => item.since, align: "center" },
      { title: "tags", value: ({ tags }) => (tags.length > 0 ? tags.join("/") : "-") },
    ],
    { border },
  ).add(...rows);

console.log(String(inventory("ascii", items)));
console.log(`${inventory("box", items.slice(0, 1))}`);
console.log(inventory("none", []).toString());
console.log(inventory("ascii", items).cells()[1]?.join("|"));

const scores = Table.infer([{ who: "ann", points: 3, ok: true }, { who: "bernard", points: 11.25, ok: false }], { border: "none" });
console.log([...scores.lines()].join("\n"));
console.log(Table.infer([{ a: 1, b: null }, { a: 22, b: "x" }], { header: false }).toString());

const word = (edits: readonly { readonly op: string; readonly value: string }[]) => edits.map(({ op, value }) => (op === "=" ? value : `[${op}${value}]`)).join("");
console.log(word(diff([..."kitten"], [..."sitting"])), word(diff([], ["a"])), diff([1, 2, 3], [1, 2, 3]).length);
console.log(diff([1.1, 2.7, 9], [1, 2, 3], (a, b) => Math.trunc(a) === Math.trunc(b)).map((e) => `${e.op}${e.value}`).join(" "));

const changed = items.map((item) => (item.stock === 0 ? { ...item, stock: 30 } : item)).concat({ sku: "D-4", name: "Mug", price: 5, stock: 7, tags: ["kitchen"] });
const { text, summary } = diffTables(inventory("ascii", items), inventory("ascii", changed));
console.log(text);
console.log(summary.added, summary.removed, summary.kept);
const poem = "roses are red|violets are blue|sugar is sweet|and so are you|the end".split("|");
const edited = formatDiff(diff(poem, poem.with(2, "honey is sweet")), 1);
console.log(edited.text, edited.summary.kept);
