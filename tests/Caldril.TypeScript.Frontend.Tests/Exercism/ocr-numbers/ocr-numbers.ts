const PATTERNS: string[][] = [
  [' _ ', '| |', '|_|', '   '],
  ['   ', '  |', '  |', '   '],
  [' _ ', ' _|', '|_ ', '   '],
  [' _ ', ' _|', ' _|', '   '],
  ['   ', '|_|', '  |', '   '],
  [' _ ', '|_ ', ' _|', '   '],
  [' _ ', '|_ ', '|_|', '   '],
  [' _ ', '  |', '  |', '   '],
  [' _ ', '|_|', '|_|', '   '],
  [' _ ', '|_|', ' _|', '   '],
]

type Digit = number | '?'

const splitIntoRows = (text: string): string[] => {
  const rows: string[] = []
  const lines = text.split('\n')
  for (let rowNumber = 0; rowNumber < lines.length; rowNumber += 4) {
    let row = ''
    for (let rowLine = 0; rowLine < 4; rowLine += 1) {
      row += `${lines.at(rowNumber + rowLine)}\n`
    }
    rows.push(row.slice(0, -1))
  }
  return rows
}

const splitIntoDigits = (row: string): string[] => {
  const digits: string[] = []
  const rows = row.split('\n')
  for (let digitNumber = 0; digitNumber < rows[0].length; digitNumber += 3) {
    let digit = ''
    for (let rowNumber = 0; rowNumber < rows.length; rowNumber += 1) {
      digit += rows[rowNumber].slice(digitNumber, digitNumber + 3)
    }
    digits.push(digit)
  }
  return digits
}

const getDigit = (text: string): Digit => {
  const digit = PATTERNS
    .map((x) => x.join(''))
    .indexOf(text)
  if (digit === -1) {
    return '?'
  }
  return digit
}

const valuesInRow = (row: string): string =>
  splitIntoDigits(row).map(getDigit).join('')

export const convert = (text: string): string =>
  splitIntoRows(text).map(valuesInRow).join(',')
