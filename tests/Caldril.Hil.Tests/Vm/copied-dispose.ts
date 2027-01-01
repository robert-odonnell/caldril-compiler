const key = Symbol("key");
const { x, ...rest } = { x: 1, [key]: 2 };
{
    using direct = { [Symbol.dispose]() { console.log("direct", rest[key]); } };
    const original = { [Symbol.dispose]() { console.log("copy"); } };
    using copy = { ...original };
    console.log(x);
}
// > 1
// > copy
// > direct 2
