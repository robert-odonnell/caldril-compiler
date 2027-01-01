import { readLine } from "caldril:console";

while (true) {
    const line = readLine();
    if (line === undefined || line === "") break;
    console.log(line.toUpperCase());
}
