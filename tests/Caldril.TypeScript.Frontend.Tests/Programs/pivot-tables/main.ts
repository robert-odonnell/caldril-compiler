import { groupBy, median, pivot, sum } from "./aggregate.ts";
import type { Aggregation } from "./aggregate.ts";
import { ColumnTypeError, RowFormatError, UnknownColumnError } from "./columns.ts";
import { readTable } from "./reader.ts";
import { renderFrame, renderPivot } from "./render.ts";

const SALES = `date,region,rep,product,units:number,price:number,returned:boolean
2026-01-09,West,Novak,HS-04,30,55,true
2026-01-11,West,Novak,HS-04,5,55,false
2026-01-20,South,Varga,MN-03,4,189,true
2026-01-22,East,Brandt,CB-05,180,7.5,false
2026-01-25,South,Santos,HS-04,10,59.75,false
2026-02-02,East,Moreau,KB-01,36,45,true
2026-02-05,East,Moreau,HS-04,20,59.75,false
2026-02-09,West,Iyer,HS-04,15,59.75,false
2026-02-10,West,Iyer,KB-01,12,45,false
2026-02-12,South,Varga,CB-05,90,7.5,false
2026-02-18,East,Moreau,KB-01,12,49.5,false
2026-02-24,East,Moreau,MN-03,6,189,false
2026-02-27,South,Varga,MN-03,4,189,false
2026-03-09,North,Lind,HS-04,30,59.75,false
2026-03-10,West,Iyer,WC-09,18,64,false
2026-03-17,South,Santos,HS-04,20,59.75,false
2026-03-20,North,Lind,WC-09,4,64,false
2026-03-23,East,Moreau,KB-01,36,49.5,false
2026-03-25,West,Iyer,MN-03,6,189,false
2026-03-27,South,Santos,MN-03,12,189,false
2026-03-30,West,Novak,KB-01,12,49.5,true

2026-04-01,West,Novak,CB-05,45,7.5,false
2026-04-08,North,Okafor,KB-01,24,45,false
2026-04-13,North,Okafor,MN-03,12,179.5,false
2026-04-17,North,Lind,CB-05,60,6.25,true
2026-04-19,North,Okafor,WC-09,6,64,false
2026-04-21,West,Novak,CB-05,90,6.25,false
2026-04-22,North,Lind,MS-02,12,19.25,false
2026-05-06,South,Santos,CB-05,60,7.5,false
2026-05-13,West,Novak,HS-04,10,59.75,false
2026-05-14,South,Santos,KB-01,12,49.5,false
2026-05-18,South,Varga,KB-01,18,45,false
2026-05-21,East,Moreau,KB-01,9,49.5,false
2026-05-23,South,Santos,MN-03,6,179.5,false
2026-05-26,South,Santos,CB-05,60,7.5,false
2026-05-28,North,Okafor,MS-02,12,19.25,false
2026-06-04,West,Iyer,KB-01,12,49.5,false
2026-06-10,West,Novak,KB-01,9,45,false
2026-06-11,East,Brandt,MS-02,75,17.5,false
2026-06-22,East,Brandt,MS-02,37,17.5,false
`;

const PRODUCTS = `product,category,cost:number
KB-01,Input,31.5
MS-02,Input,11
MN-03,Display,142
HS-04,Audio,38.25
CB-05,Cables,2.5
`;

function show(title: string, lines: ReadonlyArray<string>): void {
  console.log(title);
  for (const line of lines) {
    console.log(`  ${line}`);
  }
}

const sales = readTable(SALES);
const kinds = ["string", "number", "boolean"].map((kind) => {
  const names = sales.columns.filter((column) => column.kind === kind).map((column) => column.name);
  return `${kind} ${names.join(", ")}`;
});
console.log(`${sales.rowCount} sales read into columns of ${kinds.join("; ")}`);
const enriched = sales
  .withNumbers("revenue", (row) => row.num("units") * row.num("price"))
  .withStrings("quarter", (row) => (row.text("date").slice(5, 7) <= "03" ? "Q1" : "Q2"));
show("the first rows, with revenue and quarter derived:", renderFrame(enriched.take([0, 1, 2]), { price: 2, revenue: 2 }));

const large = enriched
  .filter((row) => !row.flag("returned") && row.num("units") >= 40)
  .sortBy({ column: "region" }, { column: "revenue", descending: true })
  .select("region", "rep", "product", "units", "revenue");
show(`kept sales of 40 units or more, by region and then falling revenue (${large.rowCount} rows):`, renderFrame(large, { revenue: 2 }));

const measures: ReadonlyArray<Aggregation> = [
  { op: "count", column: "units", as: "sales" },
  { op: "sum", column: "units", as: "units" },
  { op: "sum", column: "revenue", as: "revenue" },
  { op: "mean", column: "price", as: "mean price" },
  { op: "min", column: "units", as: "least" },
  { op: "max", column: "units", as: "most" },
  { op: "median", column: "revenue", as: "median sale" },
  { op: "distinct", column: "rep", as: "reps" },
];
const byRegion = groupBy(enriched, ["region"], measures).sortBy({ column: "region" });
show("by region:", renderFrame(byRegion, { revenue: 2, "mean price": 2, "median sale": 2 }));

const [joined, unmatched] = enriched.leftJoin(readTable(PRODUCTS), "product", { number: 0, string: "(unlisted)", boolean: false });
const costed = joined.withNumbers("margin", (row) => row.num("revenue") - row.num("units") * row.num("cost"));
const byCategory = groupBy(costed, ["category"], [
  { op: "distinct", column: "product", as: "products" },
  { op: "sum", column: "revenue", as: "revenue" },
  { op: "sum", column: "margin", as: "margin" },
]).sortBy({ column: "revenue", descending: true });
const withShare = byCategory.withNumbers("margin %", (row) => (100 * row.num("margin")) / row.num("revenue"));
show(`joined to the product list (${unmatched} sales of unlisted products), by category:`, renderFrame(withShare, { revenue: 2, margin: 2, "margin %": 1 }));

const revenueTable = pivot(costed, "region", "category", { op: "sum", column: "revenue" });
show(`${revenueTable.title}:`, renderPivot(revenueTable, 2));
const returnsTable = pivot(enriched, "quarter", "returned", { op: "count", column: "units" });
show(`${returnsTable.title}:`, renderPivot(returnsTable, 0));

// The same total, reached five ways.
const direct = sum(enriched.numbers("revenue"));
const ways = [
  sum(byRegion.numbers("revenue")),
  sum(byCategory.numbers("revenue")),
  revenueTable.grandTotal,
  sum(revenueTable.rowTotals),
  sum(revenueTable.columnTotals),
];
const [byRegions, byCategories, corner, overRows, overColumns] = ways;
console.log(`revenue ${direct} over all rows, ${byRegions} by region, ${byCategories} by category`);
console.log(`the pivot has ${corner} in its corner, ${overRows} over its rows, ${overColumns} over its columns; all six equal: ${ways.every((way) => way === direct)}`);
const counts = [sum(byRegion.numbers("sales")), returnsTable.grandTotal, sum(returnsTable.rowTotals)];
console.log(`sales counted by region, and twice in the count pivot: ${counts.join(", ")}`);
const listed = costed.filter((row) => row.text("category") !== "(unlisted)");
console.log(
  `median sale ${median(enriched.numbers("revenue"))}; margin ${sum(costed.numbers("margin"))}, by category ` +
    `${sum(byCategory.numbers("margin"))}, on listed products ${sum(listed.numbers("margin"))}`,
);

function attempt(label: string, action: () => void): void {
  try {
    action();
    console.log(`${label}: no error`);
  } catch (error) {
    if (error instanceof UnknownColumnError) {
      console.log(`${label}: ${error.name}: ${error.message} among ${error.available.join(", ")}`);
    } else if (error instanceof ColumnTypeError) {
      console.log(`${label}: ${error.name}: ${error.message}: it holds ${error.actual}s, not ${error.expected}s`);
    } else if (error instanceof RowFormatError) {
      console.log(`${label}: ${error.name} at line ${error.line}: ${error.message}`);
    } else {
      throw error;
    }
  }
}
attempt("a missing sort column", () => byCategory.sortBy({ column: "reigon" }));
attempt("the sum of a text column", () => groupBy(enriched, ["quarter"], [{ op: "sum", column: "rep" }]));
attempt("a flag read as a number", () => enriched.filter((row) => row.num("returned") > 0));
attempt("a short row", () => readTable("item,qty:number\npens,12\n\npaper\nink,3"));
attempt("a bad number", () => readTable("item,qty:number\npens,12\npaper,1o\nink,3"));
attempt("a bad flag", () => readTable("item,sold:boolean\npens,true\nink,maybe"));
attempt("the count of a text column", () => groupBy(enriched, ["quarter"], [{ op: "count", column: "rep" }]));
