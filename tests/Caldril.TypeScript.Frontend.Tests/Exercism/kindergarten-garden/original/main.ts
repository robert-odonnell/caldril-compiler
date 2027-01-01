import { Garden } from './kindergarten-garden.ts'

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

function equalStrings(actual: readonly string[], expected: readonly string[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} strings, got ${actual.length}`)
  }
  for (let i = 0; i < expected.length; i++) {
    if (actual[i] !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${actual[i]}`)
  }
}

runCase("partial Garden > garden with single student", () => {
  equalStrings(new Garden('RC\nGG').plants('Alice'), [
    'radishes',
    'clover',
    'grass',
    'grass',
  ])
})

runCase("partial Garden > different garden with single student", () => {
  equalStrings(new Garden('VC\nRC').plants('Alice'), [
    'violets',
    'clover',
    'radishes',
    'clover',
  ])
})

runCase("partial Garden > garden with two students", () => {
  equalStrings(new Garden('VVCG\nVVRC').plants('Bob'), [
    'clover',
    'grass',
    'radishes',
    'clover',
  ])
})

runCase("partial Garden > multiple students for the same garden with three students > second student's garden", () => {
  equalStrings(new Garden('VVCCGG\nVVCCGG').plants('Bob'), [
    'clover',
    'clover',
    'clover',
    'clover',
  ])
})

runCase("partial Garden > multiple students for the same garden with three students > third student's garden", () => {
  equalStrings(new Garden('VVCCGG\nVVCCGG').plants('Charlie'), [
    'grass',
    'grass',
    'grass',
    'grass',
  ])
})

{
  const diagram = 'VRCGVVRVCGGCCGVRGCVCGCGV\nVRCCCGCRRGVCGCRVVCVGCGCV'

  const garden = new Garden(diagram)

  runCase("full garden > for Alice, first student's garden", () => {
    equalStrings(garden.plants('Alice'), [
      'violets',
      'radishes',
      'violets',
      'radishes',
    ])
  })

  runCase("full garden > for Bob, second student's garden", () => {
    equalStrings(garden.plants('Bob'), [
      'clover',
      'grass',
      'clover',
      'clover',
    ])
  })

  runCase("full garden > for Charlie", () => {
    equalStrings(garden.plants('Charlie'), [
      'violets',
      'violets',
      'clover',
      'grass',
    ])
  })

  runCase("full garden > for David", () => {
    equalStrings(garden.plants('David'), [
      'radishes',
      'violets',
      'clover',
      'radishes',
    ])
  })

  runCase("full garden > for Eve", () => {
    equalStrings(garden.plants('Eve'), [
      'clover',
      'grass',
      'radishes',
      'grass',
    ])
  })

  runCase("full garden > for Fred", () => {
    equalStrings(garden.plants('Fred'), [
      'grass',
      'clover',
      'violets',
      'clover',
    ])
  })

  runCase("full garden > for Ginny", () => {
    equalStrings(garden.plants('Ginny'), [
      'clover',
      'grass',
      'grass',
      'clover',
    ])
  })

  runCase("full garden > for Harriet", () => {
    equalStrings(garden.plants('Harriet'), [
      'violets',
      'radishes',
      'radishes',
      'violets',
    ])
  })

  runCase("full garden > for Ileana", () => {
    equalStrings(garden.plants('Ileana'), [
      'grass',
      'clover',
      'violets',
      'clover',
    ])
  })

  runCase("full garden > for Joseph", () => {
    equalStrings(garden.plants('Joseph'), [
      'violets',
      'clover',
      'violets',
      'grass',
    ])
  })

  runCase("full garden > for Kincaid, second to last student's garden", () => {
    equalStrings(garden.plants('Kincaid'), [
      'grass',
      'clover',
      'clover',
      'grass',
    ])
  })

  runCase("full garden > for Larry, last student's garden", () => {
    equalStrings(garden.plants('Larry'), [
      'grass',
      'violets',
      'clover',
      'violets',
    ])
  })
}

{
  const diagram = 'VCRRGVRG\nRVGCCGCV'

  const students = ['Samantha', 'Patricia', 'Xander', 'Roger']

  const garden = new Garden(diagram, students)

  runCase("disordered class > for Patricia", () => {
    equalStrings(garden.plants('Patricia'), [
      'violets',
      'clover',
      'radishes',
      'violets',
    ])
  })

  runCase("disordered class > for Roger", () => {
    equalStrings(garden.plants('Roger'), [
      'radishes',
      'radishes',
      'grass',
      'clover',
    ])
  })

  runCase("disordered class > for Samantha", () => {
    equalStrings(garden.plants('Samantha'), [
      'grass',
      'violets',
      'clover',
      'grass',
    ])
  })

  runCase("disordered class > for Xander", () => {
    equalStrings(garden.plants('Xander'), [
      'radishes',
      'grass',
      'clover',
      'violets',
    ])
  })
}

{
  const diagram = 'VCRRGVRG\nRVGCCGCV'

  const garden1 = new Garden(diagram, ['Alice', 'Bob', 'Charlie', 'Dan'])

  const garden2 = new Garden(diagram, ['Bob', 'Charlie', 'Dan', 'Erin'])

  runCase("Two gardens, different students > Bob and Charlie for each garden", () => {
    equalStrings(garden1.plants('Bob'), [
      'radishes',
      'radishes',
      'grass',
      'clover',
    ])
    equalStrings(garden2.plants('Bob'), [
      'violets',
      'clover',
      'radishes',
      'violets',
    ])
    equalStrings(garden1.plants('Charlie'), [
      'grass',
      'violets',
      'clover',
      'grass',
    ])
    equalStrings(garden2.plants('Charlie'), [
      'radishes',
      'radishes',
      'grass',
      'clover',
    ])
  })
}

console.log(`${passed} passed, ${failed} failed`)
