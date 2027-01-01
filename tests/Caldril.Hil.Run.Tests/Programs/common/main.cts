console.log(this === exports, this === module.exports, typeof require);
module.exports = { value: 9 };
console.log(this === exports, this === module.exports, module.exports.value);
console.log(require("./other").n, require("./other") === require("./other"));
console.log(__filename.endsWith("main.cts"), typeof __dirname);
// > true true function
// > true false 9
// > 7 true
// > true string
