import type { Disposable } from "Injection/container.ts";

export interface Clock {
  now(): number;
}

export class FakeClock implements Clock {
  #time = 1_000;
  now(): number {
    return (this.#time += 5);
  }
}

export interface Database {
  query(sql: string, ...args: (string | number)[]): Promise<Record<string, string | number>[]>;
  readonly queries: number;
}

export class MemoryDatabase implements Database {
  queries = 0;
  private readonly rows = [
    { id: 1, user: "ada", total: 120 },
    { id: 2, user: "bob", total: 75.5 },
    { id: 3, user: "ada", total: 30 },
  ];

  async query(_sql: string, ...args: (string | number)[]): Promise<Record<string, string | number>[]> {
    this.queries++;
    return this.rows.filter(row => args.length === 0 || args.includes(row.user)).map(row => ({ ...row }));
  }
}

export class UserSession {
  constructor(readonly requestId: string, readonly user: string) {}
}

export class AuditLog implements Disposable {
  readonly entries: { at: number; text: string }[] = [];
  constructor(private readonly clock: Clock, private readonly session: UserSession) {}

  write(text: string): void {
    this.entries.push({ at: this.clock.now(), text: `[${this.session.requestId}] ${this.session.user}: ${text}` });
  }

  dispose(): void {
    for (const { at, text } of this.entries) console.log(`  audit ${at} ${text}`);
  }
}

export interface Mailer {
  send(to: string, subject: string): void;
}

export class OrderService {
  constructor(private readonly database: Database, private readonly session: UserSession, private readonly audit: AuditLog) {}

  async totals(): Promise<{ count: number; sum: number }> {
    const rows = await this.database.query("select * from orders where user = ?", this.session.user);
    this.audit.write(`read ${rows.length} orders`);
    return { count: rows.length, sum: rows.reduce((sum, row) => sum + Number(row.total), 0) };
  }
}
