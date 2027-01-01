import { isDigits } from "./records.ts";
import type { EnrichedRow, Located, OrderRow, RawRecord, Reject } from "./records.ts";

export interface StageOutput<Out> {
  readonly passed: Out[];
  readonly rejected: Reject[];
}

// One step of the pipeline: it takes the rows a page produced so far and hands on
// those that pass, with a reason for each one that does not.
export interface Stage<In extends Located, Out> {
  readonly name: string;
  run(items: readonly In[]): Promise<StageOutput<Out>>;
}

// Two stages run one after the other are a stage.
export class Chain<A extends Located, B extends Located, C> implements Stage<A, C> {
  readonly name: string;
  private readonly head: Stage<A, B>;
  private readonly tail: Stage<B, C>;

  constructor(head: Stage<A, B>, tail: Stage<B, C>) {
    this.name = `${head.name} > ${tail.name}`;
    this.head = head;
    this.tail = tail;
  }

  async run(items: readonly A[]): Promise<StageOutput<C>> {
    const first = await this.head.run(items);
    const second = await this.tail.run(first.passed);
    return { passed: second.passed, rejected: [...first.rejected, ...second.rejected] };
  }
}

type Parsed<T> = { readonly ok: true; readonly value: T } | { readonly ok: false; readonly reason: string };

// "229.00" is 22900 cents: digits, a point, exactly two digits.
function parseCents(text: string): number | undefined {
  const parts = text.split(".");
  if (parts.length !== 2 || !isDigits(parts[0]) || parts[1].length !== 2 || !isDigits(parts[1])) {
    return undefined;
  }
  return Number(parts[0]) * 100 + Number(parts[1]);
}

export function parseOrder(record: RawRecord): Parsed<OrderRow> {
  const fields = record.text.split("|").map((field) => field.trim());
  if (fields.length !== 5) {
    return { ok: false, reason: `expected 5 fields, found ${fields.length}` };
  }
  const [id, customer, sku, quantityText, priceText] = fields;
  if (!id.startsWith("O-") || !isDigits(id.slice(2))) {
    return { ok: false, reason: `order id '${id}' is not O-<digits>` };
  }
  if (sku.length !== 7 || sku[3] !== "-" || sku.toUpperCase() !== sku || !isDigits(sku.slice(4))) {
    return { ok: false, reason: `sku '${sku}' is not AAA-999` };
  }
  if (!isDigits(quantityText)) {
    return { ok: false, reason: `quantity '${quantityText}' is not a whole number` };
  }
  const quantity = Number(quantityText);
  if (quantity === 0) {
    return { ok: false, reason: "quantity must be positive" };
  }
  const unitCents = parseCents(priceText);
  if (unitCents === undefined) {
    return { ok: false, reason: `price '${priceText}' is not <digits>.<2 digits>` };
  }
  return { ok: true, value: { line: record.line, id, customer, sku, quantity, unitCents } };
}

export class ParseStage implements Stage<RawRecord, OrderRow> {
  readonly name = "parse";

  async run(items: readonly RawRecord[]): Promise<StageOutput<OrderRow>> {
    const passed: OrderRow[] = [];
    const rejected: Reject[] = [];
    for (const record of items) {
      const parsed = parseOrder(record);
      if (parsed.ok) {
        passed.push(parsed.value);
      } else {
        rejected.push({ line: record.line, stage: this.name, cause: "invalid", reason: parsed.reason });
      }
    }
    return { passed, rejected };
  }
}

// The remote customer service: a customer's sales region, if the customer is known.
// It keeps no state of its own, so the partitions can share it.
export class CustomerDirectory {
  private readonly regions: ReadonlyMap<string, string>;

  constructor(regions: ReadonlyMap<string, string>) {
    this.regions = regions;
  }

  async lookup(customer: string): Promise<string | undefined> {
    return this.regions.get(customer);
  }
}

// Adds the customer's region. Each customer is asked for once: answers are
// cached, and so is the fact that a customer is unknown.
export class EnrichStage implements Stage<OrderRow, EnrichedRow> {
  readonly name = "enrich";
  private readonly directory: CustomerDirectory;
  private readonly known = new Map<string, string>();
  private readonly unknown = new Set<string>();
  lookups = 0;
  cacheHits = 0;

  constructor(directory: CustomerDirectory) {
    this.directory = directory;
  }

  private async resolve(id: string): Promise<string | undefined> {
    const cached = this.known.get(id);
    if (cached !== undefined || this.unknown.has(id)) {
      this.cacheHits++;
      return cached;
    }
    this.lookups++;
    const found = await this.directory.lookup(id);
    if (found === undefined) {
      this.unknown.add(id);
    } else {
      this.known.set(id, found);
    }
    return found;
  }

  async run(items: readonly OrderRow[]): Promise<StageOutput<EnrichedRow>> {
    const passed: EnrichedRow[] = [];
    const rejected: Reject[] = [];
    for (const row of items) {
      const region = await this.resolve(row.customer);
      if (region === undefined) {
        rejected.push({ line: row.line, stage: this.name, cause: "invalid", reason: `unknown customer ${row.customer}` });
      } else {
        passed.push({ ...row, region, totalCents: row.quantity * row.unitCents });
      }
    }
    return { passed, rejected };
  }
}
