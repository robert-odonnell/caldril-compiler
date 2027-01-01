import { Gigasecond } from './gigasecond.ts'

// spec: 03-profile.html §5, §7 Q5. Compare UTC instants by their epoch milliseconds.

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

runCase("Gigasecond > date only specification of time", () => {
  const gs = new Gigasecond(new Date(Date.parse('2011-04-25')))
  const expectedDate = new Date(Date.parse('2043-01-01T01:46:40Z'))
  if (gs.date().getTime() !== expectedDate.getTime()) throw new Error("wrong instant")
})

runCase("Gigasecond > second test for date only specification of time", () => {
  const gs = new Gigasecond(new Date(Date.parse('1977-06-13')))
  const expectedDate = new Date(Date.parse('2009-02-19T01:46:40Z'))
  if (gs.date().getTime() !== expectedDate.getTime()) throw new Error("wrong instant")
})

runCase("Gigasecond > third test for date only specification of time", () => {
  const gs = new Gigasecond(new Date(Date.parse('1959-07-19')))
  const expectedDate = new Date(Date.parse('1991-03-27T01:46:40Z'))
  if (gs.date().getTime() !== expectedDate.getTime()) throw new Error("wrong instant")
})

runCase("Gigasecond > full time specified", () => {
  const gs = new Gigasecond(new Date(Date.parse('2015-01-24T22:00:00Z')))
  const expectedDate = new Date(Date.parse('2046-10-02T23:46:40Z'))
  if (gs.date().getTime() !== expectedDate.getTime()) throw new Error("wrong instant")
})

runCase("Gigasecond > full time with day roll-over", () => {
  const gs = new Gigasecond(new Date(Date.parse('2015-01-24T23:59:59Z')))
  const expectedDate = new Date(Date.parse('2046-10-03T01:46:39Z'))
  if (gs.date().getTime() !== expectedDate.getTime()) throw new Error("wrong instant")
})

runCase("Gigasecond > does not mutate the input", () => {
  const gs = new Gigasecond(new Date(Date.parse('2015-01-24T23:59:59Z')))
  const expectedDate = new Date(Date.parse('2046-10-03T01:46:39Z'))
  gs.date()
  if (gs.date().getTime() !== expectedDate.getTime()) throw new Error("wrong instant")
})

console.log(`${passed} passed, ${failed} failed`)
