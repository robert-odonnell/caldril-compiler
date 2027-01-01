// CreatePerIterationEnvironment happens before the update.
const fs: any[] = [];
outer: for (let i = 0; i < 5; ++i) {
    if (i === 2) continue;
    if (i === 4) break outer;
    fs[i] = () => i;
}
console.log(fs[0](), fs[1](), fs[3]());
let n = 0;
do { n++ } while (n < 2);
switch (n) {
  default: console.log(0);
  case ++n: console.log(1); break;
  case 2: console.log(n);
  case 3: console.log(4);
}
// > 0 1 3
// > 3
// > 4
