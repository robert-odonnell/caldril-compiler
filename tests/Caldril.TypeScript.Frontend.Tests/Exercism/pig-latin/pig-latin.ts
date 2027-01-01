export function translate(phrase: string): string {
  const words = phrase.split(' ')
  const translated: string[] = []

  words.forEach((word) => {
    const parts = word.match(/^([^aeiou]?qu|[^aeiou]*)(.+)/)
    if (parts === null) {
      translated.push(word)
      return
    }
    const beginning = parts.at(1) ?? ''
    const ending = parts.at(2) ?? ''

    if (beginning.length === 0) {
      translated.push(`${word}ay`)
    } else {
      translated.push(`${ending}${beginning}ay`)
    }
  })

  return translated.join(' ')
}
