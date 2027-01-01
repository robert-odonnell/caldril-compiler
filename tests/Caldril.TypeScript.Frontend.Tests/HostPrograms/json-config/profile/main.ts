import * as Fs from "caldril:fs";

function describe(text: string): string {
    const data: unknown = JSON.parse(text);
    if (data === null || typeof data !== "object" || Array.isArray(data) ||
        !("name" in data) || !("port" in data)) {
        return "invalid configuration";
    }
    const name = data.name;
    const port = data.port;
    if (typeof name !== "string" || name.length === 0 ||
        typeof port !== "number" || !Number.isInteger(port) || port < 1 || port > 65535) {
        return "invalid configuration";
    }
    return `${name}:${port}`;
}

console.log(describe(Fs.readAllText("fixtures/config.json")));
console.log(describe(Fs.readAllText("fixtures/invalid.json")));
try {
    Fs.readAllText("fixtures/missing.json");
} catch (error) {
    if (error instanceof Error) {
        const code = error.cause;
        if (typeof code === "number") console.log(code, error.message);
    }
}
