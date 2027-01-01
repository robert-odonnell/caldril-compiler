import { Robot, InvalidInputError } from './robot-simulator.ts'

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

function equalNumbers(actual: readonly number[], expected: readonly number[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} numbers, got ${actual.length}`)
  }
  for (let i = 0; i < expected.length; i++) {
    const value = actual.at(i)
    if (value !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${value}`)
  }
}

function throwsInvalidInputError(action: () => void): void {
  try {
    action()
  } catch (error) {
    if (error instanceof InvalidInputError && error instanceof Error) return
    if (error instanceof Error) throw new Error(`expected InvalidInputError, got Error: ${error.message}`)
    throw new Error('expected InvalidInputError, got a different exception')
  }
  throw new Error('expected InvalidInputError, but nothing was thrown')
}

function turnRight(robot: Robot): void {
  robot.evaluate('R')
}

function turnLeft(robot: Robot): void {
  robot.evaluate('L')
}

function advance(robot: Robot): void {
  robot.evaluate('A')
}

runCase("Robot > Create robot > facing north by default", () => {
  const robot = new Robot()
  equalString(robot.bearing, 'north')
})

runCase("Robot > Create robot > facing east", () => {
  const robot = new Robot()
  robot.place({ direction: 'east', x: 0, y: 0 })

  equalString(robot.bearing, 'east')
})

runCase("Robot > Create robot > facing west, at origin", () => {
  const robot = new Robot()
  robot.place({ direction: 'west', x: 0, y: 0 })

  equalString(robot.bearing, 'west')
  equalNumbers(robot.coordinates, [0, 0])
})

runCase("Robot > Create robot > at negative position facing south", () => {
  const robot = new Robot()
  robot.place({ direction: 'south', x: -1, y: -1 })

  equalString(robot.bearing, 'south')
  equalNumbers(robot.coordinates, [-1, -1])
})

runCase("Robot > Create robot > invalid robot bearing", () => {
  const robot = new Robot()

  
  throwsInvalidInputError(() => { robot.place({ direction: 'crood', x: 0, y: 0 }) })
})

{
  const robot = new Robot()

  runCase("Robot > Rotating clockwise > changes north to east", () => {
    robot.place({ direction: 'north', x: 0, y: 0 })

    turnRight(robot)

    equalString(robot.bearing, 'east')
    equalNumbers(robot.coordinates, [0, 0])
  })

  runCase("Robot > Rotating clockwise > changes east to south", () => {
    robot.place({ direction: 'east', x: 0, y: 0 })

    turnRight(robot)

    equalString(robot.bearing, 'south')
    equalNumbers(robot.coordinates, [0, 0])
  })

  runCase("Robot > Rotating clockwise > changes south to west", () => {
    robot.place({ direction: 'south', x: 0, y: 0 })

    turnRight(robot)

    equalString(robot.bearing, 'west')
    equalNumbers(robot.coordinates, [0, 0])
  })

  runCase("Robot > Rotating clockwise > changes west to north", () => {
    robot.place({ direction: 'west', x: 0, y: 0 })

    turnRight(robot)

    equalString(robot.bearing, 'north')
    equalNumbers(robot.coordinates, [0, 0])
  })
}

{
  const robot = new Robot()

  runCase("Robot > Rotating counter-clockwise > changes north to west", () => {
    robot.place({ direction: 'north', x: 0, y: 0 })

    turnLeft(robot)

    equalString(robot.bearing, 'west')
    equalNumbers(robot.coordinates, [0, 0])
  })

  runCase("Robot > Rotating counter-clockwise > changes west to south", () => {
    robot.place({ direction: 'west', x: 0, y: 0 })

    turnLeft(robot)

    equalString(robot.bearing, 'south')
    equalNumbers(robot.coordinates, [0, 0])
  })

  runCase("Robot > Rotating counter-clockwise > changes south to east", () => {
    robot.place({ direction: 'south', x: 0, y: 0 })

    turnLeft(robot)

    equalString(robot.bearing, 'east')
    equalNumbers(robot.coordinates, [0, 0])
  })

  runCase("Robot > Rotating counter-clockwise > changes east to north", () => {
    robot.place({ direction: 'east', x: 0, y: 0 })

    turnLeft(robot)

    equalString(robot.bearing, 'north')
    equalNumbers(robot.coordinates, [0, 0])
  })
}

{
  const robot = new Robot()

  runCase("Robot > Moving forward one > advance when facing north", () => {
    robot.place({ direction: 'north', x: 0, y: 0 })

    advance(robot)

    equalNumbers(robot.coordinates, [0, 1])
    equalString(robot.bearing, 'north')
  })

  runCase("Robot > Moving forward one > advance when facing south", () => {
    robot.place({ direction: 'south', x: 0, y: 0 })

    advance(robot)

    equalNumbers(robot.coordinates, [0, -1])
    equalString(robot.bearing, 'south')
  })

  runCase("Robot > Moving forward one > advance when facing east", () => {
    robot.place({ direction: 'east', x: 0, y: 0 })

    advance(robot)

    equalNumbers(robot.coordinates, [1, 0])
    equalString(robot.bearing, 'east')
  })

  runCase("Robot > Moving forward one > advance when facing west", () => {
    robot.place({ direction: 'west', x: 0, y: 0 })

    advance(robot)

    equalNumbers(robot.coordinates, [-1, 0])
    equalString(robot.bearing, 'west')
  })
}

{
  const robot = new Robot()

  runCase("Robot > Follow series of instructions > moving east and north from README", () => {
    robot.place({ x: 7, y: 3, direction: 'north' })

    robot.evaluate('RAALAL')

    equalNumbers(robot.coordinates, [9, 4])
    equalString(robot.bearing, 'west')
  })

  runCase("Robot > Follow series of instructions > moving west and north", () => {
    robot.place({ x: 0, y: 0, direction: 'north' })

    robot.evaluate('LAAARALA')

    equalNumbers(robot.coordinates, [-4, 1])
    equalString(robot.bearing, 'west')
  })

  runCase("Robot > Follow series of instructions > moving west and south", () => {
    robot.place({ x: 2, y: -7, direction: 'east' })

    robot.evaluate('RRAAAAALA')

    equalNumbers(robot.coordinates, [-3, -8])
    equalString(robot.bearing, 'south')
  })

  runCase("Robot > Follow series of instructions > moving east and north", () => {
    robot.place({ x: 8, y: 4, direction: 'south' })

    robot.evaluate('LAAARRRALLLL')

    equalNumbers(robot.coordinates, [11, 5])
    equalString(robot.bearing, 'north')
  })

  runCase("Robot > Follow series of instructions > instruct many robots", () => {
    const robot1 = new Robot()
    const robot2 = new Robot()
    const robot3 = new Robot()
    robot1.place({ x: 0, y: 0, direction: 'north' })
    robot2.place({ x: 2, y: -7, direction: 'east' })
    robot3.place({ x: 8, y: 4, direction: 'south' })

    robot1.evaluate('LAAARALA')
    robot2.evaluate('RRAAAAALA')
    robot3.evaluate('LAAARRRALLLL')

    equalNumbers(robot1.coordinates, [-4, 1])
    equalString(robot1.bearing, 'west')

    equalNumbers(robot2.coordinates, [-3, -8])
    equalString(robot2.bearing, 'south')

    equalNumbers(robot3.coordinates, [11, 5])
    equalString(robot3.bearing, 'north')
  })
}

console.log(`${passed} passed, ${failed} failed`)
