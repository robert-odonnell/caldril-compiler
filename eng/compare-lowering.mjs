// Run the same tests in two checkouts with RILL_TS_KEEP_DIR set to separate,
// fresh directories. Then run node eng/compare-lowering.mjs BEFORE AFTER.
// Toolchain.KeepAsync numbers modules in parallel completion order. Match the
// multiset per test, including duplicate cases and their linked modules.
import { existsSync, readFileSync, readdirSync } from 'node:fs'
import { join } from 'node:path'

function modules(root) {
  const groups = new Map()
  for (const name of readdirSync(root).filter(name => name.endsWith('.rmod'))) {
    const stem = name.slice(0, -5)
    const key = stem.replace(/-\d+$/, '')
    const refs = join(root, stem + '.refs')
    const files = [join(root, name)]
    if (existsSync(refs)) files.push(...readdirSync(refs).sort().map(file => join(refs, file)))
    const group = groups.get(key) ?? []
    group.push({ name, files })
    groups.set(key, group)
  }
  if (!groups.size) throw Error('No modules in ' + root)
  return groups
}

const [before, after] = process.argv.slice(2).map(modules)
if (!before || !after) throw Error('Expected BEFORE and AFTER directories')
let matched = 0
for (const key of new Set([...before.keys(), ...after.keys()])) {
  const left = before.get(key) ?? []
  const right = after.get(key) ?? []
  for (const item of left) {
    const bytes = item.files.map(file => readFileSync(file))
    const at = right.findIndex(other => other.files.length === bytes.length &&
      other.files.every((file, i) => bytes[i].equals(readFileSync(file))))
    if (at < 0) {
      console.error('Unmatched before', item.name)
      process.exitCode = 1
    } else {
      right.splice(at, 1)
      matched++
    }
  }
  for (const item of right) {
    console.error('Unmatched after', item.name)
    process.exitCode = 1
  }
}
console.log(matched, 'byte-identical modules with their references')
