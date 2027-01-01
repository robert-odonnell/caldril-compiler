import { encode, decode } from './variable-length-quantity.ts'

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

function equalNumbers(actual: readonly number[], expected: readonly number[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} numbers, got ${actual.length}`)
  }
  for (let i = 0; i < expected.length; i++) {
    const value = actual.at(i)
    if (value !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${value}`)
  }
}

function throwsMessage(action: () => void, expected: string, exact: boolean): void {
  try {
    action()
  } catch (error) {
    if (error instanceof Error) {
      const matches = exact ? error.message === expected : error.message.includes(expected)
      if (matches) return
      throw new Error(`expected error message ${expected}, got ${error.message}`)
    }
    throw new Error(`expected Error with message ${expected}, got a different exception`)
  }
  throw new Error(`expected Error with message ${expected}, but nothing was thrown`)
}

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > zero", () => {
  equalNumbers(encode([0]), [0])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > arbitrary single byte", () => {
  equalNumbers(encode([0x40]), [0x40])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > asymmetric single byte", () => {
  equalNumbers(encode([0x53]), [0x53])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > largest single byte", () => {
  equalNumbers(encode([0x7f]), [0x7f])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > smallest double byte", () => {
  equalNumbers(encode([0x80]), [0x81, 0])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > arbitrary double byte", () => {
  equalNumbers(encode([0x2000]), [0xc0, 0])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > asymmetric double byte", () => {
  equalNumbers(encode([0xad]), [0x81, 0x2d])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > largest double byte", () => {
  equalNumbers(encode([0x3fff]), [0xff, 0x7f])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > smallest triple byte", () => {
  equalNumbers(encode([0x4000]), [0x81, 0x80, 0])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > arbitrary triple byte", () => {
  equalNumbers(encode([0x100000]), [0xc0, 0x80, 0])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > asymmetric triple byte", () => {
  equalNumbers(encode([0x1d59c]), [0x87, 0xab, 0x1c])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > largest triple byte", () => {
  equalNumbers(encode([0x1fffff]), [0xff, 0xff, 0x7f])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > smallest quadruple byte", () => {
  equalNumbers(encode([0x200000]), [0x81, 0x80, 0x80, 0])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > arbitrary quadruple byte", () => {
  equalNumbers(encode([0x8000000]), [0xc0, 0x80, 0x80, 0])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > asymmetric quadruple byte", () => {
  equalNumbers(encode([0x357704]), [0x81, 0xd5, 0xee, 0x04])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > largest quadruple byte", () => {
  equalNumbers(encode([0xfffffff]), [0xff, 0xff, 0xff, 0x7f])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > smallest quintuple byte", () => {
  equalNumbers(encode([0x10000000]), [0x81, 0x80, 0x80, 0x80, 0])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > arbitrary quintuple byte", () => {
  equalNumbers(encode([0xff000000]), [0x8f, 0xf8, 0x80, 0x80, 0])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > asymmetric quintuple byte", () => {
  equalNumbers(encode([0x86656105]), [0x88, 0xb3, 0x95, 0xc2, 0x05])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > maximum 32-bit integer input", () => {
  equalNumbers(encode([0xffffffff]), [0x8f, 0xff, 0xff, 0xff, 0x7f])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > two single-byte values", () => {
  equalNumbers(encode([0x40, 0x7f]), [0x40, 0x7f])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > two multi-byte values", () => {
  equalNumbers(encode([0x4000, 0x123456]), [
    0x81, 0x80, 0, 0xc8, 0xe8, 0x56,
  ])
})

runCase("VariableLengthQuantity > Encode a series of integers, producing a series of bytes. > many multi-byte values", () => {
  const input = [0x2000, 0x123456, 0xfffffff, 0, 0x3fff, 0x4000]
  const expected = [
    0xc0, 0, 0xc8, 0xe8, 0x56, 0xff, 0xff, 0xff, 0x7f, 0, 0xff, 0x7f, 0x81,
    0x80, 0,
  ]
  equalNumbers(encode(input), expected)
})

runCase("VariableLengthQuantity > Decode a series of bytes, producing a series of integers. > one byte", () => {
  equalNumbers(decode([0x7f]), [0x7f])
})

runCase("VariableLengthQuantity > Decode a series of bytes, producing a series of integers. > two bytes", () => {
  equalNumbers(decode([0xc0, 0]), [0x2000])
})

runCase("VariableLengthQuantity > Decode a series of bytes, producing a series of integers. > three bytes", () => {
  equalNumbers(decode([0xff, 0xff, 0x7f]), [0x1fffff])
})

runCase("VariableLengthQuantity > Decode a series of bytes, producing a series of integers. > four bytes", () => {
  equalNumbers(decode([0x81, 0x80, 0x80, 0]), [0x200000])
})

runCase("VariableLengthQuantity > Decode a series of bytes, producing a series of integers. > maximum 32-bit integer", () => {
  equalNumbers(decode([0x8f, 0xff, 0xff, 0xff, 0x7f]), [0xffffffff])
})

runCase("VariableLengthQuantity > Decode a series of bytes, producing a series of integers. > incomplete sequence causes error", () => {
  throwsMessage(() => {
    decode([0xff])
  }, 'Incomplete sequence', false)
})

runCase("VariableLengthQuantity > Decode a series of bytes, producing a series of integers. > incomplete sequence causes error, even if value is zero", () => {
  throwsMessage(() => {
    decode([0x80])
  }, 'Incomplete sequence', false)
})

runCase("VariableLengthQuantity > Decode a series of bytes, producing a series of integers. > multiple values", () => {
  const input = [
    0xc0, 0, 0xc8, 0xe8, 0x56, 0xff, 0xff, 0xff, 0x7f, 0, 0xff, 0x7f, 0x81,
    0x80, 0,
  ]
  const expected = [0x2000, 0x123456, 0xfffffff, 0, 0x3fff, 0x4000]
  equalNumbers(decode(input), expected)
})

console.log(`${passed} passed, ${failed} failed`)
