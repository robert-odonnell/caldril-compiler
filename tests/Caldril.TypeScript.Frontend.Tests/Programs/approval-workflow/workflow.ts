import { StateMachine } from "./machine.ts";
import type { Transition } from "./machine.ts";
import type { Directory } from "./org.ts";

export type DocState = "draft" | "in-review" | "rework" | "approved" | "withdrawn" | "expired";

export type DocEvent =
  | { readonly type: "submit"; readonly by: string; readonly at: number; readonly amount?: number }
  | { readonly type: "approve"; readonly by: string; readonly at: number }
  | { readonly type: "reject"; readonly by: string; readonly at: number; readonly reason: string }
  | { readonly type: "withdraw"; readonly by: string; readonly at: number }
  | { readonly type: "timeout"; readonly at: number };

export interface AuditEntry {
  readonly at: number;
  readonly actor: string;
  readonly event: string;
  readonly from: DocState;
  readonly to: DocState;
  readonly note: string;
}

export interface DocContext {
  readonly id: string;
  readonly title: string;
  readonly author: string;
  /** In cents; a resubmission may change it. */
  amount: number;
  revision: number;
  /** The approvers of this revision in signing order; `chain[step]` is due now. */
  chain: string[];
  step: number;
  /** The last day on which the approver who is due may still act. */
  deadline: number;
  /** What the last action has to say for the audit history. */
  note: string;
  readonly history: AuditEntry[];
}

export type Document = StateMachine<DocState, DocEvent, DocContext>;

export class UnauthorizedError extends Error {
  readonly document: string;
  readonly actor: string;
  readonly allowed: ReadonlyArray<string>;

  constructor(document: string, actor: string, event: string, allowed: ReadonlyArray<string>) {
    super(`${actor} may not ${event} ${document}`);
    this.name = "UnauthorizedError";
    this.document = document;
    this.actor = actor;
    this.allowed = allowed;
  }
}

/** Days an approver has to act before the document is escalated to their manager. */
export const RESPONSE_DAYS = 5;

function buildTable(directory: Directory): Array<Transition<DocState, DocEvent, DocContext>> {
  const canSubmit = (context: DocContext, event: DocEvent): boolean => {
    const amount = event.type === "submit" ? (event.amount ?? context.amount) : context.amount;
    return amount > 0 && directory.chainFor(context.author, amount).length > 0;
  };
  const startReview = (context: DocContext, event: DocEvent): void => {
    if (event.type === "submit" && event.amount !== undefined) {
      context.amount = event.amount;
    }
    context.revision++;
    context.chain = directory.chainFor(context.author, context.amount);
    context.step = 0;
    context.deadline = event.at + RESPONSE_DAYS;
    context.note = `revision ${context.revision}, chain ${context.chain.join(" > ")}`;
  };
  const sign = (context: DocContext, event: DocEvent): void => {
    const due = context.chain[context.step];
    const behalf = event.type === "approve" && event.by !== due ? ` for ${due}` : "";
    context.step++;
    context.deadline = event.at + RESPONSE_DAYS;
    context.note = `signature ${context.step} of ${context.chain.length}${behalf}`;
  };
  const canEscalate = (context: DocContext): boolean => {
    const manager = directory.managerOf(context.chain[context.step]);
    return manager !== undefined && manager !== context.author;
  };
  const escalate = (context: DocContext, event: DocEvent): void => {
    const silent = context.chain[context.step];
    const manager = directory.managerOf(silent) ?? silent;
    context.chain[context.step] = manager;
    context.chain = context.chain.filter((name, index) => index <= context.step || name !== manager);
    context.deadline = event.at + RESPONSE_DAYS;
    context.note = `escalated from ${silent} to ${manager}`;
  };
  return [
    { from: "draft", on: "submit", to: "in-review", guard: canSubmit, action: startReview },
    { from: "rework", on: "submit", to: "in-review", guard: canSubmit, action: startReview },
    { from: "in-review", on: "approve", to: "in-review", guard: (context) => context.step < context.chain.length - 1, action: sign },
    { from: "in-review", on: "approve", to: "approved", action: sign },
    {
      from: "in-review",
      on: "reject",
      to: "rework",
      action: (context, event) => {
        context.note = event.type === "reject" ? `sent back: ${event.reason}` : "";
      },
    },
    { from: "in-review", on: "timeout", to: "in-review", guard: canEscalate, action: escalate },
    {
      from: "in-review",
      on: "timeout",
      to: "expired",
      action: (context) => {
        context.note = `nobody to escalate to above ${context.chain[context.step]}`;
      },
    },
    { from: "draft", on: "withdraw", to: "withdrawn" },
    { from: "rework", on: "withdraw", to: "withdrawn" },
    { from: "in-review", on: "withdraw", to: "withdrawn" },
  ];
}

export class ApprovalDesk {
  private readonly directory: Directory;
  private readonly table: ReadonlyArray<Transition<DocState, DocEvent, DocContext>>;
  private readonly documents = new Map<string, Document>();

  constructor(directory: Directory) {
    this.directory = directory;
    this.table = buildTable(directory);
  }

  create(id: string, title: string, amount: number, author: string): Document {
    const context: DocContext = { id, title, author, amount, revision: 0, chain: [], step: 0, deadline: 0, note: "", history: [] };
    const document = new StateMachine<DocState, DocEvent, DocContext>("draft", context, this.table);
    document.subscribe((from, to, event) => {
      const actor = event.type === "timeout" ? "clock" : event.by;
      context.history.push({ at: event.at, actor, event: event.type, from, to, note: context.note });
      context.note = "";
    });
    this.documents.set(id, document);
    return document;
  }

  get all(): Document[] {
    return [...this.documents.values()];
  }

  /**
   * Who may act on the document on `day`. The author submits and withdraws. Whoever is due
   * to sign, or their delegate while they are away, approves and rejects; a delegate who is
   * the author may not, so that nobody signs their own document.
   */
  whoCan(document: Document, type: DocEvent["type"], day: number): string[] {
    const context = document.context;
    if (type === "submit" || type === "withdraw") {
      return [context.author];
    }
    if (document.state !== "in-review" || type === "timeout") {
      return [];
    }
    const acting = this.directory.actingFor(context.chain[context.step], day);
    return acting === context.author ? [] : [acting];
  }

  /** Brings the clock to the event's day, checks the actor, and sends the event. */
  send(id: string, event: DocEvent): DocState {
    const document = this.documents.get(id);
    if (document === undefined) {
      throw new Error(`no document ${id}`);
    }
    this.advanceTo(event.at);
    if (event.type !== "timeout" && document.enabled.includes(event.type)) {
      const allowed = this.whoCan(document, event.type, event.at);
      if (!allowed.includes(event.by)) {
        throw new UnauthorizedError(id, event.by, event.type, allowed);
      }
    }
    return document.send(event);
  }

  /** Fires the timeouts of every review whose approver let the deadline pass before `day`. */
  advanceTo(day: number): void {
    for (const document of this.documents.values()) {
      while (document.state === "in-review" && document.context.deadline < day) {
        document.send({ type: "timeout", at: document.context.deadline + 1 });
      }
    }
  }
}
