export function isIsogram(phrase: string): boolean {
  const appearances = new Set()

  for (const letter of phrase) {
    if (isLetter(letter)) {
      if (appearances.has(letter.toLowerCase())) {
        return false
      } else {
        appearances.add(letter.toLowerCase())
      }
    } else {
      continue
    }
  }

  return true
}

function isLetter(letter: string): boolean {
  const code = letter.codePointAt(0) ?? -1
  if (
    (code >= 97 && code <= 122) ||
    (code >= 65 && code <= 90)
  ) {
    return true
  } else {
    return false
  }
}
