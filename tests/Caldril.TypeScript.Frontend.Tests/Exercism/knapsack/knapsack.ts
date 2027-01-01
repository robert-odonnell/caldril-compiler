type Item = {
  weight: number
  value: number
}

export function maximumValue({
  maximumWeight,
  items,
}: {
  maximumWeight: number
  items: Item[]
}): number {
  // Each row considers one more item. Read only the preceding row so
  // an item can never be added twice, even if it has zero weight.
  let previous: number[] = []
  for (let capacity = 0; capacity <= maximumWeight; capacity++) previous.push(0)
  for (const item of items) {
    const next: number[] = []
    for (let capacity = 0; capacity <= maximumWeight; capacity++) {
      const skip = previous.at(capacity) ?? 0
      if (capacity < item.weight) next.push(skip)
      else next.push(Math.max(skip, item.value + (previous.at(capacity - item.weight) ?? 0)))
    }
    previous = next
  }
  return previous.at(maximumWeight) ?? 0
}
