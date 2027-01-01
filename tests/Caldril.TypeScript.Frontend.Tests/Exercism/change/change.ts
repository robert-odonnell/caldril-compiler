export const findFewestCoins = (coins: number[], target: number): number[] => {
  if (target < 0) throw new Error("target can't be negative")

  if (target === 0) return []

  const queue = [0]
  const visited = new Map<number, number[]>()
  visited.set(0, [])

  while (queue.length > 0) {
    const initialBalance = queue.shift()
    if (initialBalance === undefined) break
    const prior = visited.get(initialBalance)
    if (prior === undefined) throw new Error('Missing balance')

    for (const coin of coins) {
      const updatedBalance = initialBalance + coin

      if (updatedBalance > target || visited.has(updatedBalance)) continue

      const usedCoins = [...prior, coin]

      if (updatedBalance === target) {
        return usedCoins.sort((a, b) => a - b)
      }

      visited.set(updatedBalance, usedCoins)
      queue.push(updatedBalance)
    }
  }

  throw new Error("can't make target with given coins")
}
