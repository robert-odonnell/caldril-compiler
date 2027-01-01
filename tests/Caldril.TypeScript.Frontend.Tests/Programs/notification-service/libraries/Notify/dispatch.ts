export class Dispatcher<Events extends object> {
  dispatch<K extends keyof Events>(name: K, event: Events[K], handler: (value: Events[K]) => void): void {
    handler(event);
  }
}
