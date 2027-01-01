import { Triangle } from './triangle.ts'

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

function equalBoolean(actual: boolean, expected: boolean): void {
  if (actual !== expected) throw new Error(`expected ${expected}, got ${actual}`)
}

runCase("Triangle > equilateral triangle > all sides are equal", () => {
  const triangle = new Triangle(2, 2, 2)
  equalBoolean(triangle.isEquilateral, true)
})

runCase("Triangle > equilateral triangle > any side is unequal", () => {
  const triangle = new Triangle(2, 3, 2)
  equalBoolean(triangle.isEquilateral, false)
})

runCase("Triangle > equilateral triangle > no sides are equal", () => {
  const triangle = new Triangle(5, 4, 6)
  equalBoolean(triangle.isEquilateral, false)
})

runCase("Triangle > equilateral triangle > all zero sides is not a triangle", () => {
  const triangle = new Triangle(0, 0, 0)
  equalBoolean(triangle.isEquilateral, false)
})

runCase("Triangle > equilateral triangle > sides may be floats", () => {
  const triangle = new Triangle(0.5, 0.5, 0.5)
  equalBoolean(triangle.isEquilateral, true)
})

runCase("Triangle > isosceles triangle > last two sides are equal", () => {
  const triangle = new Triangle(3, 4, 4)
  equalBoolean(triangle.isIsosceles, true)
})

runCase("Triangle > isosceles triangle > first two sides are equal", () => {
  const triangle = new Triangle(4, 4, 3)
  equalBoolean(triangle.isIsosceles, true)
})

runCase("Triangle > isosceles triangle > first and last sides are equal", () => {
  const triangle = new Triangle(4, 3, 4)
  equalBoolean(triangle.isIsosceles, true)
})

runCase("Triangle > isosceles triangle > equilateral triangles are also isosceles", () => {
  const triangle = new Triangle(4, 4, 4)
  equalBoolean(triangle.isIsosceles, true)
})

runCase("Triangle > isosceles triangle > no sides are equal", () => {
  const triangle = new Triangle(2, 3, 4)
  equalBoolean(triangle.isIsosceles, false)
})

runCase("Triangle > isosceles triangle > first triangle inequality violation", () => {
  const triangle = new Triangle(1, 1, 3)
  equalBoolean(triangle.isIsosceles, false)
})

runCase("Triangle > isosceles triangle > second triangle inequality violation", () => {
  const triangle = new Triangle(1, 3, 1)
  equalBoolean(triangle.isIsosceles, false)
})

runCase("Triangle > isosceles triangle > third triangle inequality violation", () => {
  const triangle = new Triangle(3, 1, 1)
  equalBoolean(triangle.isIsosceles, false)
})

runCase("Triangle > isosceles triangle > sides may be floats", () => {
  const triangle = new Triangle(0.5, 0.4, 0.5)
  equalBoolean(triangle.isIsosceles, true)
})

runCase("Triangle > scalene triangle > no sides are equal", () => {
  const triangle = new Triangle(5, 4, 6)
  equalBoolean(triangle.isScalene, true)
})

runCase("Triangle > scalene triangle > all sides are equal", () => {
  const triangle = new Triangle(4, 4, 4)
  equalBoolean(triangle.isScalene, false)
})

runCase("Triangle > scalene triangle > first and second sides are equal", () => {
  const triangle = new Triangle(4, 4, 3)
  equalBoolean(triangle.isScalene, false)
})

runCase("Triangle > scalene triangle > first and third sides are equal", () => {
  const triangle = new Triangle(3, 4, 3)
  equalBoolean(triangle.isScalene, false)
})

runCase("Triangle > scalene triangle > second and third sides are equal", () => {
  const triangle = new Triangle(4, 3, 3)
  equalBoolean(triangle.isScalene, false)
})

runCase("Triangle > scalene triangle > may not violate triangle inequality", () => {
  const triangle = new Triangle(7, 3, 2)
  equalBoolean(triangle.isScalene, false)
})

runCase("Triangle > scalene triangle > sides may be floats", () => {
  const triangle = new Triangle(0.5, 0.4, 0.6)
  equalBoolean(triangle.isScalene, true)
})

console.log(`${passed} passed, ${failed} failed`)
