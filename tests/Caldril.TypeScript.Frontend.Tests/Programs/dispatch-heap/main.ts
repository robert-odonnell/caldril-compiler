import { Heap } from "./heap.ts";

interface Ticket {
  subject: string;
  severity: number;
  sequence: number;
}

const desk = new Heap<Ticket>((a, b) => {
  if (a.severity !== b.severity) {
    return a.severity > b.severity;
  }
  return a.sequence < b.sequence;
});

let issued = 0;
function file(subject: string, severity: number): void {
  desk.put({ subject, severity, sequence: ++issued });
  console.log(`filed ${issued}: ${subject} (${desk.size} open)`);
}

function handle(): void {
  const next = desk.take();
  if (next === undefined) {
    console.log("desk clear");
    return;
  }
  console.log(`handle #${next.sequence} severity ${next.severity}: ${next.subject}`);
}

file("lights", 2);
file("lift", 4);
file("leak", 4);
handle();
file("sign", 1);
file("spill", 5);
file("door", 2);
while (desk.size > 0) {
  handle();
}
handle();
