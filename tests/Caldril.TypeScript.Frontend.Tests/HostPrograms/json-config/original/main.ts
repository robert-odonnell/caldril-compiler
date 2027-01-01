import { readFileSync } from "fs";

function describe(text: string): string {
    const data: unknown = JSON.parse(text);
    if (data === null || typeof data !== "object" || !("name" in data) || !("port" in data)) {
        return "invalid configuration";
    }
    const { name, port } = data;
    if (typeof name !== "string" || name.length === 0 ||
        typeof port !== "number" || !Number.isInteger(port) || port < 1 || port > 65535) {
        return "invalid configuration";
    }
    return `${name}:${port}`;
}

console.log(describe(readFileSync("fixtures/config.json", "utf8")));
console.log(describe(readFileSync("fixtures/invalid.json", "utf8")));
