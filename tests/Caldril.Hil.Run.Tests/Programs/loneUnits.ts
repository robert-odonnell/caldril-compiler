console.log("\uD800".charCodeAt(0), `\uDFFF`.charCodeAt(0), "\uD800".isWellFormed());
// > 55296 57343 false
