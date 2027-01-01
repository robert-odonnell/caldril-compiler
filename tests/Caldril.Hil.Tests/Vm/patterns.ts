const code = /^[A-Z][0-9]+$/;
console.log(code.test("B14"), code.test("Bb"), "left:right".search(/:/));
// > true false 4
