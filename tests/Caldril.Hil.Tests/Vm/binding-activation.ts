// spec: TS-ASSIGN-014(1), TS-ASSIGN-014(4)
function pair(): () => number {
    let x: number;
    function set() { x = 3; }
    function get() { return x; }
    set();
    return get;
}
console.log(pair()());
function run() {
    const calls: (() => string)[] = [];
    for (let i = 0; i < 3; ++i) {
        calls.push(first);
        function first(): string { return second(); }
        function second(): string { return label; }
        const label = "x" + i;
    }
    return calls.map(f => f()).join();
}
console.log(run());
function demo() {
    console.log(value ?? "empty");
    var value: number | undefined = 4;
    console.log(value);
}
demo();
{
    function get(): () => number { return sibling; }
    function sibling(): number { return 1; }
    console.log(get() === sibling);
}
function pattern() {
    const { n, object } = { n: 6, object: { read(): number { return n; } } };
    console.log(object.read());
}
pattern();
// > 3
// > x0,x1,x2
// > empty
// > 4
// > true
// > 6
