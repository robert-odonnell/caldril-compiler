// excludes: one object, written as another type
// spec: CMP-HIL-006(49)
export {};
interface Named { name: string }
interface Loose { name: string | number }
function update(a: Named, next: number) {
    const w: Loose = a;
    console.log(a.name, a === w);
    w.name = next;
    console.log(typeof a.name, w.name);
}
update({ name: "Ada" }, 1);
update({ name: "Lin" }, 2);
// > Ada true
// > number 1
// > Lin true
// > number 2
