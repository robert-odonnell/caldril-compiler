// ECMA-262 19.2.1.1 and 19.2.1.4, direct and indirect eval.
var outer = 7;
function run(n) {
    let outer = n;
    { let block = 5; eval("outer += block; var extra = outer + 1"); }
    return [outer, extra, (0, eval)("outer"), eval("1; if (true) { 2; var x; }")];
}
console.log(run(3));
console.log(eval(42), eval("'use strict'; var secret = 8"), typeof secret);
// > [8, 9, 7, 2]
// > 42 use strict undefined

// Resolve the left side before eval can introduce a closer binding.
function change() {
    let answer = 5;
    function nested() {
        answer += (eval("var answer = 40"), 2);
        return answer;
    }
    console.log(nested(), answer);
}
change();
// > 40 7
