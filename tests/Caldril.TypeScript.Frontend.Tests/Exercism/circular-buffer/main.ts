import CircularBuffer, {
  BufferFullError,
  BufferEmptyError,
} from './circular-buffer.ts'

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

function throwsBufferEmptyError(action: () => void): void {
  try {
    action()
  } catch (error) {
    if (error instanceof BufferEmptyError) return
    if (error instanceof Error) throw new Error(`expected BufferEmptyError, got Error: ${error.message}`)
    throw new Error('expected BufferEmptyError, got a different exception')
  }
  throw new Error('expected BufferEmptyError, but nothing was thrown')
}

function throwsBufferFullError(action: () => void): void {
  try {
    action()
  } catch (error) {
    if (error instanceof BufferFullError) return
    if (error instanceof Error) throw new Error(`expected BufferFullError, got Error: ${error.message}`)
    throw new Error('expected BufferFullError, got a different exception')
  }
  throw new Error('expected BufferFullError, but nothing was thrown')
}

runCase("CircularBuffer > reading an empty buffer throws a BufferEmptyError", () => {
  const buffer = new CircularBuffer<string>(1)
  throwsBufferEmptyError(() => { buffer.read() })
})

runCase("CircularBuffer > write and read back one item", () => {
  const buffer = new CircularBuffer<string>(1)
  buffer.write('1')
  equalString(buffer.read(), '1')
  throwsBufferEmptyError(() => { buffer.read() })
})

runCase("CircularBuffer > write and read back multiple items", () => {
  const buffer = new CircularBuffer<string>(2)
  buffer.write('1')
  buffer.write('2')
  equalString(buffer.read(), '1')
  equalString(buffer.read(), '2')
  throwsBufferEmptyError(() => { buffer.read() })
})

runCase("CircularBuffer > clearing a buffer", () => {
  const buffer = new CircularBuffer<string>(2)
  buffer.write('1')
  buffer.write('2')
  buffer.clear()
  throwsBufferEmptyError(() => { buffer.read() })
  buffer.write('3')
  buffer.write('4')
  equalString(buffer.read(), '3')
  equalString(buffer.read(), '4')
})

runCase("CircularBuffer > alternate write and read", () => {
  const buffer = new CircularBuffer<string>(2)
  buffer.write('1')
  equalString(buffer.read(), '1')
  buffer.write('2')
  equalString(buffer.read(), '2')
})

runCase("CircularBuffer > reads back oldest item", () => {
  const buffer = new CircularBuffer<string>(3)
  buffer.write('1')
  buffer.write('2')
  buffer.read()
  buffer.write('3')
  equalString(buffer.read(), '2')
  equalString(buffer.read(), '3')
})

runCase("CircularBuffer > writing to a full buffer throws a BufferFullError", () => {
  const buffer = new CircularBuffer<string>(2)
  buffer.write('1')
  buffer.write('2')
  throwsBufferFullError(() => { buffer.write('A') })
})

runCase("CircularBuffer > forced writes over write oldest item in a full buffer", () => {
  const buffer = new CircularBuffer<string>(2)
  buffer.write('1')
  buffer.write('2')
  buffer.forceWrite('A')
  equalString(buffer.read(), '2')
  equalString(buffer.read(), 'A')
  throwsBufferEmptyError(() => { buffer.read() })
})

runCase("CircularBuffer > forced writes act like write in a non-full buffer", () => {
  const buffer = new CircularBuffer<string>(2)
  buffer.write('1')
  buffer.forceWrite('2')
  equalString(buffer.read(), '1')
  equalString(buffer.read(), '2')
  throwsBufferEmptyError(() => { buffer.read() })
})

runCase("CircularBuffer > alternate force write and read into full buffer", () => {
  const buffer = new CircularBuffer<string>(5)
  buffer.write('1')
  buffer.write('2')
  buffer.write('3')
  buffer.read()
  buffer.read()
  buffer.write('4')
  buffer.read()
  buffer.write('5')
  buffer.write('6')
  buffer.write('7')
  buffer.write('8')
  buffer.forceWrite('A')
  buffer.forceWrite('B')
  equalString(buffer.read(), '6')
  equalString(buffer.read(), '7')
  equalString(buffer.read(), '8')
  equalString(buffer.read(), 'A')
  equalString(buffer.read(), 'B')
  throwsBufferEmptyError(() => { buffer.read() })
})

console.log(`${passed} passed, ${failed} failed`)
