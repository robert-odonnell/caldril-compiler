import { Signal } from "./signal.ts";

export interface User {
  id: number;
  name: string;
}

export interface ChatMessage {
  from: User;
  text: string;
}

export class ChatEvents {
  readonly joined = new Signal<User>("joined");
  readonly left = new Signal<User>("left");
  readonly message = new Signal<ChatMessage>("message");
  readonly error = new Signal<Error>("error");
}

// A loosely coupled bus for named string topics, with wildcard listeners.
export class TopicBus {
  private readonly topics = new Map<string, Signal<string>>();
  private readonly wildcard = new Signal<{ topic: string; data: string }>("*");

  topic(name: string): Signal<string> {
    let signal = this.topics.get(name);
    if (signal === undefined) {
      signal = new Signal<string>(name);
      this.topics.set(name, signal);
    }
    return signal;
  }

  onAny(listener: (event: { topic: string; data: string }) => void): () => void {
    return this.wildcard.on(listener);
  }

  publish(name: string, data: string): number {
    const direct = this.topics.get(name)?.emit(data) ?? 0;
    return direct + this.wildcard.emit({ topic: name, data });
  }
}
