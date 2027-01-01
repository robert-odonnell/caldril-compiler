let size = 1;
size = 2;
export default size;
export { size as now };
export function grow(): void { size++; whole.part = size; }
export const whole = { part: 1 };
export enum Unit { Metre }
