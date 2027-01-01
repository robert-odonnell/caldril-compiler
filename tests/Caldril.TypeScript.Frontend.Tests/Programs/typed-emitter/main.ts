import { ChatRoom, chatEmitter } from "./chat.ts";
import type { AuditEvents, User } from "./chat.ts";
import { Emitter, forward, record } from "./emitter.ts";
import type { Listener } from "./emitter.ts";

const ada: User = { id: 1, name: "ada" };
const brook: User = { id: 2, name: "brook" };
const cole: User = { id: 3, name: "cole" };

const room = new ChatRoom("lobby");
const audit = new Emitter<AuditEvents>({ entry: [], alert: [] });
const lines: string[] = [];
const print = (text: string): void => {
  lines.push(text);
};

room.events.on("joined", ({ user, room: where }) => print("+ " + user.name + " joined " + where));
room.events.on("left", ({ user, reason }) => print("- " + user.name + " left (" + reason + ")"));
room.events.on("message", ({ from, text }) => print("  <" + from.name + "> " + text));
room.events.on("renamed", ({ user, previous }) => print("* " + previous + " is now " + user.name));
room.events.on("room-empty", (name) => print("! " + name + " is empty"));

// Mentions are noticed before the message is printed, by priority.
const mentioned = new Map<string, number>();
room.events.on(
  "message",
  ({ mentions }) => {
    for (const name of mentions) {
      mentioned.set(name, (mentioned.get(name) ?? 0) + 1);
    }
    if (mentions.length > 0) {
      print("  (mentions " + mentions.join(", ") + ")");
    }
  },
  10,
);

room.events.once("joined", ({ user }) => print("  first member: " + user.name));
const stopForwarding = forward(room.events, "left", audit, "alert", ({ user, reason }): AuditEvents["alert"] => ({
  level: reason === "quit" ? "info" : "warning",
  text: user.name + " " + reason,
}));
forward(room.events, "joined", audit, "entry", ({ user }) => "join:" + user.name);
const alerts = record(audit, "alert");
const entries = record(audit, "entry");
const messages = record(room.events, "message");

console.log("-- a session");
room.join(ada);
room.join(brook);
room.join(ada);
room.say(1, "hello @brook and @cole");
room.join(cole);
room.say(3, "hi all");
room.rename(2, "brooklyn");
room.rename(2, "brooklyn");
room.say(2, "new name, same @ person");
room.leave(3, "kicked");
room.leave(3, "quit");
for (const line of lines) {
  console.log(line);
}
console.log("members: " + room.names().join(", "));
console.log("mentions: " + Array.from(mentioned).map(([name, n]) => name + " x" + String(n)).join(", "));
console.log("messages recorded: " + String(messages.payloads.length) + ", longest " + String(Math.max(...messages.payloads.map((m) => m.text.length))));
console.log("audit entries: " + entries.payloads.join(" ") + "; alerts: " + alerts.payloads.map((a) => a.level + ":" + a.text).join(" "));

console.log("-- unsubscribing");
lines.length = 0;
stopForwarding();
messages.stop();
room.leave(1, "timeout");
room.leave(2, "quit");
for (const line of lines) {
  console.log(line);
}
console.log("alerts after forwarding stopped: " + String(alerts.payloads.length));
console.log("listeners: joined " + String(room.events.listenerCount("joined")) + ", left " + String(room.events.listenerCount("left")) + ", message " + String(room.events.listenerCount("message")));
console.log("emitted: joined " + String(room.events.emitted("joined")) + ", left " + String(room.events.emitted("left")) + ", message " + String(room.events.emitted("message")) + ", tick " + String(room.events.emitted("tick")));

console.log("-- order, once and removal during an emit");
const bus = chatEmitter();
const order: string[] = [];
const low: Listener<number> = (n) => {
  order.push("low" + String(n));
};
bus.on("tick", low, -5);
bus.on("tick", (n) => order.push("normal" + String(n)));
bus.on("tick", (n) => order.push("high" + String(n)), 5);
bus.once("tick", (n) => order.push("once" + String(n)));
const removeSelf = bus.on("tick", (n) => {
  order.push("self" + String(n));
  removeSelf();
  bus.off("tick", low);
  bus.on("tick", (m) => order.push("late" + String(m)));
});
console.log("ran " + String(bus.emit("tick", 1)) + ": " + order.join(" "));
order.length = 0;
console.log("ran " + String(bus.emit("tick", 2)) + ": " + order.join(" "));
console.log("off again: " + String(bus.off("tick", low)) + ", nobody listens to renamed: " + String(bus.emit("renamed", { user: ada, previous: "a" })));

console.log("-- listener errors");
const failing = chatEmitter();
failing.on("tick", (n) => {
  if (n % 2 === 0) {
    throw new Error("even tick " + String(n));
  }
});
const seen: number[] = [];
failing.on("tick", (n) => {
  seen.push(n);
});
try {
  failing.emit("tick", 1);
  failing.emit("tick", 2);
} catch (error) {
  console.log("unhandled: " + (error instanceof Error ? error.message : "?") + "; later listeners saw " + seen.join(","));
}
const caught: string[] = [];
failing.onError((event, error) => {
  caught.push(String(event) + ": " + (error instanceof Error ? error.message : "?"));
});
failing.emit("tick", 3);
failing.emit("tick", 4);
console.log("handled: " + caught.join("; ") + "; later listeners saw " + seen.join(","));
failing.clear("tick");
console.log("after clear: " + String(failing.emit("tick", 6)) + " listeners ran");
