export function parse(phrase: string): string {
  const match = phrase.match(/[A-Z]+[a-z]*|[a-z]+/g)
  return !match
    ? ''
    : match.reduce(
        (acronym: string, word: string) => (acronym += word.charAt(0).toUpperCase()),
        ''
      )
}
