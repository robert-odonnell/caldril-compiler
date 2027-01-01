function capture(value: undefined) {
    return () => { console.log("read"); return value; };
}
console.log(capture(undefined)());
// > read
// > undefined
