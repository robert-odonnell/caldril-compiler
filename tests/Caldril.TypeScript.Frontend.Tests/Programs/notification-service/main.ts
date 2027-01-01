import { EventBus } from "./bus.ts";
import { sleep } from "./retry.ts";
import { template } from "./template.ts";
import { EmailChannel, SmsChannel, type Recipient } from "./channels.ts";
import { collect, Notifier, type Events } from "./service.ts";

const staff: Recipient[] = [
  { name: "Ada", email: "ada@example.com" },
  { name: "Bob", phone: "555-0142" },
];

const fromDirectory = async () => {
  await sleep(2);
  return new Set<Recipient>([{ name: "ada", phone: "555-0101" }, { name: "Cy", email: "cy@example.com" }]);
};

async function* fromFeed(): AsyncGenerator<Recipient> {
  yield { name: " Dee ", email: "dee@example.com" };
  await sleep(1);
  yield { name: "Eli" };
  yield { name: "Bob", email: undefined };
}

const recipients = await collect(staff, fromDirectory, fromFeed());
console.log(recipients.map(r => `${r.name}<${r.email ?? r.phone ?? "?"}>`).join(" "));

const bus = new EventBus<Events>();
const history: string[] = [];
bus.on("sent", ({ recipient, channel, attempts }) => { history.push(`${recipient.trim()}/${channel}/${attempts}`); });
bus.on("failed", async ({ recipient, reason, attempts }) => {
  await sleep(1);
  history.push(`${recipient.trim()} failed after ${attempts}: ${reason}`);
});
const off = bus.on("finished", ({ subject, sent, total }) => console.log(`${subject}: ${sent} of ${total}`));

const failures = new Map([["Ada", 2], ["Cy", 9], [" Dee ", Infinity]]);
const notifier = new Notifier([new EmailChannel(failures), new SmsChannel()], bus, { attempts: 3, delay: 1 });

const shipped = template("Shipped", "Hello {name}, order {order} is on its way");
const first = await notifier.notify(shipped, recipients, ({ name }) => ({ name: name.trim(), order: 1000 + name.length }));
console.log(first.failed.length, JSON.stringify(first.byChannel));
history.forEach((line, index) => console.log(`${index + 1}. ${line}`));

off();
failures.clear();
history.splice(0);
const reminder = template("Reminder", "{count} items wait");
const second = await notifier.notify(reminder, recipients.filter(r => first.failed.includes(r.name)), () => ({ count: 3 }));
console.log(JSON.stringify(second));
console.log(history.join("; "), await bus.emit("finished", second));
