//# An enum passed to a function
enum Size { Small = "s", Large = "l" }
function code(sizes: typeof Size, large: boolean): string {
  return large ? sizes.Large : sizes.Small;
}
console.log(code(Size, true), code(Size, false));
//= l s

//# An enum stored in a variable
enum Level { Low = 1, High = 2 }
const settings = { levels: Level, name: "door" };
const L = Level;
console.log(settings.levels.High, L.Low);
//= 2 1
