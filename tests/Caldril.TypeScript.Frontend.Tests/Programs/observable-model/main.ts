// Observable fields with accessors, a computed value cached by object, and listeners that can be dropped.
type Listener<T> = (now: T, before: T) => void;

class Signal<T> {
  #value: T;
  readonly #listeners = new Set<Listener<T>>();

  constructor(value: T, private readonly same: (a: T, b: T) => boolean = Object.is) {
    this.#value = value;
  }

  get value(): T {
    return this.#value;
  }

  set value(next: T) {
    const before = this.#value;
    if (this.same(before, next)) return;
    this.#value = next;
    for (const listener of [...this.#listeners]) listener(next, before);
  }

  subscribe(listener: Listener<T>): Disposable {
    this.#listeners.add(listener);
    return { [Symbol.dispose]: () => void this.#listeners.delete(listener) };
  }
}

class Room {
  static readonly rates: Record<string, number> = {};
  static {
    for (const [index, kind] of ["single", "double", "suite"].entries()) Room.rates[kind] = 80 + index * 45;
  }

  readonly nights = new Signal(1);
  accessor note = "";

  constructor(readonly kind: string) {}

  get price(): number {
    return (Room.rates[this.kind] ?? 0) * this.nights.value;
  }
}

const labels = new WeakMap<Room, string>();
let built = 0;
function label(room: Room): string {
  let text = labels.get(room);
  if (text === undefined) {
    built++;
    text = `${room.kind}@${Room.rates[room.kind]}`;
    labels.set(room, text);
  }
  return text;
}

const room = new Room("double");
{
  using watching = room.nights.subscribe((now, before) => console.log(`nights ${before} -> ${now}, price ${room.price}`));
  room.nights.value = 3;
  room.nights.value = 3;
  room.nights.value += 1;
}
room.nights.value = 9;
if (room.note === "") room.note = "late arrival";
if (room.note === "") room.note = "ignored";
console.log(room.price, room.note);
console.log(label(room), label(room), built);
