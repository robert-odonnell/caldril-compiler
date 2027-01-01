import { MachineError } from "./machine.ts";
import { Directory } from "./org.ts";
import { ApprovalDesk, RESPONSE_DAYS, UnauthorizedError } from "./workflow.ts";
import type { DocEvent, DocState, Document } from "./workflow.ts";

const directory = new Directory(
  [
    { name: "Rhea", role: "cfo", manager: undefined },
    { name: "Omar", role: "head", manager: "Rhea" },
    { name: "Tess", role: "head", manager: "Rhea" },
    { name: "Priya", role: "controller", manager: "Rhea" },
    { name: "Noor", role: "lead", manager: "Omar" },
    { name: "Sam", role: "lead", manager: "Tess" },
    { name: "Mia", role: "staff", manager: "Noor" },
    { name: "Leo", role: "staff", manager: "Noor" },
    { name: "Uma", role: "staff", manager: "Sam" },
  ],
  [
    { atLeast: 100000, role: "head" },
    { atLeast: 1000000, role: "controller" },
    { atLeast: 5000000, role: "cfo" },
  ],
);
directory.delegate({ from: "Priya", to: "Tess", start: 10, end: 16 });

const desk = new ApprovalDesk(directory);
desk.create("DOC-1", "Team offsite", 80000, "Mia");
desk.create("DOC-2", "Laptop refresh", 1250000, "Mia");
desk.create("DOC-3", "Data centre lease", 7500000, "Omar");
desk.create("DOC-4", "Support tooling", 400000, "Uma");
desk.create("DOC-5", "Conference sponsorship", 6000000, "Leo");
desk.create("DOC-6", "Board retreat", 5500000, "Tess");

const script: ReadonlyArray<[string, DocEvent]> = [
  ["DOC-1", { type: "approve", by: "Noor", at: 1 }],
  ["DOC-1", { type: "submit", by: "Mia", at: 1 }],
  ["DOC-2", { type: "submit", by: "Mia", at: 1 }],
  ["DOC-4", { type: "submit", by: "Uma", at: 1 }],
  ["DOC-5", { type: "submit", by: "Leo", at: 1 }],
  ["DOC-1", { type: "approve", by: "Noor", at: 2 }],
  ["DOC-2", { type: "approve", by: "Leo", at: 2 }],
  ["DOC-2", { type: "approve", by: "Noor", at: 2 }],
  ["DOC-5", { type: "approve", by: "Noor", at: 2 }],
  ["DOC-2", { type: "reject", by: "Omar", at: 3, reason: "split the order by quarter" }],
  ["DOC-5", { type: "reject", by: "Omar", at: 3, reason: "no budget this year" }],
  ["DOC-2", { type: "withdraw", by: "Noor", at: 4 }],
  ["DOC-2", { type: "submit", by: "Mia", at: 4, amount: 0 }],
  ["DOC-2", { type: "submit", by: "Mia", at: 4, amount: 980000 }],
  ["DOC-5", { type: "withdraw", by: "Leo", at: 4 }],
  ["DOC-2", { type: "approve", by: "Noor", at: 5 }],
  ["DOC-2", { type: "approve", by: "Omar", at: 6 }],
  ["DOC-4", { type: "approve", by: "Sam", at: 8 }],
  ["DOC-4", { type: "approve", by: "Tess", at: 8 }],
  ["DOC-3", { type: "submit", by: "Omar", at: 9 }],
  ["DOC-3", { type: "approve", by: "Priya", at: 11 }],
  ["DOC-3", { type: "approve", by: "Tess", at: 11 }],
  ["DOC-3", { type: "approve", by: "Rhea", at: 12 }],
  ["DOC-6", { type: "submit", by: "Tess", at: 12 }],
  ["DOC-6", { type: "approve", by: "Tess", at: 13 }],
  ["DOC-6", { type: "approve", by: "Priya", at: 17 }],
  ["DOC-1", { type: "submit", by: "Mia", at: 20 }],
];

function money(cents: number): string {
  return `${Math.floor(cents / 100)}.${(cents % 100).toString().padStart(2, "0")}`;
}

const FINAL: ReadonlyArray<DocState> = ["approved", "withdrawn", "expired"];

/** The documents under way on `day` (submitted and not finished), each with who can move it on. */
function waiting(day: number): string {
  desk.advanceTo(day);
  const open = desk.all.filter((document) => document.state !== "draft" && !FINAL.includes(document.state));
  const entries = open.map((document) => {
    const type = document.state === "in-review" ? "approve" : "submit";
    const people = desk.whoCan(document, type, day);
    return `${document.context.id} ${document.state}: ${people.length === 0 ? "nobody" : people.join(", ")}`;
  });
  return `end of day ${day}, next to act: ${entries.length === 0 ? "nothing is open" : entries.join("; ")}`;
}

const checkpoints = [3, 7, 13, 30];
let reported = 0;
function reportThrough(day: number): void {
  while (reported < checkpoints.length && checkpoints[reported] <= day) {
    console.log(waiting(checkpoints[reported]));
    reported++;
  }
}

for (const [id, event] of script) {
  reportThrough(event.at - 1);
  try {
    desk.send(id, event);
  } catch (error) {
    const actor = event.type === "timeout" ? "clock" : event.by;
    if (error instanceof UnauthorizedError) {
      const allowed = error.allowed.length === 0 ? "nobody may" : `only ${error.allowed.join(", ")} may`;
      console.log(`day ${event.at} refused, ${error.name}: ${error.message}; ${allowed}`);
    } else if (error instanceof MachineError) {
      console.log(`day ${event.at} refused, ${error.name}: ${id} ${actor}: ${error.message}`);
    } else {
      throw error;
    }
  }
}
reportThrough(30);

function describe(document: Document): void {
  const context = document.context;
  console.log(`${context.id} ${context.title}, ${money(context.amount)} by ${context.author}: ${document.path.join(" > ")}`);
  for (const entry of context.history) {
    const move = entry.from === entry.to ? entry.to : `${entry.from} -> ${entry.to}`;
    const note = entry.note === "" ? "" : `; ${entry.note}`;
    console.log(`  day ${entry.at.toString().padStart(2)} ${entry.actor} ${entry.event}: ${move}${note}`);
  }
}

const counts = new Map<DocState, number>();
let steps = 0;
for (const document of desk.all) {
  describe(document);
  counts.set(document.state, (counts.get(document.state) ?? 0) + 1);
  steps += document.context.history.length;
}
const summary = [...counts].map(([state, count]) => `${state} ${count}`).join(", ");
console.log(`${desk.all.length} documents: ${summary}; ${steps} audited steps; approvers have ${RESPONSE_DAYS} days`);
