// spec: TS-VALUE-011(21)
let calls = 0;
function run(work: () => void) {
    const result = work();
    console.log(result, typeof result, calls);
}
run(() => { calls++; return { value: 4 }; });
run(() => ++calls);
run(() => { calls++; });
// > { value: 4 } object 1
// > 2 number 2
// > undefined undefined 3
