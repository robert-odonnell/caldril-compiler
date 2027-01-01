type T0 = number;
type T1 = (a: T0, b: T0) => T0;
type T2 = (a: T1, b: T1) => T1;
type T3 = (a: T2, b: T2) => T2;
type T4 = (a: T3, b: T3) => T3;
type T5 = (a: T4, b: T4) => T4;
type T6 = (a: T5, b: T5) => T5;
type T7 = (a: T6, b: T6) => T6;
type T8 = (a: T7, b: T7) => T7;
type T9 = (a: T8, b: T8) => T8;
type T10 = (a: T9, b: T9) => T9;
type T11 = (a: T10, b: T10) => T10;
type T12 = (a: T11, b: T11) => T11;
type T13 = (a: T12, b: T12) => T12;
type T14 = (a: T13, b: T13) => T13;
type T15 = (a: T14, b: T14) => T14;
type T16 = (a: T15, b: T15) => T15;
export function f(x: T16): number { return 1; }
