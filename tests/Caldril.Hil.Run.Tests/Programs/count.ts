// Postfix increment returns the old numeric value.
let x: any = "4", y: any = 2n;
const old = x++;
console.log(x, old, typeof old, ++y);
// > 5 4 number 3n
