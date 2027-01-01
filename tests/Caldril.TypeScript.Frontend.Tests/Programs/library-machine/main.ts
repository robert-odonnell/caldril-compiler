import { InvalidTransitionError, Machine, reachable, type MachineConfig } from "./machine";

type DoorState = "open" | "closed" | "locked" | "alarm" | "broken" | "painted";
type DoorEvent = "open" | "close" | "lock" | "unlock" | "break";
interface Door { code: string; tried: string; count: number; log: string[] }

const door: MachineConfig<DoorState, DoorEvent, Door> = {
  id: "door",
  initial: "closed",
  table: [
    { from: "open", on: "close", to: "closed" },
    { from: "open", on: "break", to: "broken" },
    { from: "closed", on: "open", to: "open" },
    { from: "closed", on: "lock", to: "locked", action: (d) => { d.log.push("click"); } },
    { from: "closed", on: "break", to: "broken" },
    { from: "locked", on: "unlock", to: "closed", guard: (d) => d.tried === d.code, action: (d) => { d.log.push("clack"); } },
    { from: "locked", on: "unlock", to: "alarm", guard: (d) => d.tried.length > 6 },
  ],
  hooks: [
    { state: "open", entry: (d) => { d.count += 1; } },
    { state: "locked", exit: (d) => { d.log.push("leaving locked"); } },
    { state: "alarm", entry: (d) => { d.log.push("ringing"); } },
  ],
};

const front = new Machine<DoorState, DoorEvent, Door>(door, { code: "1234", tried: "", count: 0, log: [] });
const sub = front.subscribe(({ from, to, event }) => console.log(`${from} --${event}--> ${to}`));
front.send("open");
front.send("close");
console.log(front.state, front.events().join(), front.can("unlock"));
front.send("lock");
try {
  front.send("unlock");
} catch (error) {
  if (!(error instanceof InvalidTransitionError)) throw error;
  console.log(error.name, error.message, error.state, error.event);
}
front.context.tried = "1234";
console.log(front.send("unlock"), front.context.log.join(", "));
sub.unsubscribe();
front.send("break");
console.log(front.done, front.matches("open", "broken"), front.events().length, front.context.count);
console.log(front.history.map((change) => change.event).join(","));

const back = new Machine<DoorState, DoorEvent, Door>(door, { code: "9", tried: "guess-guess", count: 0, log: [] });
for (const event of ["lock", "unlock"] as const) back.send(event);
console.log(back.state, back.context.log.join(", "));
console.log([...reachable(door)].sort().join(" "));

const light = new Machine(
  {
    id: "light",
    initial: "red",
    table: [{ from: "red", on: "tick", to: "green" }, { from: "green", on: "tick", to: "amber" }, { from: "amber", on: "tick", to: "red" }],
  },
  { ticks: 0 },
);
light.subscribe(() => { light.context.ticks++; });
const seen = Array.from({ length: 5 }, () => light.send("tick"));
console.log(seen.join(" "), light.context.ticks);
