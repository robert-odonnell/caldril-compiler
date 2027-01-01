// excludes: replacing a method
export {};
class Door { open() { return "opened"; } }
const one = new Door(), two = new Door(); one.open = () => "stuck"; console.log(one.open(), two.open());
// > stuck opened
