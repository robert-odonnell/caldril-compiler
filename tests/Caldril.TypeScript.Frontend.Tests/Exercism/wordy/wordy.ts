const compute = (
  operand1: number,
  operand2: number,
  operation: string
): number => {
  switch (operation) {
    case 'plus':
      return operand1 + operand2
    case 'minus':
      return operand1 - operand2
    case 'divided by':
      return operand1 / operand2
    case 'multiplied by':
      return operand1 * operand2
    default:
      throw new Error('Unknown operation')
  }
}

export const answer = (question: string): number => {
  const operationsPattern = /plus|minus|divided by|multiplied by/
  if (
    !operationsPattern.test(question) &&
    !/^What is ?-?\d*\?$/.test(question)
  ) {
    throw new Error('Unknown operation')
  }

  const generalPattern =
    /^What is -?\d+( (plus|minus|multiplied by|divided by) -?\d+)*\?$/
  if (!generalPattern.test(question)) {
    throw new Error('Syntax error')
  }

  const operations = question.match(/plus|minus|divided by|multiplied by/g)
  const operands = question.match(/-?\d+/g)
  if (!operands) {
    throw new Error('Syntax error')
  }

  const first = operands.at(0)
  if (first === undefined) throw new Error('Syntax error')
  let result = parseInt(first)

  if (!operations) {
    return result
  }

  let next = 1
  for (const operation of operations) {
    const operand = operands.at(next++)
    if (operand === undefined) throw new Error('Syntax error')
    result = compute(result, parseInt(operand), operation)
  }
  return result
}
