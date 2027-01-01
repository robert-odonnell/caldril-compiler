export const chain1 = (a: boolean, b: boolean) => a ? 1 : b ? 2 : 3, chain2 = (a: boolean, b: boolean) => a && (b ? 1 : 2), chain3 = (a: number | undefined, b: boolean) => a ?? (b ? 1 : 2);
export const chain4 = (a: boolean, b: boolean) => (b ? a : !a) ? b ? 1 : 2 : a || (b ? 3 : 4), chain5 = (a = (0 as number) ? 1 : 2 ? 3 : 4) => a;
