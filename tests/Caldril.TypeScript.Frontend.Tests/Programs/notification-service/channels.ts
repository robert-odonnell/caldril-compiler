export interface Recipient {
  readonly name: string;
  readonly email?: string;
  readonly phone?: string;
}

export interface Message {
  readonly to: Recipient;
  readonly subject: string;
  readonly text: string;
}

export class DeliveryError extends Error {
  constructor(message: string, public readonly permanent = false, options?: ErrorOptions) {
    super(message, options);
    this.name = "DeliveryError";
  }
}

export interface Channel {
  readonly kind: "email" | "sms";
  accepts(recipient: Recipient): boolean;
  send(message: Message): Promise<string>;
}

export class EmailChannel implements Channel {
  readonly kind = "email";
  #sent = 0;
  constructor(private readonly failures: Map<string, number>) {}

  accepts = ({ email }: Recipient) => email !== undefined;

  async send({ to, subject, text }: Message) {
    const left = this.failures.get(to.name) ?? 0;
    if (left > 0) {
      this.failures.set(to.name, left - 1);
      throw new DeliveryError(`mail server busy for ${to.email}`, left === Infinity);
    }
    console.log(`  mail ${to.email}: ${subject} | ${text}`);
    return `mail-${++this.#sent}`;
  }
}

export class SmsChannel implements Channel {
  readonly kind = "sms";
  accepts(recipient: Recipient): boolean {
    return (recipient.phone ?? "") !== "";
  }

  async send(message: Message): Promise<string> {
    const text = message.text.length > 30 ? `${message.text.slice(0, 27)}...` : message.text;
    const { phone } = message.to;
    if (phone === undefined || phone === "") throw new DeliveryError("no phone", true);
    console.log(`  text ${phone}: ${text}`);
    return `sms-${phone.slice(-2)}`;
  }
}
