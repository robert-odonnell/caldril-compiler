// excludes: `var`, labels and `debugger`
export {};
function next(n: number) {
    var value = n;
    return ++value;
}
console.log(next(2));
// > 3
