export function transform(input: { [key: string]: string[] }): {
  [key: string]: number
} {
  const phase1: { [key: string]: number } = {}

  for (const [key, value] of Object.entries(input)) {
    for (const each of value) {
      phase1[each.toLowerCase()] = Number.parseInt(key, 10)
    }
  }
  return phase1
}
