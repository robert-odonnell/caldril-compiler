// spec: CMP-HIL-015(7)
class Store {
    n = 0;
    set value(n: number) { this.n += n; }
}
const dst = new Store();
const src = { value: 5 };
Object.assign(dst, null, src, { value: 3 });
console.log(dst.n);
// > 8
