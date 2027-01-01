// excludes: objects made into text or numbers
export {};
const plain = { a: 1 }, money = { valueOf: () => 5, toString: () => "five" }; console.log(`${plain}`, `${money}`, +(money as any) + 1);
// > [object Object] five 6
