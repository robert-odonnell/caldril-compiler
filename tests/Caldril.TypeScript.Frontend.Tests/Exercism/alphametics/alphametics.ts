export function solve(puzzle: string): undefined | { [key: string]: number } {
  const words = puzzle.split(/\+|==/).map(word => word.trim())
  const result = words.pop()
  if (!result || words.length < 2 || words.some(word => !word || word.length > result.length)) return undefined

  const resultWord = result
  const leading = new Set([...words, result].map(word => word.charAt(0)))
  const digits = new Map<string, number>()
  const used = new Set<number>()

  // Work from the units column up. Once its addends are known,
  // the sum fixes the result digit and the carry into the next column.
  function column(place: number, row: number, sum: number): boolean {
    if (place === resultWord.length) return sum === 0
    const adding = row < words.length
    const word = adding ? words[row] : resultWord
    const letter = word.charAt(word.length - place - 1)
    if (!letter) return column(place, row + 1, sum)
    const known = digits.get(letter)
    const low = adding ? 0 : sum % 10
    const high = adding ? 9 : low
    for (let digit = low; digit <= high; digit++) {
      if (known === undefined) {
        if (used.has(digit) || (digit === 0 && leading.has(letter))) continue
        digits.set(letter, digit)
        used.add(digit)
      } else if (known !== digit) continue
      if (adding ? column(place, row + 1, sum + digit) : column(place + 1, 0, Math.floor(sum / 10))) return true
      if (known === undefined) {
        digits.delete(letter)
        used.delete(digit)
      }
    }
    return false
  }

  if (!column(0, 0, 0)) return undefined
  const assignment: Record<string, number> = {}
  digits.forEach((digit, letter) => { assignment[letter] = digit })
  return assignment
}
