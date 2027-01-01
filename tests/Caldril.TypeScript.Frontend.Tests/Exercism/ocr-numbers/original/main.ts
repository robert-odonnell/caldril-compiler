import { convert } from './ocr-numbers.ts'

let passed = 0
let failed = 0

function runCase(label: string, body: () => void): void {
  try {
    body()
    passed++
    console.log(`ok ${label}`)
  } catch (error) {
    failed++
    const detail = error instanceof Error ? error.message : 'unexpected thrown object'
    console.log(`FAIL ${label}: ${detail}`)
  }
}

function equalString(actual: string | undefined, expected: string | undefined): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

runCase("ocr > recognizes zero", () => {
  equalString(convert(' _ \n' + '| |\n' + '|_|\n' + '   '), '0')
})

runCase("ocr > recognizes one", () => {
  equalString(convert('   \n' + '  |\n' + '  |\n' + '   '), '1')
})

runCase("ocr > recognizes two", () => {
  equalString(convert(' _ \n' + ' _|\n' + '|_ \n' + '   '), '2')
})

runCase("ocr > recognizes three", () => {
  equalString(convert(' _ \n' + ' _|\n' + ' _|\n' + '   '), '3')
})

runCase("ocr > recognizes four", () => {
  equalString(convert('   \n' + '|_|\n' + '  |\n' + '   '), '4')
})

runCase("ocr > recognizes five", () => {
  equalString(convert(' _ \n' + '|_ \n' + ' _|\n' + '   '), '5')
})

runCase("ocr > recognizes six", () => {
  equalString(convert(' _ \n' + '|_ \n' + '|_|\n' + '   '), '6')
})

runCase("ocr > recognizes seven", () => {
  equalString(convert(' _ \n' + '  |\n' + '  |\n' + '   '), '7')
})

runCase("ocr > recognizes eight", () => {
  equalString(convert(' _ \n' + '|_|\n' + '|_|\n' + '   '), '8')
})

runCase("ocr > recognizes nine", () => {
  equalString(convert(' _ \n' + '|_|\n' + ' _|\n' + '   '), '9')
})

runCase("ocr > recognizes ten", () => {
  equalString(convert('    _ \n' + '  || |\n' + '  ||_|\n' + '      '), '10')
})

runCase("ocr > identifies garble", () => {
  equalString(convert('   \n' + '| |\n' + '| |\n' + '   '), '?')
})

runCase("ocr > converts 110101100", () => {
  equalString(convert(
      '       _     _        _  _ \n' +
        '  |  || |  || |  |  || || |\n' +
        '  |  ||_|  ||_|  |  ||_||_|\n' +
        '                           '
    ), '110101100')
})

runCase("ocr > identifies garble mixed in", () => {
  equalString(convert(
      '       _     _           _ \n' +
        '  |  || |  || |     || || |\n' +
        '  |  | _|  ||_|  |  ||_||_|\n' +
        '                           '
    ), '11?10?1?0')
})

runCase("ocr > converts 1234567890", () => {
  equalString(convert(
      '    _  _     _  _  _  _  _  _ \n' +
        '  | _| _||_||_ |_   ||_||_|| |\n' +
        '  ||_  _|  | _||_|  ||_| _||_|\n' +
        '                              '
    ), '1234567890')
})

runCase("ocr > converts 123 456 789", () => {
  equalString(convert(
      '    _  _ \n' +
        '  | _| _|\n' +
        '  ||_  _|\n' +
        '         \n' +
        '    _  _ \n' +
        '|_||_ |_ \n' +
        '  | _||_|\n' +
        '         \n' +
        ' _  _  _ \n' +
        '  ||_||_|\n' +
        '  ||_| _|\n' +
        '         '
    ), '123,456,789')
})

console.log(`${passed} passed, ${failed} failed`)
