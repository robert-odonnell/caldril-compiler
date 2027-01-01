import type { Endpoint } from "./endpoint.ts";
import type { Link } from "./link.ts";

// Hosts on one link, stepped a tick at a time: arrivals first, then every host's timers.
export class Simulation {
  private readonly link: Link;
  private readonly hosts = new Map<string, Endpoint>();
  private tick = 0;

  constructor(link: Link, hosts: readonly Endpoint[]) {
    this.link = link;
    for (const host of hosts) {
      this.attach(host);
    }
  }

  get now(): number {
    return this.tick;
  }

  // Puts a host on the link, in place of one of the same name: a host that restarted.
  attach(host: Endpoint): void {
    this.hosts.set(host.name, host);
  }

  step(): void {
    for (const segment of this.link.arrivals(this.tick)) {
      const target = this.hosts.get(segment.target);
      if (target !== undefined) {
        target.receive(segment, this.tick);
        this.flush(target);
      }
    }
    for (const host of this.hosts.values()) {
      host.tick(this.tick);
      this.flush(host);
    }
    this.tick++;
  }

  // Calls `script` before each tick until it says the scenario is over, or `limit` ticks have passed.
  run(script: (simulation: Simulation) => boolean, limit: number): void {
    while (this.tick < limit && !script(this)) {
      this.step();
    }
  }

  private flush(host: Endpoint): void {
    for (const outgoing of host.takeOutbox()) {
      this.link.transmit(outgoing, this.tick);
    }
  }
}

export interface Conversation {
  readonly clientData: string;
  readonly serverData: string;
  readonly closer: "client" | "server" | "both";
}

// The applications: open, send once the connection is up, close when all is acknowledged
// (the closer) or when the peer has closed (the other side).
export function converse(client: Endpoint, server: Endpoint, plan: Conversation): (simulation: Simulation) => boolean {
  let clientSent = false;
  let serverSent = false;
  return (simulation) => {
    if (simulation.now === 0) {
      server.listen();
      client.connect(0);
      return false;
    }
    if (!clientSent && client.writable) {
      client.send(plan.clientData);
      clientSent = true;
    }
    if (!serverSent && server.writable) {
      server.send(plan.serverData);
      serverSent = true;
    }
    const quiet = clientSent && serverSent && client.drained && server.drained;
    const clientTurn = plan.closer === "server" ? client.state === "CLOSE_WAIT" : client.state === "ESTABLISHED";
    const serverTurn = plan.closer === "client" ? server.state === "CLOSE_WAIT" : server.state === "ESTABLISHED";
    if (quiet && clientTurn) client.close();
    if (quiet && serverTurn) server.close();
    return client.state === "CLOSED" && server.state === "CLOSED";
  };
}
