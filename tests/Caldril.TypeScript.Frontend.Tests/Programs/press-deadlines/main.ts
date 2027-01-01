import { PriorityQueue } from "./heap.ts";
import { Calendar } from "./calendar.ts";

interface Job {
  name: string;
  release: number;
  due: number;
  minutes: number;
  paper: string;
}

interface Press {
  name: string;
  paper: string;
  available: number;
}

const jobs: Job[] = [
  { name: "postcards", release: 0, due: 9, minutes: 4, paper: "card" },
  { name: "flyers", release: 0, due: 5, minutes: 2, paper: "thin" },
  { name: "guide", release: 1, due: 12, minutes: 5, paper: "thin" },
  { name: "covers", release: 2, due: 6, minutes: 2, paper: "card" },
  { name: "tickets", release: 4, due: 9, minutes: 3, paper: "card" },
  { name: "inserts", release: 8, due: 11, minutes: 2, paper: "thin" },
  { name: "menu", release: 9, due: 18, minutes: 4, paper: "card" },
  { name: "proof", release: 17, due: 21, minutes: 1, paper: "thin" },
];

function run(maintenance: Calendar, presses: Press[]): void {
  const workloads = new Map<
    string,
    { setup: number; running: number; jobs: number }
  >();
  const ready = new PriorityQueue<Job>((a, b) => a.due - b.due);
  const arrivals = jobs.slice().sort((a, b) => a.release - b.release);
  let minute = 0,
    index = 0,
    count = 0,
    tardy = 0;
  while (count < jobs.length) {
    while (index < arrivals.length && arrivals[index].release <= minute)
      ready.push(arrivals[index++]);
    for (const press of presses) {
      if (press.available > minute) continue;
      const blocked: Job[] = [];
      while (!ready.isEmpty()) {
        const job = ready.pop()!;
        const change = press.paper === job.paper ? 0 : 1;
        const end = minute + job.minutes + change;
        if (maintenance.rooms(minute, end).includes(press.name)) {
          blocked.push(job);
          continue;
        }
        const usage = workloads.get(press.name) ?? {
          setup: 0,
          running: 0,
          jobs: 0,
        };
        usage.setup += change;
        usage.running += job.minutes;
        usage.jobs++;
        workloads.set(press.name, usage);
        press.available = end;
        press.paper = job.paper;
        count++;
        const late = Math.max(0, end - job.due);
        tardy += late;
        console.log(
          `${minute}-${end} ${press.name}: ${job.name}, setup ${change}, late ${late}`,
        );
        break;
      }
      ready.push(...blocked);
    }
    minute++;
  }
  const last = Math.max(...presses.map((p) => p.available));
  for (const [name, usage] of workloads) {
    const idle = last - usage.setup - usage.running;
    console.log(
      `${name}: ${usage.jobs} jobs, ${usage.running} printing, ${usage.setup} setup, ${idle} idle`,
    );
  }
  console.log(
    `last sheet ${Math.max(...presses.map((p) => p.available))}, total late ${tardy}`,
  );
}

function presses(): Press[] {
  return [
    { name: "small", paper: "thin", available: 0 },
    { name: "wide", paper: "card", available: 0 },
  ];
}

const downtime = new Calendar();

console.log("regular shift");
run(downtime, presses());
downtime.book("small", 2, 6);
downtime.book("wide", 10, 13);
console.log("service shift");
run(downtime, presses());
