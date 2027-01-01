// The common nominal dispatch roots used by separately compiled TypeScript modules.
// A bind returns the ordinary closure for one call. Its caller checks the site signature.

export abstract class GenericFunction1 {
  abstract bind<T0>(): unknown;
}
export function bind1<T0>(f: GenericFunction1): unknown {
  return f.bind<T0>();
}

export abstract class GenericFunction2 {
  abstract bind<T0, T1>(): unknown;
}
export function bind2<T0, T1>(f: GenericFunction2): unknown {
  return f.bind<T0, T1>();
}

export abstract class GenericFunction3 {
  abstract bind<T0, T1, T2>(): unknown;
}
export function bind3<T0, T1, T2>(f: GenericFunction3): unknown {
  return f.bind<T0, T1, T2>();
}

export abstract class GenericFunction4 {
  abstract bind<T0, T1, T2, T3>(): unknown;
}
export function bind4<T0, T1, T2, T3>(f: GenericFunction4): unknown {
  return f.bind<T0, T1, T2, T3>();
}

export abstract class GenericFunction5 {
  abstract bind<T0, T1, T2, T3, T4>(): unknown;
}
export function bind5<T0, T1, T2, T3, T4>(f: GenericFunction5): unknown {
  return f.bind<T0, T1, T2, T3, T4>();
}

export abstract class GenericFunction6 {
  abstract bind<T0, T1, T2, T3, T4, T5>(): unknown;
}
export function bind6<T0, T1, T2, T3, T4, T5>(f: GenericFunction6): unknown {
  return f.bind<T0, T1, T2, T3, T4, T5>();
}

export abstract class GenericFunction7 {
  abstract bind<T0, T1, T2, T3, T4, T5, T6>(): unknown;
}
export function bind7<T0, T1, T2, T3, T4, T5, T6>(f: GenericFunction7): unknown {
  return f.bind<T0, T1, T2, T3, T4, T5, T6>();
}

export abstract class GenericFunction8 {
  abstract bind<T0, T1, T2, T3, T4, T5, T6, T7>(): unknown;
}
export function bind8<T0, T1, T2, T3, T4, T5, T6, T7>(f: GenericFunction8): unknown {
  return f.bind<T0, T1, T2, T3, T4, T5, T6, T7>();
}

export abstract class GenericFunction9 {
  abstract bind<T0, T1, T2, T3, T4, T5, T6, T7, T8>(): unknown;
}
export function bind9<T0, T1, T2, T3, T4, T5, T6, T7, T8>(f: GenericFunction9): unknown {
  return f.bind<T0, T1, T2, T3, T4, T5, T6, T7, T8>();
}

export abstract class GenericFunction10 {
  abstract bind<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9>(): unknown;
}
export function bind10<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9>(f: GenericFunction10): unknown {
  return f.bind<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9>();
}

export abstract class GenericFunction11 {
  abstract bind<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10>(): unknown;
}
export function bind11<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10>(f: GenericFunction11): unknown {
  return f.bind<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10>();
}

export abstract class GenericFunction12 {
  abstract bind<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11>(): unknown;
}
export function bind12<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11>(f: GenericFunction12): unknown {
  return f.bind<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11>();
}

export abstract class GenericFunction13 {
  abstract bind<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12>(): unknown;
}
export function bind13<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12>(f: GenericFunction13): unknown {
  return f.bind<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12>();
}

export abstract class GenericFunction14 {
  abstract bind<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13>(): unknown;
}
export function bind14<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13>(f: GenericFunction14): unknown {
  return f.bind<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13>();
}

export abstract class GenericFunction15 {
  abstract bind<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14>(): unknown;
}
export function bind15<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14>(f: GenericFunction15): unknown {
  return f.bind<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14>();
}

export abstract class GenericFunction16 {
  abstract bind<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15>(): unknown;
}
export function bind16<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15>(f: GenericFunction16): unknown {
  return f.bind<T0, T1, T2, T3, T4, T5, T6, T7, T8, T9, T10, T11, T12, T13, T14, T15>();
}

// The exact signature of a stored callback can include an uninhabited
// parameter. No application constructs or receives a value of this class.
export abstract class NeverParameter {
  private constructor() {}
}

// 03-profile.md section 6. Equality and Map keys compare the declaration's object by identity.
// String() writes the description, the text its declaration gave it.
export abstract class OrdinarySymbol {
  readonly description: string | undefined;
  private constructor() {}
}
