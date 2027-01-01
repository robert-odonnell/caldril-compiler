import { parseCsv, type CsvRecord } from "./csv.ts";
import { Table } from "./table.ts";

interface Line {
  lot: string;
  port: string;
  units: number;
  grams: number;
}

function quantity(text: string | undefined): number {
  if (text === undefined || text.trim() === "")
    throw new Error("quantity missing");
  const n = Number(text);
  if (!Number.isSafeInteger(n) || n <= 0)
    throw new Error("invalid quantity " + text);
  return n;
}

function decode(row: CsvRecord): Line {
  const lot = row.lot?.trim();
  const port = row.port?.trim().split("\n").join(" ");
  if (lot === undefined || lot === "" || port === undefined || port === "")
    throw new Error("missing lot or port");
  return { lot, port, units: quantity(row.units), grams: quantity(row.grams) };
}

class Manifest {
  private lots = new Map<string, Line>();
  ingest(source: string): void {
    for (const row of parseCsv(source)) {
      try {
        const item = decode(row);
        if (this.lots.has(item.lot)) throw new Error("duplicate " + item.lot);
        this.lots.set(item.lot, item);
      } catch (error) {
        if (!(error instanceof Error)) throw error;
        console.log("skipped: " + error.message);
      }
    }
  }
  report(): void {
    const sums = new Map<
      string,
      { port: string; units: number; grams: number }
    >();
    for (const item of this.lots.values()) {
      const group = sums.get(item.port) ?? {
        port: item.port,
        units: 0,
        grams: 0,
      };
      group.units += item.units;
      group.grams += item.grams * item.units;
      sums.set(item.port, group);
    }
    const table = new Table<{ port: string; units: number; grams: number }>([
      { title: "Port", value: (r) => r.port },
      { title: "Units", align: "right", value: (r) => String(r.units) },
      {
        title: "Kilograms",
        align: "right",
        value: (r) => (r.grams / 1000).toFixed(2),
      },
    ]);
    for (const group of [...sums.values()].sort((a, b) => b.grams - a.grams))
      table.add(group);
    console.log(table.render());
    console.log(`accepted ${this.lots.size} lots for ${sums.size} ports`);
  }
}

const ledger = new Manifest();

ledger.ingest(`lot,port,units,grams
A01,"North, dock 2",12,250
A02,Malmö,4,500
A03,Trieste,2,1800
A01,Rīga,8,160
A04,Rīga,0,15
A05,Malmö,5,400`);
ledger.report();
ledger.ingest(`lot,port,units,grams
B01,Rīga,5,1200
B02,"North, dock 2",2,800
B03,,1,50
B04,Trieste,1,900`);
ledger.report();

ledger.ingest(
  'lot,port,units,grams\r\nC01,"Rīga\nAnnex",3,220\r\nC02,"Pier ""B""",1,1850',
);
ledger.report();
for (const bad of [
  "lot,port,port\nY,one,two",
  'lot,port,units,grams\nX,"south\nquay"oops,2,20',
]) {
  try {
    ledger.ingest(bad);
  } catch (error) {
    if (!(error instanceof Error)) throw error;
    console.log("file rejected: " + error.message);
  }
}
