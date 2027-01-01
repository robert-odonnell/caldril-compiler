import { Card as Item, show as label } from "./model";
let text = "🍋";
function read(text: Item): string { return label(text.rank); }
text = label(1);
const bad: number = label(text);
