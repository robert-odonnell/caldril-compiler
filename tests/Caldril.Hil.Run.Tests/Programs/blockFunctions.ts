const values: any[] = [];
for (let n = 0; n < 3; n++) {
    values.push(f);
    function f() { return n }
}
console.log(values.map(f => f()).join(), values[0] === values[1]);
// > 0,1,2 false
