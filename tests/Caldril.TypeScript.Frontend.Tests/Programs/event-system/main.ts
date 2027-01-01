import { ChatEvents, TopicBus, type User } from "./bus.ts";

const events = new ChatEvents();
const log: string[] = [];
const online = new Set<string>();

events.joined.on((user) => {
  online.add(user.name);
  log.push(`+ ${user.name}`);
});
events.left.on((user) => {
  online.delete(user.name);
  log.push(`- ${user.name}`);
});

let messageCount = 0;
const stopCounting = events.message.on(() => {
  messageCount++;
});
events.message.on((m) => log.push(`${m.from.name}: ${m.text}`));
events.message.on((m) => {
  if (m.text.includes("!")) {
    log.push(`  (loud message from ${m.from.name})`);
  }
}, 10);
events.message.once((m) => log.push(`  first message ever was "${m.text}"`));
events.error.on((e) => log.push(`error: ${e.message}`));

const ada: User = { id: 1, name: "Ada" };
const linus: User = { id: 2, name: "Linus" };

events.joined.emit(ada);
events.joined.emit(linus);
events.message.emit({ from: ada, text: "hello" });
events.message.emit({ from: linus, text: "hi Ada!" });
stopCounting();
events.message.emit({ from: ada, text: "bye" });
events.left.emit(ada);
events.error.emit(new Error("connection reset"));

for (const line of log) {
  console.log(line);
}
console.log(`messages counted: ${messageCount}, listeners on message: ${events.message.listenerCount}`);
console.log(`online: ${[...online].join(", ")}`);

const bus = new TopicBus();
const received: string[] = [];
bus.topic("build").on((data) => received.push(`build:${data}`));
const unsubscribeAll = bus.onAny(({ topic, data }) => received.push(`*${topic}=${data}`));
const deploy = bus.topic("deploy");
const stopDeploy = deploy.on((data) => {
  received.push(`deploy:${data}`);
  if (data === "prod") {
    stopDeploy();
  }
});

console.log(`publish build started: ${bus.publish("build", "started")} deliveries`);
console.log(`publish deploy staging: ${bus.publish("deploy", "staging")} deliveries`);
console.log(`publish deploy prod: ${bus.publish("deploy", "prod")} deliveries`);
console.log(`publish deploy again: ${bus.publish("deploy", "again")} deliveries`);
unsubscribeAll();
console.log(`publish unknown: ${bus.publish("unknown", "x")} deliveries`);
console.log(received.join(" | "));

const chain = events.message;
chain.clear();
const order: number[] = [];
chain.on(() => order.push(1));
chain.on(() => order.push(2), 5);
chain.on(() => {
  order.push(3);
  chain.on(() => order.push(4));
});
chain.emit({ from: ada, text: "x" });
chain.emit({ from: ada, text: "y" });
console.log(`listener order: ${order.join(",")}`);
