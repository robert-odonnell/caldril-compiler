import { GradeSchool } from './grade-school.ts'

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
    const value = actual.at(i)
    if (value !== expected[i]) throw new Error(`at index ${i}, expected ${expected[i]}, got ${value}`)
  }
}

type Roster = { [grade: string]: string[] }
function equalRoster(actual: Roster, expected: Roster): void {
  if (Object.keys(actual).length !== Object.keys(expected).length) throw new Error('number of grades in roster differs')
  for (const grade of Object.keys(expected)) {
    if (!Object.hasOwn(actual, grade)) throw new Error(`roster is missing grade ${grade}`)
    equalStrings(actual[grade], expected[grade])
  }
}

runCase("School > a new school has an empty roster", () => {
  const school = new GradeSchool()
  equalRoster(school.roster(), {})
})

runCase("School > adding a student adds them to the roster for the given grade", () => {
  const school = new GradeSchool()
  school.add('Aimee', 2)

  const expectedDb: Roster = { '2': ['Aimee'] }
  equalRoster(school.roster(), expectedDb)
})

runCase("School > adding more students to the same grade adds them to the roster", () => {
  const school = new GradeSchool()
  school.add('Blair', 2)
  school.add('James', 2)
  school.add('Paul', 2)

  const expectedDb: Roster = { '2': ['Blair', 'James', 'Paul'] }
  equalRoster(school.roster(), expectedDb)
})

runCase("School > adding students to different grades adds them to the roster", () => {
  const school = new GradeSchool()
  school.add('Chelsea', 3)
  school.add('Logan', 7)

  const expectedDb: Roster = { '3': ['Chelsea'], '7': ['Logan'] }
  equalRoster(school.roster(), expectedDb)
})

runCase("School > grade returns the students in that grade in alphabetical order", () => {
  const school = new GradeSchool()
  school.add('Franklin', 5)
  school.add('Bradley', 5)
  school.add('Jeff', 1)

  const expectedStudents = ['Bradley', 'Franklin']
  equalStrings(school.grade(5), expectedStudents)
})

runCase("School > grade returns an empty array if there are no students in that grade", () => {
  const school = new GradeSchool()
  equalStrings(school.grade(1), [])
})

runCase("School > the students names in each grade in the roster are sorted", () => {
  const school = new GradeSchool()
  school.add('Jennifer', 4)
  school.add('Kareem', 6)
  school.add('Christopher', 4)
  school.add('Kyle', 3)

  const expectedSortedStudents: Roster = {
    '3': ['Kyle'],
    '4': ['Christopher', 'Jennifer'],
    '6': ['Kareem'],
  }
  equalRoster(school.roster(), expectedSortedStudents)
})

runCase("School > roster cannot be modified outside of module", () => {
  const school = new GradeSchool()
  school.add('Aimee', 2)
  const roster = school.roster()
  try {
    const second: string[] | undefined = roster['2']
    if (second === undefined) throw new Error('Missing grade')
    second.push('Oops.')
  } catch {
    /* empty */
  }
  const expectedDb: Roster = { '2': ['Aimee'] }
  equalRoster(school.roster(), expectedDb)
})

runCase("School > roster cannot be modified outside of module using grade()", () => {
  const school = new GradeSchool()
  school.add('Aimee', 2)
  try {
    school.grade(2).push('Oops.')
  } catch {
    /* empty */
  }
  const expectedDb: Roster = { '2': ['Aimee'] }
  equalRoster(school.roster(), expectedDb)
})

runCase("School > a student can't be in two different grades", () => {
  const school = new GradeSchool()
  school.add('Aimee', 2)
  school.add('Aimee', 1)

  equalStrings(school.grade(2), [])
})

console.log(`${passed} passed, ${failed} failed`)
