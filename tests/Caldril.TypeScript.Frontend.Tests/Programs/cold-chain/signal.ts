export type Listener<T> = (payload: T) => void;
export type Unsubscribe = () => void;

interface Subscription<T> {
  listener: Listener<T>;
  once: boolean;
  priority: number;
}

// One typed event: listeners run in priority order (higher first), then in the order they
// subscribed.
export class Signal<T> {
  private subscriptions: Subscription<T>[] = [];
  private emitting = 0;

  readonly name: string;

  constructor(name: string) {
    this.name = name;
  }

  get listenerCount(): number {
    return this.subscriptions.length;
  }

  on(listener: Listener<T>, priority = 0): Unsubscribe {
    return this.add({ listener, once: false, priority });
  }

  once(listener: Listener<T>): Unsubscribe {
    return this.add({ listener, once: true, priority: 0 });
  }

  emit(payload: T): number {
    const current = this.subscriptions.slice();
    this.emitting++;
    let delivered = 0;
    try {
      for (const subscription of current) {
        if (!this.subscriptions.includes(subscription)) {
          continue;
        }
        if (subscription.once) {
          this.remove(subscription);
        }
        subscription.listener(payload);
        delivered++;
      }
    } finally {
      this.emitting--;
    }
    return delivered;
  }

  clear(): void {
    this.subscriptions = [];
  }

  private add(subscription: Subscription<T>): Unsubscribe {
    let index = this.subscriptions.findIndex(
      (s) => s.priority < subscription.priority,
    );
    if (index < 0) {
      index = this.subscriptions.length;
    }
    this.subscriptions.splice(index, 0, subscription);
    return () => this.remove(subscription);
  }

  private remove(subscription: Subscription<T>): void {
    const index = this.subscriptions.indexOf(subscription);
    if (index >= 0) {
      this.subscriptions.splice(index, 1);
    }
  }
}
