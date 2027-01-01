// excludes: `any` or `unknown` as an object
export {};
interface User { name: string; } const user = JSON.parse('{"nam":"Ada"}') as User; console.log(user.name);
// > undefined
