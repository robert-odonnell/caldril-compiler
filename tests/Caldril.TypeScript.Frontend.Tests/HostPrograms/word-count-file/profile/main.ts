import * as Fs from "caldril:fs";

const text = Fs.readAllText("fixtures/words.txt");
const words = text.trim().split(/\s+/).filter(word => word.length > 0);
console.log(words.length);
