import { Clock } from './clock.ts'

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

function equalBoolean(actual: boolean, expected: boolean): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

runCase("Clock > Creating a new clock with an initial time > on the hour", () => {
  equalString(new Clock(8).toString(), '08:00')
})

runCase("Clock > Creating a new clock with an initial time > past the hour", () => {
  equalString(new Clock(11, 9).toString(), '11:09')
})

runCase("Clock > Creating a new clock with an initial time > midnight is zero hours", () => {
  equalString(new Clock(24, 0).toString(), '00:00')
})

runCase("Clock > Creating a new clock with an initial time > hour rolls over", () => {
  equalString(new Clock(25, 0).toString(), '01:00')
})

runCase("Clock > Creating a new clock with an initial time > hour rolls over continuously", () => {
  equalString(new Clock(100, 0).toString(), '04:00')
})

runCase("Clock > Creating a new clock with an initial time > sixty minutes is next hour", () => {
  equalString(new Clock(1, 60).toString(), '02:00')
})

runCase("Clock > Creating a new clock with an initial time > minutes roll over", () => {
  equalString(new Clock(0, 160).toString(), '02:40')
})

runCase("Clock > Creating a new clock with an initial time > minutes roll over continuously", () => {
  equalString(new Clock(0, 1723).toString(), '04:43')
})

runCase("Clock > Creating a new clock with an initial time > hour and minutes roll over", () => {
  equalString(new Clock(25, 160).toString(), '03:40')
})

runCase("Clock > Creating a new clock with an initial time > hour and minutes roll over continuously", () => {
  equalString(new Clock(201, 3001).toString(), '11:01')
})

runCase("Clock > Creating a new clock with an initial time > hour and minutes roll over to exactly midnight", () => {
  equalString(new Clock(72, 8640).toString(), '00:00')
})

runCase("Clock > Creating a new clock with an initial time > negative hour", () => {
  equalString(new Clock(-1, 15).toString(), '23:15')
})

runCase("Clock > Creating a new clock with an initial time > negative hour rolls over", () => {
  equalString(new Clock(-25, 0).toString(), '23:00')
})

runCase("Clock > Creating a new clock with an initial time > negative hour rolls over continuously", () => {
  equalString(new Clock(-91, 0).toString(), '05:00')
})

runCase("Clock > Creating a new clock with an initial time > negative minutes", () => {
  equalString(new Clock(1, -40).toString(), '00:20')
})

runCase("Clock > Creating a new clock with an initial time > negative minutes rolls over", () => {
  equalString(new Clock(1, -160).toString(), '22:20')
})

runCase("Clock > Creating a new clock with an initial time > negative minutes rolls over continuously", () => {
  equalString(new Clock(1, -4820).toString(), '16:40')
})

runCase("Clock > Creating a new clock with an initial time > negative hour and minutes both roll over", () => {
  equalString(new Clock(-25, -160).toString(), '20:20')
})

runCase("Clock > Creating a new clock with an initial time > negative hour and minutes both roll over continuously", () => {
  equalString(new Clock(-121, -5810).toString(), '22:10')
})

runCase("Clock > Creating a new clock with an initial time > Adding and subtracting minutes > add minutes", () => {
  equalString(new Clock(10, 0).plus(3).toString(), '10:03')
})

runCase("Clock > Creating a new clock with an initial time > Adding and subtracting minutes > add no minutes", () => {
  equalString(new Clock(6, 41).plus(0).toString(), '06:41')
})

runCase("Clock > Creating a new clock with an initial time > Adding and subtracting minutes > add to next hour", () => {
  equalString(new Clock(0, 45).plus(40).toString(), '01:25')
})

runCase("Clock > Creating a new clock with an initial time > Adding and subtracting minutes > add more than one hour", () => {
  equalString(new Clock(10, 0).plus(61).toString(), '11:01')
})

runCase("Clock > Creating a new clock with an initial time > Adding and subtracting minutes > add more than two hours with carry", () => {
  equalString(new Clock(0, 45).plus(160).toString(), '03:25')
})

runCase("Clock > Creating a new clock with an initial time > Adding and subtracting minutes > add across midnight", () => {
  equalString(new Clock(23, 59).plus(2).toString(), '00:01')
})

runCase("Clock > Creating a new clock with an initial time > Adding and subtracting minutes > add more than one day (1500 min = 25 hrs)", () => {
  equalString(new Clock(5, 32).plus(1500).toString(), '06:32')
})

runCase("Clock > Creating a new clock with an initial time > Adding and subtracting minutes > add more than two days", () => {
  equalString(new Clock(1, 1).plus(3500).toString(), '11:21')
})

runCase("Clock > Creating a new clock with an initial time > Adding and subtracting minutes > subtract minutes", () => {
  equalString(new Clock(10, 3).minus(3).toString(), '10:00')
})

runCase("Clock > Creating a new clock with an initial time > Adding and subtracting minutes > subtract to previous hour", () => {
  equalString(new Clock(10, 3).minus(30).toString(), '09:33')
})

runCase("Clock > Creating a new clock with an initial time > Adding and subtracting minutes > subtract more than an hour", () => {
  equalString(new Clock(10, 3).minus(70).toString(), '08:53')
})

runCase("Clock > Creating a new clock with an initial time > Adding and subtracting minutes > subtract across midnight", () => {
  equalString(new Clock(0, 3).minus(4).toString(), '23:59')
})

runCase("Clock > Creating a new clock with an initial time > Adding and subtracting minutes > subtract more than two hours", () => {
  equalString(new Clock(0, 0).minus(160).toString(), '21:20')
})

runCase("Clock > Creating a new clock with an initial time > Adding and subtracting minutes > subtract more than two hours with borrow", () => {
  equalString(new Clock(6, 15).minus(160).toString(), '03:35')
})

runCase("Clock > Creating a new clock with an initial time > Adding and subtracting minutes > subtract more than one day (1500 min = 25 hrs)", () => {
  equalString(new Clock(5, 32).minus(1500).toString(), '04:32')
})

runCase("Clock > Creating a new clock with an initial time > Adding and subtracting minutes > subtract more than two days", () => {
  equalString(new Clock(2, 20).minus(3000).toString(), '00:20')
})

runCase("Clock > Creating a new clock with an initial time > Construct two separate clocks, set times, test if they are equal > clocks with same time", () => {
  equalBoolean(new Clock(15, 37).equals(new Clock(15, 37)), true)
})

runCase("Clock > Creating a new clock with an initial time > Construct two separate clocks, set times, test if they are equal > clocks a minute apart", () => {
  equalBoolean(new Clock(15, 36).equals(new Clock(15, 37)), false)
})

runCase("Clock > Creating a new clock with an initial time > Construct two separate clocks, set times, test if they are equal > clocks an hour apart", () => {
  equalBoolean(new Clock(14, 37).equals(new Clock(15, 37)), false)
})

runCase("Clock > Creating a new clock with an initial time > Construct two separate clocks, set times, test if they are equal > clocks with hour overflow", () => {
  equalBoolean(new Clock(10, 37).equals(new Clock(34, 37)), true)
})

runCase("Clock > Creating a new clock with an initial time > Construct two separate clocks, set times, test if they are equal > clocks with hour overflow by several days", () => {
  equalBoolean(new Clock(3, 11).equals(new Clock(99, 11)), true)
})

runCase("Clock > Creating a new clock with an initial time > Construct two separate clocks, set times, test if they are equal > clocks with negative hour", () => {
  equalBoolean(new Clock(22, 40).equals(new Clock(-2, 40)), true)
})

runCase("Clock > Creating a new clock with an initial time > Construct two separate clocks, set times, test if they are equal > clocks with negative hour that wraps", () => {
  equalBoolean(new Clock(17, 3).equals(new Clock(-31, 3)), true)
})

runCase("Clock > Creating a new clock with an initial time > Construct two separate clocks, set times, test if they are equal > clocks with negative hour that wraps multiple times", () => {
  equalBoolean(new Clock(13, 49).equals(new Clock(-83, 49)), true)
})

runCase("Clock > Creating a new clock with an initial time > Construct two separate clocks, set times, test if they are equal > clocks with minute overflow", () => {
  equalBoolean(new Clock(0, 1).equals(new Clock(0, 1441)), true)
})

runCase("Clock > Creating a new clock with an initial time > Construct two separate clocks, set times, test if they are equal > clocks with minute overflow by several days", () => {
  equalBoolean(new Clock(2, 2).equals(new Clock(2, 4322)), true)
})

runCase("Clock > Creating a new clock with an initial time > Construct two separate clocks, set times, test if they are equal > clocks with negative minute", () => {
  equalBoolean(new Clock(2, 40).equals(new Clock(3, -20)), true)
})

runCase("Clock > Creating a new clock with an initial time > Construct two separate clocks, set times, test if they are equal > clocks with negative minute that wraps", () => {
  equalBoolean(new Clock(4, 10).equals(new Clock(5, -1490)), true)
})

runCase("Clock > Creating a new clock with an initial time > Construct two separate clocks, set times, test if they are equal > clocks with negative minute that wraps multiple times", () => {
  equalBoolean(new Clock(6, 15).equals(new Clock(6, -4305)), true)
})

runCase("Clock > Creating a new clock with an initial time > Construct two separate clocks, set times, test if they are equal > clocks with negative hours and minutes", () => {
  equalBoolean(new Clock(7, 32).equals(new Clock(-12, -268)), true)
})

runCase("Clock > Creating a new clock with an initial time > Construct two separate clocks, set times, test if they are equal > clocks with negative hours and minutes that wrap", () => {
  equalBoolean(new Clock(18, 7).equals(new Clock(-54, -11513)), true)
})

console.log(`${passed} passed, ${failed} failed`)
