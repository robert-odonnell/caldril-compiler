export function encode(plaintext: string): string {
  return plaintext.replace(/[\w\s]+/g, (match) => {
    let output = ''
    for (let start = 0; start < match.length;) {
      const char = match.charAt(start)
      let end = start + 1
      while (end < match.length && match.charAt(end) === char) end++
      const count = end - start
      output += count === 1 ? char : String(count) + char
      start = end
    }
    return output
  })
}

export function decode(cypher: string): string {
  return cypher.replace(/(\d+)(\w|\s)/g, (_match, repeats: string, char: string) => {
    return char.repeat(Number(repeats))
  })
}
