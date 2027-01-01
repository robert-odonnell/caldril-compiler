// excludes: `==` and `!=`
export {};
const a: any = "1", b: any = 1; console.log(a == b, a != b, ([] as any) == false, (null as any) == 0);
// > true false true false
