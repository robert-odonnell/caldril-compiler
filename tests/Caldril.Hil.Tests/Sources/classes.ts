abstract class Animal {
  static made = 0;
  #age = 1;
  constructor(readonly name: string) { Animal.made++; }
  abstract sound(): string;
  get age() { return this.#age; }
  set age(value: number) { this.#age = value; }
  speak() { return `${this.name}: ${this.sound()}`; }
}
class Dog extends Animal { sound() { return "woof"; } }
class Loud extends Dog { override sound() { return super.sound().toUpperCase(); } toString() { return this.name; } }

export function all(animals: Animal[]) {
  const loud = new Loud("rex");
  loud.age += 1;
  return animals.map(a => a.speak()).concat(`${loud}`);
}
export const some = (d: Dog) => d.sound();
