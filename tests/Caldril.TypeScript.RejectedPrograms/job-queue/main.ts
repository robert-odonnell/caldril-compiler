import { VirtualClock } from "Queue/clock.ts";
import { exponential, PermanentError, type Job } from "Queue/job.ts";
import { Queue } from "Queue/queue.ts";

type Jobs = {
  email: { to: string; subject: string };
  resize: { image: string; widths: number[] };
  report: { month: number };
};

const clock = new VirtualClock();
const sent: string[] = [];

const queue = new Queue<Jobs>(
  {
    async email({ to, subject }, { attempt }) {
      await clock.sleep(10);
      if (!to.includes("@")) throw new PermanentError(`bad address ${to}`);
      if (to.startsWith("slow") && attempt < 3) throw new Error("timeout");
      sent.push(`${to}: ${subject}`);
    },
    async resize({ image, widths }, { progress }) {
      const files: string[] = [];
      for (const width of widths) {
        await clock.sleep(50);
        files.push(`${image}@${width}`);
        progress(`${files.length}/${widths.length}`);
      }
      return files;
    },
    report: ({ month }) => {
      if (month > 12) throw `no month ${month}`;
      return { month, total: month * 100 };
    },
  },
  { clock, attempts: 3, backoff: exponential(100, 150) },
);

const stamp = (job: Job, text: string) => console.log(`${String(clock.now()).padStart(4)} #${job.id} ${job.name} ${text}`);

queue
  .on("started", (job, attempt) => stamp(job, attempt === 1 ? "started" : `attempt ${attempt}`))
  .on("progress", stamp)
  .on("retrying", (job, inMs, { message }) => stamp(job, `failed (${message}), again in ${inMs}`))
  .on("finished", job => stamp(job, describe(job)));

function describe({ state }: Job): string {
  switch (state.type) {
    case "waiting":
      return `waits until ${state.runAt}`;
    case "running":
      return `runs, attempt ${state.attempt}`;
    case "done":
      return `done after ${state.attempts}: ${JSON.stringify(state.result) ?? "-"}`;
    case "failed":
      return `gave up: ${state.errors.join(" / ")}`;
  }
}

const first = queue.add("resize", { image: "cat.png", widths: [100, 200] });
queue.add("email", { to: "ann@example.com", subject: "Welcome" });
queue.add("email", { to: "slow@example.com", subject: "Digest" }, { priority: 5 });
queue.add("email", { to: "nobody", subject: "Hi" });
const late = queue.add("report", { month: 3 }, { delay: 500 });
queue.add("report", { month: 13 }, { delay: 500, priority: 1 });
console.log(describe(late), first.payload.widths.length, late.payload.month);

const counts = await clock.run(queue.drain());
console.log([...counts].map(([state, n]) => `${state}=${n}`).join(" "));
console.log(sent.join("; "));
console.log(describe(first));
