import { Robot } from './robot-name.ts'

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

function check(condition: boolean, detail: string): void {
  if (!condition) throw new Error(detail)
}

function equalString(actual: string | undefined, expected: string | undefined): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

function equalNumber(actual: number | null | undefined, expected: number | null | undefined): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

function equalBoolean(actual: boolean, expected: boolean): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

const areSequential = (name1: string, name2: string): boolean => {
  const alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ'
  const alpha1 = name1.substring(0, 2)
  const alpha2 = name2.substring(0, 2)
  const num1 = Number(name1.substring(2, 5))
  const num2 = Number(name2.substring(2, 5))

  const numDiff = num2 - num1
  const alphaDiff =
    (alphabet.indexOf(alpha2.charAt(0)) - alphabet.indexOf(alpha1.charAt(0))) * 26 +
    (alphabet.indexOf(alpha2.charAt(1)) - alphabet.indexOf(alpha1.charAt(1)))

  const totalDiff = alphaDiff * 1000 + numDiff

  return Math.abs(totalDiff) <= 1
}

const NAME_RE = /^[A-Z]{2}\d{3}$/

const TOTAL_NUMBER_OF_NAMES =
  26 * // A-Z
  26 * // A-Z
  10 * // 0-9
  10 * // 0-9
  10

runCase("Robot > has a name", () => {
  const robot = new Robot()
  try {
    check(NAME_RE.test(robot.name), "expected robot.name to match NAME_RE")
  } finally {
    Robot.releaseNames()
  }
})

runCase("Robot > name is the same each time", () => {
  const robot = new Robot()
  try {
    equalString(robot.name, robot.name)
  } finally {
    Robot.releaseNames()
  }
})

runCase("Robot > different robots have different names", () => {
  const robot = new Robot()
  try {
    const differentRobot = new Robot()
    check(differentRobot.name !== robot.name, "expected different strings for differentRobot.name and robot.name")
  } finally {
    Robot.releaseNames()
  }
})

runCase("Robot > is able to reset the name", () => {
  const robot = new Robot()
  try {
    const originalName = robot.name

    robot.resetName()
    const newName = robot.name

    check(NAME_RE.test(newName), "expected newName to match NAME_RE")
    check(originalName !== newName, "expected different strings for originalName and newName")
  } finally {
    Robot.releaseNames()
  }
})

runCase("Robot > should set a unique name after reset", () => {
  const robot = new Robot()
  try {
    const NUMBER_OF_ROBOTS = 10000
    const usedNames = new Set<string>()

    usedNames.add(robot.name)
    for (let i = 0; i < NUMBER_OF_ROBOTS; i++) {
      robot.resetName()
      usedNames.add(robot.name)
    }

    equalNumber(usedNames.size, NUMBER_OF_ROBOTS + 1)
  } finally {
    Robot.releaseNames()
  }
})

runCase("Robot > new names should not be sequential", () => {
  const robot = new Robot()
  try {
    const name1 = robot.name
    const name2 = new Robot().name
    const name3 = new Robot().name
    equalBoolean(areSequential(name1, name1), true)
    equalBoolean(areSequential(name1, name2), false)
    equalBoolean(areSequential(name2, name3), false)
  } finally {
    Robot.releaseNames()
  }
})

runCase("Robot > names from reset should not be sequential", () => {
  const robot = new Robot()
  try {
    const name1 = robot.name
    robot.resetName()
    const name2 = robot.name
    robot.resetName()
    const name3 = robot.name
    equalBoolean(areSequential(name1, name2), false)
    equalBoolean(areSequential(name2, name3), false)
    equalBoolean(areSequential(name3, name3), true)
  } finally {
    Robot.releaseNames()
  }
})

runCase("Robot > uses all letters", () => {
  const robot = new Robot()
  try {
    let letters = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ'

    for (let i = 0; i < 1000 - 1; i += 1) {
      const newRobot = new Robot()
      const lettersInName = newRobot.name.slice(0, 2)
      letters = letters.replace(lettersInName.charAt(0), '')
      letters = letters.replace(lettersInName.charAt(1), '')

      if (letters.length === 0) {
        break
      }
    }
    equalString(letters, '')
  } finally {
    Robot.releaseNames()
  }
})

runCase("Robot > uses all numbers", () => {
  const robot = new Robot()
  try {
    let numbers = '0123456789'

    for (let i = 0; i < 1000 - 1; i += 1) {
      const newRobot = new Robot()
      const digitsInName = newRobot.name.slice(2, 5)
      numbers = numbers.replace(digitsInName.charAt(0), '')
      numbers = numbers.replace(digitsInName.charAt(1), '')
      numbers = numbers.replace(digitsInName.charAt(2), '')

      if (numbers.length === 0) {
        break
      }
    }
    equalString(numbers, '')
  } finally {
    Robot.releaseNames()
  }
})

runCase("Robot > all the names can be generated", () => {
  try {
    // Track the entire namespace without keeping 676,000 strings alive.
    const used: number[] = []
    for (let i = 0; i < TOTAL_NUMBER_OF_NAMES / 32; i++) used.push(0)
    for (let i = 0; i < TOTAL_NUMBER_OF_NAMES; i++) {
      const name = new Robot().name
      if (!NAME_RE.test(name)) throw new Error('invalid name ' + name)
      const pair = (name.charCodeAt(0) - 65) * 26 + name.charCodeAt(1) - 65
      const ordinal = pair * 1000 + Number(name.substring(2))
      const word = ordinal >>> 5
      const bit = 1 << (ordinal & 31)
      const flags = used.at(word)
      if (flags === undefined || (flags & bit) !== 0) throw new Error('duplicate name ' + name)
      used[word] = flags | bit
    }
  } finally {
    Robot.releaseNames()
  }
})

console.log(`${passed} passed, ${failed} failed`)
