// excludes: `==` and `!=`
export {};
function compare(x: string | number | null, y: string | number | undefined) {
    console.log(x == y, x != y);
}
compare("01", "1");
compare("01", 1);
compare(null, undefined);
compare(null, 0);
// > false true
// > true false
// > true false
// > false true
