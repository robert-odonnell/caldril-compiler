const value: any = null;
console.log((value as number)?.toString(), (value as { x: number })?.x);
// > undefined undefined
