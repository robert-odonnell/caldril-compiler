//# names.sort((a, b) => a.localeCompare(b))
const names = ["Zoe", "anna", "Émile", "Bob"];
names.sort((a, b) => a.localeCompare(b));
console.log(names.join(" "));
console.log("a".localeCompare("b") < 0, "a".localeCompare("a"));
//= anna Bob Émile Zoe
//= true 0

//# Math.random()
function roll(): number {
  return Math.floor(Math.random() * 6) + 1;
}
const rolls = Array.from({ length: 50 }, () => roll());
console.log(rolls.every((n) => n >= 1 && n <= 6), rolls.length);
//= true 50
