import {
  Contract,
  Metered,
  Allowance,
  Capped,
  type MeterRead,
} from "./public.ts";
import { Table } from "./table.ts";

interface Bill {
  holder: string;
  plan: string;
  day: number;
  details: string;
  cents: number;
}

function bill(accounts: Contract[], reads: MeterRead[]): void {
  const table = new Table<Bill>([
    { title: "Meter", value: (b) => b.holder },
    { title: "Plan", value: (b) => b.plan },
    { title: "Day", value: (b) => String(b.day) },
    { title: "Charges", value: (b) => b.details },
    { title: "Cents", align: "right", value: (b) => String(b.cents) },
  ]);
  for (const read of reads) {
    for (const account of accounts) {
      try {
        const lines = account.record(read);
        if (lines.length === 0) continue;
        const cents = lines.reduce((n, c) => n + c.cents, 0);
        table.add({
          holder: account.holder,
          plan: account.product,
          day: read.day,
          details: lines
            .map((c) => c.label + " " + (c.cents === 0 ? 0 : c.cents))
            .join(", "),
          cents,
        });
      } catch (error) {
        if (!(error instanceof Error)) throw error;
        console.log(
          `rejected ${account.holder} day ${read.day}: ${error.message}`,
        );
      }
    }
  }
  console.log(table.render());
  for (const account of accounts)
    console.log(
      `meter ${account.serial}, ${account.readings} accepted readings`,
    );
}

const flat = new Metered("shed"),
  school = new Allowance("school"),
  hall = new Capped("hall");

school.rate = 7;
hall.rate = 9;
bill(
  [flat, school, hall],
  [
    { day: 0, register: 120 },
    { day: 3, register: 124 },
    { day: 7, register: 152 },
    { day: 7, register: 152 },
    { day: 9, register: 150 },
    { day: 10, register: 152 },
    { day: 12, register: 159 },
  ],
);
console.log("issued: " + Contract.issued);
