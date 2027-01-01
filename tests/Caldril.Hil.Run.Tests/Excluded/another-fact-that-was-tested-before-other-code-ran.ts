// excludes: another fact that was tested before other code ran
export {};
class Box { value: string | number = "text"; change() { this.value = 5; } size() { if (typeof this.value === "string") { this.change(); return this.value.length; } return -1; } }
console.log(new Box().size());
// > undefined
