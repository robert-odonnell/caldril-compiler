const conclusion = (firstArg: string): string =>
  `And all for the want of a ${firstArg}.`

export const proverb = (...args: string[]): string => {
  const allExceptLastArg = args.slice(0, -1)
  const chainOfEvents = allExceptLastArg.map(
    (arg, index) => `For want of a ${arg} the ${args.at(index + 1)} was lost.`
  )

  const first = args.at(0)
  if (first === undefined) return ''
  chainOfEvents.push(conclusion(first))

  return chainOfEvents.join('\n')
}
