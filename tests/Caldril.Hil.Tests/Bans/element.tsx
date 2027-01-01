declare namespace JSX { interface Element {} interface IntrinsicElements { p: { title?: string } } }
declare const React: { createElement(...given: unknown[]): JSX.Element };
export const shown = <p title="a" />; // ban: JSX
