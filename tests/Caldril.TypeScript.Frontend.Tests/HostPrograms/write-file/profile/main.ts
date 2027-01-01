import * as Console from "caldril:console";
import * as Fs from "caldril:fs";

// The file calls hold their turn, so this runs after them on every host.
const job = Promise.resolve().then(() => console.log("job"));
Fs.writeAllText("report.txt", "items=3\n");
Console.write(Fs.readAllText("report.txt"));
await job;
