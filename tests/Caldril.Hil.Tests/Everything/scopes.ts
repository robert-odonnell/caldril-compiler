export function scoped1(a: any, g = () => a) { var a: any = 2; return [a, g(), () => a]; }
export function scoped2({ a, [a]: b }: any, c: any) { { var a: any, c: any; } b = a; c++; return () => a; }
export function scoped3(a: any, { b }: any) { var a: any = 1, b: any; return () => a; }
export const scoped4 = (a: number, b = a) => { for (var a = 0; a < 3; a++) { var b = a; } return { a, b }; };
export function scoped5() { for (const a of [1]) { var b = a; } var c = 1; var c = 2; return () => b + c; }
export function scoped6<a>(a: a, b = 1) { return a; }
