// Profile §5 A comparison with `== null` guards either absent value.
function fromNull(x: number | null): number {
  if (x == null) return -1;
  return x + 2;
}
function fromUndefined(x: number | undefined): number {
  if (null != x) return x + 2;
  return -2;
}
console.log(fromNull(5), fromNull(null));
console.log(fromUndefined(5), fromUndefined(undefined));
