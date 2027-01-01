function run() {
    using a = { [Symbol.dispose]() { console.log("a") } };
    using b = { [Symbol.dispose]() { console.log("b") } };
    return 1;
}
console.log(run());
// > b
// > a
// > 1
