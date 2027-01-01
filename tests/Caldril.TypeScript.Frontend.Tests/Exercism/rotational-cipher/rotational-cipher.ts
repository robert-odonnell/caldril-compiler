export function rotate(text: string, shiftBy: number): string {
  return [...text]
    .map((c) => {
      const isUpper = c.toUpperCase() === c
      const isAlpha = c.match(/[a-z]/i)
      const caseCharCode = isUpper ? 65 : 97
      if (isAlpha !== null) {
        const charCode = c.codePointAt(0) ?? 0
        return String.fromCodePoint(
          ((charCode - caseCharCode + shiftBy) % 26) + caseCharCode
        )
      } else {
        return c
      }
    })
    .join('')
}
