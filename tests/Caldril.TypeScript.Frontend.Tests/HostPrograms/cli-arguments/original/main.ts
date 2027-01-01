const args = process.argv.slice(2);
const verbose = args.includes("--verbose");
const nameFlag = args.indexOf("--name");
const name = nameFlag < 0 ? "world" : (args.at(nameFlag + 1) ?? "world");
console.log(`Hello, ${name} (${verbose ? "verbose" : "quiet"})`);
