import { SplitSecondStopwatch } from './split-second-stopwatch.ts'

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

function equalStrings(actual: readonly string[], expected: readonly string[]): void {
  if (actual.length !== expected.length) {
    throw new Error(`expected ${expected.length} strings, got ${actual.length}`)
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

runCase("SplitSecondStopwatch > new stopwatch starts in ready state", () => {
  const stopwatch = new SplitSecondStopwatch()
  equalString(stopwatch.state, 'ready')
})

runCase("SplitSecondStopwatch > new stopwatch's current lap has no elapsed time", () => {
  const stopwatch = new SplitSecondStopwatch()
  equalString(stopwatch.currentLap, '00:00:00')
})

runCase("SplitSecondStopwatch > new stopwatch's total has no elapsed time", () => {
  const stopwatch = new SplitSecondStopwatch()
  equalString(stopwatch.total, '00:00:00')
})

runCase("SplitSecondStopwatch > new stopwatch does not have previous laps", () => {
  const stopwatch = new SplitSecondStopwatch()
  equalStrings(stopwatch.previousLaps, [])
})

runCase("SplitSecondStopwatch > start from ready state changes state to running", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  equalString(stopwatch.state, 'running')
})

runCase("SplitSecondStopwatch > start does not change previous laps", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  equalStrings(stopwatch.previousLaps, [])
})

runCase("SplitSecondStopwatch > start initiates time tracking for current lap", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  stopwatch.advanceTime('00:00:05')
  equalString(stopwatch.currentLap, '00:00:05')
})

runCase("SplitSecondStopwatch > start initiates time tracking for total", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  stopwatch.advanceTime('00:00:23')
  equalString(stopwatch.total, '00:00:23')
})

runCase("SplitSecondStopwatch > start cannot be called from running state", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  throwsMessage(() => { stopwatch.start() }, 'cannot start an already running stopwatch', false)
})

runCase("SplitSecondStopwatch > stop from running state changes state to stopped", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  stopwatch.stop()
  equalString(stopwatch.state, 'stopped')
})

runCase("SplitSecondStopwatch > stop pauses time tracking for current lap", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  stopwatch.advanceTime('00:00:05')
  stopwatch.stop()
  stopwatch.advanceTime('00:00:08')
  equalString(stopwatch.currentLap, '00:00:05')
})

runCase("SplitSecondStopwatch > stop pauses time tracking for total", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  stopwatch.advanceTime('00:00:13')
  stopwatch.stop()
  stopwatch.advanceTime('00:00:44')
  equalString(stopwatch.total, '00:00:13')
})

runCase("SplitSecondStopwatch > stop cannot be called from ready state", () => {
  const stopwatch = new SplitSecondStopwatch()
  throwsMessage(() => { stopwatch.stop() }, 'cannot stop a stopwatch that is not running', false)
})

runCase("SplitSecondStopwatch > stop cannot be called from stopped state", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  stopwatch.stop()
  throwsMessage(() => { stopwatch.stop() }, 'cannot stop a stopwatch that is not running', false)
})

runCase("SplitSecondStopwatch > start from stopped state changes state to running", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  stopwatch.stop()
  stopwatch.start()
  equalString(stopwatch.state, 'running')
})

runCase("SplitSecondStopwatch > start from stopped state resumes time tracking for current lap", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  stopwatch.advanceTime('00:01:20')
  stopwatch.stop()
  stopwatch.advanceTime('00:00:20')
  stopwatch.start()
  stopwatch.advanceTime('00:00:08')
  equalString(stopwatch.currentLap, '00:01:28')
})

runCase("SplitSecondStopwatch > start from stopped state resumes time tracking for total", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  stopwatch.advanceTime('00:00:23')
  stopwatch.stop()
  stopwatch.advanceTime('00:00:44')
  stopwatch.start()
  stopwatch.advanceTime('00:00:09')
  equalString(stopwatch.total, '00:00:32')
})

runCase("SplitSecondStopwatch > lap adds current lap to previous laps", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  stopwatch.advanceTime('00:01:38')
  stopwatch.lap()
  equalStrings(stopwatch.previousLaps, ['00:01:38'])
  stopwatch.advanceTime('00:00:44')
  stopwatch.lap()
  equalStrings(stopwatch.previousLaps, ['00:01:38', '00:00:44'])
})

runCase("SplitSecondStopwatch > lap resets current lap and resumes time tracking", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  stopwatch.advanceTime('00:08:22')
  stopwatch.lap()
  equalString(stopwatch.currentLap, '00:00:00')
  stopwatch.advanceTime('00:00:15')
  equalString(stopwatch.currentLap, '00:00:15')
})

runCase("SplitSecondStopwatch > lap continues time tracking for total", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  stopwatch.advanceTime('00:00:22')
  stopwatch.lap()
  stopwatch.advanceTime('00:00:33')
  equalString(stopwatch.total, '00:00:55')
})

runCase("SplitSecondStopwatch > lap cannot be called from ready state", () => {
  const stopwatch = new SplitSecondStopwatch()
  throwsMessage(() => { stopwatch.lap() }, 'cannot lap a stopwatch that is not running', false)
})

runCase("SplitSecondStopwatch > lap cannot be called from stopped state", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  stopwatch.stop()
  throwsMessage(() => { stopwatch.lap() }, 'cannot lap a stopwatch that is not running', false)
})

runCase("SplitSecondStopwatch > stop does not change previous laps", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  stopwatch.advanceTime('00:11:22')
  stopwatch.lap()
  equalStrings(stopwatch.previousLaps, ['00:11:22'])
  stopwatch.stop()
  equalStrings(stopwatch.previousLaps, ['00:11:22'])
})

runCase("SplitSecondStopwatch > reset from stopped state changes state to ready", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  stopwatch.stop()
  stopwatch.reset()
  equalString(stopwatch.state, 'ready')
})

runCase("SplitSecondStopwatch > reset resets current lap", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  stopwatch.advanceTime('00:00:10')
  stopwatch.stop()
  stopwatch.reset()
  equalString(stopwatch.currentLap, '00:00:00')
})

runCase("SplitSecondStopwatch > reset clears previous laps", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  stopwatch.advanceTime('00:00:10')
  stopwatch.lap()
  stopwatch.advanceTime('00:00:20')
  stopwatch.lap()
  equalStrings(stopwatch.previousLaps, ['00:00:10', '00:00:20'])
  stopwatch.stop()
  stopwatch.reset()
  equalStrings(stopwatch.previousLaps, [])
})

runCase("SplitSecondStopwatch > reset cannot be called from ready state", () => {
  const stopwatch = new SplitSecondStopwatch()
  throwsMessage(() => { stopwatch.reset() }, 'cannot reset a stopwatch that is not stopped', false)
})

runCase("SplitSecondStopwatch > reset cannot be called from running state", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  throwsMessage(() => { stopwatch.reset() }, 'cannot reset a stopwatch that is not stopped', false)
})

runCase("SplitSecondStopwatch > supports very long laps", () => {
  const stopwatch = new SplitSecondStopwatch()
  stopwatch.start()
  stopwatch.advanceTime('01:23:45')
  equalString(stopwatch.currentLap, '01:23:45')
  stopwatch.lap()
  equalStrings(stopwatch.previousLaps, ['01:23:45'])
  stopwatch.advanceTime('04:01:40')
  equalString(stopwatch.currentLap, '04:01:40')
  equalString(stopwatch.total, '05:25:25')
  stopwatch.lap()
  equalStrings(stopwatch.previousLaps, ['01:23:45', '04:01:40'])
  stopwatch.advanceTime('08:43:05')
  equalString(stopwatch.currentLap, '08:43:05')
  equalString(stopwatch.total, '14:08:30')
  stopwatch.lap()
  equalStrings(stopwatch.previousLaps, ['01:23:45', '04:01:40', '08:43:05'])
})

console.log(`${passed} passed, ${failed} failed`)
