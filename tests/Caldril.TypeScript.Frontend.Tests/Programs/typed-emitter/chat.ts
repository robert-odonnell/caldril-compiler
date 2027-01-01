import { Emitter } from "./emitter.ts";

export interface User {
  readonly id: number;
  readonly name: string;
}

export type ChatEvents = {
  joined: { user: User; room: string };
  left: { user: User; room: string; reason: "quit" | "kicked" | "timeout" };
  message: { from: User; room: string; text: string; mentions: string[] };
  renamed: { user: User; previous: string };
  "room-empty": string;
  tick: number;
};

export type AuditEvents = {
  entry: string;
  alert: { level: "info" | "warning"; text: string };
};

export function chatEmitter(): Emitter<ChatEvents> {
  return new Emitter<ChatEvents>({ joined: [], left: [], message: [], renamed: [], "room-empty": [], tick: [] });
}

export class ChatRoom {
  readonly events = chatEmitter();
  private readonly members = new Map<number, User>();
  readonly name: string;

  constructor(name: string) {
    this.name = name;
  }

  join(user: User): void {
    if (this.members.has(user.id)) {
      return;
    }
    this.members.set(user.id, user);
    this.events.emit("joined", { user, room: this.name });
  }

  leave(id: number, reason: "quit" | "kicked" | "timeout"): void {
    const user = this.members.get(id);
    if (user === undefined) {
      return;
    }
    this.members.delete(id);
    this.events.emit("left", { user, room: this.name, reason });
    if (this.members.size === 0) {
      this.events.emit("room-empty", this.name);
    }
  }

  say(id: number, text: string): void {
    const from = this.members.get(id);
    if (from === undefined) {
      throw new Error("user " + String(id) + " is not in " + this.name);
    }
    const mentions = text
      .split(" ")
      .filter((word) => word.startsWith("@") && word.length > 1)
      .map((word) => word.slice(1));
    this.events.emit("message", { from, room: this.name, text, mentions });
  }

  rename(id: number, name: string): void {
    const user = this.members.get(id);
    if (user === undefined || user.name === name) {
      return;
    }
    const renamed = { id, name };
    this.members.set(id, renamed);
    this.events.emit("renamed", { user: renamed, previous: user.name });
  }

  names(): string[] {
    return Array.from(this.members.values()).map((user) => user.name);
  }
}
