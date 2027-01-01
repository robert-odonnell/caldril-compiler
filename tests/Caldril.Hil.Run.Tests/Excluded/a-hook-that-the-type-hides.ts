// excludes: a hook that the type hides
export {};
const thenable = { id: 1, then(done: (value: string) => void): void { done("not it"); } }; const plain: { readonly id: number } = thenable;
console.log(typeof plain, await Promise.resolve(plain));
// > object not it
