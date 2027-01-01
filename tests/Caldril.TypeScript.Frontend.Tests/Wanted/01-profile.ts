//# A generic function over { length: number }
function isLong<T extends { length: number }>(item: T, limit: number): boolean {
  return item.length > limit;
}
console.log(isLong("abcd", 3), isLong([1, 2], 3));
//= true false

//# A Dog[] read as readonly Animal[]
class Animal { constructor(readonly name: string) {} }
class Dog extends Animal {}
const dogs: Dog[] = [new Dog("Rex")];
const animals: readonly Animal[] = dogs;
dogs.push(new Dog("Fido"));
console.log(animals.map((animal) => animal.name).join(" "));
//= Rex Fido
