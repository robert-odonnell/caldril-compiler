import { Endpoint, WINDOW } from "./endpoint.ts";
import { TransportError } from "./errors.ts";
import { Link, random } from "./link.ts";
import type { FaultPlan } from "./link.ts";
import { converse, Simulation } from "./simulation.ts";
import type { Conversation } from "./simulation.ts";

interface Net {
  readonly client: Endpoint;
  readonly server: Endpoint;
  readonly link: Link;
  readonly simulation: Simulation;
}

function net(plan: FaultPlan): Net {
  const client = new Endpoint("A", "B", 100);
  const server = new Endpoint("B", "A", 300);
  const link = new Link(plan, 1);
  return { client, server, link, simulation: new Simulation(link, [client, server]) };
}

function exchange(plan: FaultPlan, conversation: Conversation): Net {
  const hosts = net(plan);
  hosts.simulation.run(converse(hosts.client, hosts.server, conversation), 400);
  return hosts;
}

// Loses the n-th segment sent in a direction ("A>B"), counting from 1.
function losing(direction: string, ordinal: number): FaultPlan {
  return (d, n) => (d === direction && n === ordinal ? { kind: "drop" } : { kind: "pass" });
}

function show(lines: readonly string[]): void {
  for (const line of lines) {
    console.log("  " + line);
  }
}

// Two lines: what crossed the link, and whether each side got the other's bytes.
function report(name: string, conversation: Conversation, { client, server, link, simulation }: Net): void {
  const intact = server.received === conversation.clientData && client.received === conversation.serverData;
  console.log(
    `${name}: ${link.sent} segments, ${link.dropped} lost, ${link.duplicated} duplicated, ${link.delayed} delayed; ` +
      `retransmissions A=${client.retransmissions} B=${server.retransmissions}; ${simulation.now} ticks`,
  );
  console.log(
    `  B got ${server.received.length}/${conversation.clientData.length} bytes, ` +
      `A got ${client.received.length}/${conversation.serverData.length}, intact=${intact}, ` +
      `sequence space A=${client.sequenceUsed} B=${server.sequenceUsed}, ends ${client.state}/${server.state}`,
  );
}

function attempt(label: string, action: () => void): void {
  try {
    action();
    console.log(`${label}: accepted`);
  } catch (error) {
    if (!(error instanceof TransportError)) throw new Error(`${label}: unexpected failure`);
    console.log(`${label}: ${error.name} (${error.endpoint} in ${error.state}): ${error.message}`);
  }
}

const none: FaultPlan = () => ({ kind: "pass" });
const alphabet = "abcdefghijklmnopqrstuvwxyz";
const short: Conversation = { clientData: "PING-001", serverData: "PONG", closer: "client" };
const long: Conversation = {
  clientData: alphabet.repeat(3).slice(0, 64),
  serverData: alphabet.toUpperCase().repeat(2).slice(0, 40),
  closer: "client",
};

console.log("-- a clean link: handshake, 8 bytes one way and 4 the other, A closes");
const clean = exchange(none, short);
show(clean.link.trace);
show([`A: ${clean.client.path}`, `B: ${clean.server.path}`]);
report("clean", short, clean);

const lossy = exchange(random(2024, 150, 60, 0), long);
report("15% lost, 6% duplicated", long, lossy);
const reordered = exchange(random(77, 0, 0, 200), long);
report("20% delayed", long, reordered);
console.log(
  `  held back for a gap: ${reordered.server.heldBack} segments at B, ${reordered.client.heldBack} at A; ` +
    `most in flight ${reordered.client.peakInFlight} of a window of ${WINDOW}`,
);

console.log("-- the handshake's last ACK is lost: B repeats its SYN,ACK");
const lateOpen = exchange(losing("A>B", 2), { clientData: "", serverData: "HI", closer: "server" });
show(lateOpen.link.trace.slice(2, 5));

console.log("-- the teardown's last ACK is lost: B repeats its FIN, and A answers from TIME_WAIT");
const lateClose = exchange(losing("A>B", 7), short);
show(lateClose.link.trace.slice(lateClose.link.trace.findIndex((line) => line.includes("FIN"))));
report("lost final ACK", short, lateClose);

console.log("-- B closes first; then both close at once");
const passive = exchange(none, { ...short, closer: "server" });
show([`A: ${passive.client.path}`, `B: ${passive.server.path}`]);
const crossed = exchange(none, { ...short, closer: "both" });
show([`A: ${crossed.client.path}`, `B: ${crossed.server.path}`]);
report("simultaneous close", short, crossed);

console.log("-- a segment that fits no connection is answered with a reset");
const refused = net(none);
refused.client.connect(0);
refused.simulation.run(() => refused.client.state === "CLOSED", 50);
show([refused.link.trace.join(" | "), `A: ${refused.client.path}`]);
attempt("  send after the refusal", () => refused.client.send("x"));
// B restarts and has forgotten the connection; A still believes in it.
const halfOpen = net(none);
halfOpen.server.listen();
halfOpen.client.connect(0);
halfOpen.simulation.run(() => halfOpen.client.writable && halfOpen.server.writable, 50);
const restarted = new Endpoint("B", "A", 900);
restarted.listen();
halfOpen.simulation.attach(restarted);
halfOpen.client.send("DATA");
halfOpen.simulation.run(() => halfOpen.client.state === "CLOSED", 50);
show([halfOpen.link.trace.slice(3).join(" | "), `A: ${halfOpen.client.path}; B stays in ${restarted.state}`]);
attempt("  send after the reset", () => halfOpen.client.send("x"));

console.log("-- a peer that never answers, and what the API refuses");
const silent = net(random(1, 1000, 0, 0));
silent.client.connect(0);
silent.simulation.run(() => silent.client.state === "CLOSED", 200);
const sentAt = silent.link.trace.map((line) => line.slice(2, 4).trim());
console.log(`  SYN sent at t = ${sentAt.join(", ")}; A gave up at t = ${silent.simulation.now - 1}`);
attempt("  send after giving up", () => silent.client.send("x"));
const api = net(none);
attempt("send before connect", () => api.client.send("early"));
api.server.listen();
api.client.connect(0);
attempt("send during the handshake", () => api.client.send("early"));
attempt("connect twice", () => api.client.connect(0));
api.simulation.run(() => api.client.writable && api.server.writable, 50);
attempt("send when established", () => api.client.send("on time"));
api.client.close();
attempt("send after close", () => api.client.send("late"));
api.simulation.run(() => api.client.state === "CLOSED", 50);
console.log(`B received "${api.server.received}", is in ${api.server.state} and may still send: ${api.server.writable}`);
