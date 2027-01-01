const LENGTH = 7
const CONT_BITS = 1 << LENGTH
const DATA_BITS = CONT_BITS - 1

function encodeOne(val: number): number[] {
  if (val === 0) return [0]
  const buf: number[] = []
  let left = val

  while (left !== 0) {
    const bits = (left & DATA_BITS) | (buf.length === 0 ? 0 : CONT_BITS)
    left = left >>> LENGTH
    buf.push(bits)
  }
  return buf.reverse()
}

function decodeOne(buf: number[]): number {
  let val = 0

  for (const byte of buf) {
    val = (val << LENGTH) | (byte & DATA_BITS)
  }
  return val >>> 0 // convert to unsigned 32-bit
}

export function encode(data: number[]): number[] {
  let buf: number[] = []

  for (const value of data) {
    buf = buf.concat(encodeOne(value))
  }
  return buf
}

export function decode(data: number[]): number[] {
  let start = 0
  const vals: number[] = []

  for (let i = 0; i < data.length; i++) {
    if ((~data[i] & CONT_BITS) !== 0) {
      vals.push(decodeOne(data.slice(start, i + 1)))
      start = i + 1
    }
  }
  if (start < data.length) {
    throw new Error('Incomplete sequence')
  }
  return vals
}
