import * as Fs from "caldril:fs";
import * as Args from "caldril:args";

console.log(Fs.readAllText(Args.get(1) ?? "").trim());
