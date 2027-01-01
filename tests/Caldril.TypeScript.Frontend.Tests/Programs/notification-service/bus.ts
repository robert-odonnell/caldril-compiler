import { Dispatcher } from "Notify/dispatch.ts";

export type Handler<E> = (event: E) => void | Promise<void>;

/** `Events` maps the name of each event to what it carries. */
export class EventBus<Events extends object> {
  private readonly dispatcher = new Dispatcher<Events>();
  private readonly handlers: { [K in keyof Events]?: Handler<Events[K]>[] } = {};

  on<K extends keyof Events>(name: K, handler: Handler<Events[K]>): () => void {
    const list = (this.handlers[name] ??= []);
    list.push(handler);
    return () => {
      const at = list.indexOf(handler);
      if (at >= 0) list.splice(at, 1);
    };
  }

  async emit<K extends keyof Events>(name: K, event: Events[K]): Promise<number> {
    const list = this.handlers[name] ?? [];
    const pending: (void | Promise<void>)[] = [];
    for (const handler of list) {
      this.dispatcher.dispatch(name, event, value => { pending.push(handler(value)); });
    }
    await Promise.all(pending);
    return list.length;
  }
}
