import * as Args from "caldril:args";

const args: string[] = [];
for (let index = 1; index < Args.count(); index++) {
    args.push(Args.get(index) ?? "");
}
const verbose = args.includes("--verbose");
const nameFlag = args.indexOf("--name");
const name = nameFlag < 0 ? "world" : (args.at(nameFlag + 1) ?? "world");
console.log(`Hello, ${name} (${verbose ? "verbose" : "quiet"})`);
