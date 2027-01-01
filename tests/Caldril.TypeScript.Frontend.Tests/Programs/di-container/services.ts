import { token } from "./container.ts";
import type { Disposable } from "./container.ts";

export interface Config {
  readonly environment: string;
  readonly retries: number;
  readonly currency: string;
}

export interface Logger {
  log(message: string): void;
  readonly lines: readonly string[];
}

export class MemoryLogger implements Logger {
  readonly lines: string[] = [];
  private readonly prefix: string;

  constructor(prefix: string) {
    this.prefix = prefix;
  }

  log(message: string): void {
    this.lines.push(this.prefix + message);
  }
}

export interface Clock {
  now(): number;
}

export class FakeClock implements Clock {
  private time: number;

  constructor(start: number) {
    this.time = start;
  }

  now(): number {
    this.time += 5;
    return this.time;
  }
}

export class Database implements Disposable {
  private readonly rows = new Map<string, number>();
  private open = true;
  private readonly logger: Logger;
  queries = 0;

  constructor(logger: Logger, environment: string) {
    this.logger = logger;
    logger.log("database opened for " + environment);
  }

  get(key: string): number {
    this.requireOpen();
    this.queries++;
    return this.rows.get(key) ?? 0;
  }

  put(key: string, value: number): void {
    this.requireOpen();
    this.queries++;
    this.rows.set(key, value);
  }

  private requireOpen(): void {
    if (!this.open) {
      throw new Error("the database is closed");
    }
  }

  dispose(): void {
    this.open = false;
    this.logger.log("database closed after " + String(this.queries) + " queries");
  }
}

let nextRequest = 1;

export class RequestContext implements Disposable {
  readonly id: number;
  readonly startedAt: number;
  private readonly logger: Logger;

  constructor(logger: Logger, clock: Clock) {
    this.id = nextRequest++;
    this.startedAt = clock.now();
    this.logger = logger;
    logger.log("request " + String(this.id) + " began at " + String(this.startedAt));
  }

  dispose(): void {
    this.logger.log("request " + String(this.id) + " ended");
  }
}

export class AccountRepository {
  private readonly database: Database;

  constructor(database: Database) {
    this.database = database;
  }

  balance(account: string): number {
    return this.database.get("balance:" + account);
  }

  setBalance(account: string, cents: number): void {
    this.database.put("balance:" + account, cents);
  }
}

export class PaymentService {
  private readonly accounts: AccountRepository;
  private readonly logger: Logger;
  private readonly context: RequestContext;
  private readonly config: Config;

  constructor(accounts: AccountRepository, logger: Logger, context: RequestContext, config: Config) {
    this.accounts = accounts;
    this.logger = logger;
    this.context = context;
    this.config = config;
  }

  pay(from: string, to: string, cents: number): boolean {
    const available = this.accounts.balance(from);
    if (cents > available) {
      this.logger.log(
        "request " + String(this.context.id) + ": " + from + " cannot pay " + String(cents) + " " + this.config.currency,
      );
      return false;
    }
    this.accounts.setBalance(from, available - cents);
    this.accounts.setBalance(to, this.accounts.balance(to) + cents);
    this.logger.log(
      "request " + String(this.context.id) + ": " + from + " paid " + to + " " + String(cents) + " " + this.config.currency,
    );
    return true;
  }
}

export class IdGenerator {
  private static issued = 0;
  readonly serial: number;

  constructor() {
    this.serial = ++IdGenerator.issued;
  }
}

export const CONFIG = token<Config>("config");
export const LOGGER = token<Logger>("logger");
export const CLOCK = token<Clock>("clock");
export const DATABASE = token<Database>("database");
export const ACCOUNTS = token<AccountRepository>("accounts");
export const REQUEST = token<RequestContext>("request");
export const PAYMENTS = token<PaymentService>("payments");
export const IDS = token<IdGenerator>("ids");
export const MAILER = token<{ send(to: string): string }>("mailer");
