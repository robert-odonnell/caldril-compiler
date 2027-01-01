namespace Settings { export const z = 1; }
const saved = Settings;
console.log(Object.keys(saved).join(), "a" in saved);
// > z false
namespace Settings { export const a = 2; }
console.log(Object.keys(saved).join(), Object.hasOwn(saved, "a"));
// > z,a true
