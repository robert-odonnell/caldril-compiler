export function accumulate<T, O>(list: T[], accumulator: (arg: T) => O): O[] {
  const out = []
  for (const item of list) {
    out.push(accumulator(item))
  }

  return out
}
