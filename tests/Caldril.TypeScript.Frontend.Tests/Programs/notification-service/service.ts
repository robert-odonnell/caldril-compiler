import type { EventBus } from "./bus.ts";
import { retry, type RetryPolicy } from "./retry.ts";
import type { Data, Template } from "./template.ts";
import { DeliveryError, type Channel, type Recipient } from "./channels.ts";

export type Source = readonly Recipient[] | (() => Promise<Iterable<Recipient>>) | AsyncIterable<Recipient>;

export interface Events {
  sent: { recipient: string; channel: Channel["kind"]; receipt: string; attempts: number };
  failed: { recipient: string; reason: string; attempts: number };
  finished: Summary;
}

export interface Summary {
  readonly subject: string;
  readonly total: number;
  readonly sent: number;
  readonly failed: readonly string[];
  readonly byChannel: Readonly<Record<string, number>>;
}

async function* read(source: Source): AsyncGenerator<Recipient> {
  if (typeof source === "function") yield* await source();
  else yield* source;
}

export async function collect(...sources: Source[]): Promise<Recipient[]> {
  const byName = new Map<string, Recipient>();
  for (const source of sources) {
    for await (const recipient of read(source)) {
      const key = recipient.name.trim().toLowerCase();
      const first = byName.get(key);
      const merged: { name: string; email?: string; phone?: string } = { name: first?.name ?? recipient.name };
      if (first && "email" in first) merged.email = first.email;
      else if ("email" in recipient) merged.email = recipient.email;
      if (first && "phone" in first) merged.phone = first.phone;
      else if ("phone" in recipient) merged.phone = recipient.phone;
      byName.set(key, merged);
    }
  }
  return [...byName.values()];
}

export class Notifier {
  constructor(private readonly channels: readonly Channel[], private readonly bus: EventBus<Events>, private readonly policy: Omit<RetryPolicy, "retryIf">) {}

  async notify<T extends string>(template: Template<T>, recipients: readonly Recipient[], data: (recipient: Recipient) => Data<T>): Promise<Summary> {
    const failed: string[] = [];
    const byChannel: Record<string, number> = {};
    for (const to of recipients) {
      const channel = this.channels.find(c => c.accepts(to));
      if (!channel) {
        failed.push(to.name);
        await this.bus.emit("failed", { recipient: to.name, reason: "no channel", attempts: 0 });
        continue;
      }
      const message = { to, subject: template.subject, text: template.render(data(to)) };
      const outcome = await retry(() => channel.send(message), {
        attempts: this.policy.attempts,
        delay: this.policy.delay,
        factor: this.policy.factor,
        retryIf: e => !(e instanceof DeliveryError && e.permanent),
      });
      if (outcome.ok) {
        byChannel[channel.kind] = (byChannel[channel.kind] ?? 0) + 1;
        await this.bus.emit("sent", { recipient: to.name, channel: channel.kind, receipt: outcome.value, attempts: outcome.attempts });
      } else {
        failed.push(to.name);
        await this.bus.emit("failed", { recipient: to.name, reason: outcome.error.message, attempts: outcome.attempts });
      }
    }
    const summary = { subject: template.subject, total: recipients.length, sent: recipients.length - failed.length, failed, byChannel };
    await this.bus.emit("finished", summary);
    return summary;
  }
}
