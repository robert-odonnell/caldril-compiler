//# level 3 Object.fromEntries of E extends [string, number]
function table<E extends [string, number]>(pairs: E[]): Record<string, number> {
  return Object.fromEntries(pairs);
}
const ages = table([["Ann", 41], ["Bo", 12]]);
console.log(ages["Ann"], Object.keys(ages).length);
//= 41 2
