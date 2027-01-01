interface Job {
  id: string;
  arrival: number;
  priority: number;
  duration: number;
}

interface Waiting {
  job: Job;
  remaining: number;
  waited: number;
}

// One unit of work fits in each tick. A job gains priority for every two
// ticks spent waiting, so a long queue of rush jobs cannot starve it.
function schedule(input: Job[]): void {
  for (const job of input) {
    if (!Number.isInteger(job.arrival) || job.arrival < 0 ||
        !Number.isInteger(job.duration) || job.duration <= 0) {
      throw new Error(`invalid timing for ${job.id}`);
    }
  }
  const arrivals = [...input].sort((a, b) => a.arrival - b.arrival);
  const ready: Waiting[] = [];
  const completion: string[] = [];
  let cursor = 0;
  let tick = 0;
  let maxWait = 0;
  let idle = 0;

  while (cursor < arrivals.length || ready.length > 0) {
    while (cursor < arrivals.length && arrivals[cursor].arrival === tick) {
      const job = arrivals[cursor++];
      ready.push({ job, waited: 0, remaining: job.duration });
      console.log(`  + ${job.id} at ${tick} priority ${job.priority}`);
    }
    if (ready.length === 0) {
      const next = arrivals[cursor].arrival;
      console.log(`idle ${tick}..${next}`);
      idle += next - tick;
      tick = next;
      continue;
    }

    let chosen = 0;
    let best = -Infinity;
    for (let i = 0; i < ready.length; i++) {
      const { job, waited } = ready[i];
      const score = job.priority + Math.floor(waited / 2);
      if (score > best) {
        best = score;
        chosen = i;
      }
    }

    const active = ready[chosen];
    active.remaining--;
    console.log(`${tick}: ${active.job.id} score ${best}, left ${active.remaining}`);
    for (let i = 0; i < ready.length; i++) {
      if (i !== chosen) ready[i].waited++;
    }
    tick++;
    if (active.remaining === 0) {
      ready.splice(chosen, 1);
      completion.push(active.job.id);
      maxWait = Math.max(active.waited, maxWait);
      console.log(`  done ${active.job.id} at ${tick}, waited ${active.waited}`);
    }
  }
  console.log(`completion: ${completion.join(", ")}`);
  console.log(`elapsed ${tick}, idle ${idle}, longest wait ${maxWait}`);
}

const shift: Job[] = [
  { id: "jig", arrival: 0, priority: 1, duration: 4 },
  { id: "bolt", arrival: 1, priority: 3, duration: 2 },
  { id: "cap", arrival: 1, priority: 3, duration: 2 },
  { id: "pin", arrival: 3, priority: 4, duration: 3 },
  { id: "nut", arrival: 15, priority: 1, duration: 1 },
];
schedule(shift);

console.log("short shift");
schedule([
  { id: "blue", arrival: 3, priority: 1, duration: 2 },
  { id: "red", arrival: 3, priority: 1, duration: 1 },
]);

try {
  schedule([{ id: "test", arrival: 0, priority: 1, duration: 0 }]);
} catch (error) {
  if (!(error instanceof Error)) throw error;
  console.log(error.message);
}
