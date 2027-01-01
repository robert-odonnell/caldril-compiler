import { convert } from './all-your-base.ts'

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

runCase("Converter > single bit one to decimal", () => {
  equalNumbers(convert([1], 2, 10), [1])
})

runCase("Converter > binary to single decimal", () => {
  equalNumbers(convert([1, 0, 1], 2, 10), [5])
})

runCase("Converter > single decimal to binary", () => {
  equalNumbers(convert([5], 10, 2), [1, 0, 1])
})

runCase("Converter > binary to multiple decimal", () => {
  equalNumbers(convert([1, 0, 1, 0, 1, 0], 2, 10), [4, 2])
})

runCase("Converter > decimal to binary", () => {
  equalNumbers(convert([4, 2], 10, 2), [1, 0, 1, 0, 1, 0])
})

runCase("Converter > trinary to hexadecimal", () => {
  equalNumbers(convert([1, 1, 2, 0], 3, 16), [2, 10])
})

runCase("Converter > hexadecimal to trinary", () => {
  equalNumbers(convert([2, 10], 16, 3), [1, 1, 2, 0])
})

runCase("Converter > 15-bit integer", () => {
  equalNumbers(convert([3, 46, 60], 97, 73), [6, 10, 45])
})

runCase("Converter > empty list", () => {
  throwsMessage(() => {
    convert([], 2, 10)
  }, 'Input has wrong format', false)
})

runCase("Converter > single zero", () => {
  equalNumbers(convert([0], 10, 2), [0])
})

runCase("Converter > multiple zeros", () => {
  throwsMessage(() => {
    convert([0, 0, 0], 10, 2)
  }, 'Input has wrong format', false)
})

runCase("Converter > leading zeros", () => {
  throwsMessage(() => {
    convert([0, 6, 0], 7, 10)
  }, 'Input has wrong format', false)
})

runCase("Converter > negative digit", () => {
  throwsMessage(() => {
    convert([1, -1, 1, 0, 1, 0], 2, 10)
  }, 'Input has wrong format', false)
})

runCase("Converter > invalid positive digit", () => {
  throwsMessage(() => {
    convert([1, 2, 1, 0, 1, 0], 2, 10)
  }, 'Input has wrong format', false)
})

runCase("Converter > first base is one", () => {
  throwsMessage(() => {
    convert([], 1, 10)
  }, 'Wrong input base', false)
})

runCase("Converter > second base is one", () => {
  throwsMessage(() => {
    convert([1, 0, 1, 0, 1, 0], 2, 1)
  }, 'Wrong output base', false)
})

runCase("Converter > first base is zero", () => {
  throwsMessage(() => {
    convert([], 0, 10)
  }, 'Wrong input base', false)
})

runCase("Converter > second base is zero", () => {
  throwsMessage(() => {
    convert([7], 10, 0)
  }, 'Wrong output base', false)
})

runCase("Converter > first base is negative", () => {
  throwsMessage(() => {
    convert([1], -2, 10)
  }, 'Wrong input base', false)
})

runCase("Converter > second base is negative", () => {
  throwsMessage(() => {
    convert([1], 2, -7)
  }, 'Wrong output base', false)
})

runCase("Converter > both bases are negative", () => {
  throwsMessage(() => {
    convert([1], -2, -7)
  }, 'Wrong input base', false)
})

runCase("Converter > wrong output_base base not integer", () => {
  throwsMessage(() => {
    convert([0], 3, 2.5)
  }, 'Wrong output base', false)
})

console.log(`${passed} passed, ${failed} failed`)
