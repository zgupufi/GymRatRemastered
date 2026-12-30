import { existsSync, readFileSync } from 'node:fs'
import { join } from 'node:path'

const dist = join(import.meta.dirname, '..', 'dist')
const problems = []

function pngSize(path) {
  const header = readFileSync(path).subarray(16, 24)
  return `${header.readUInt32BE(0)}x${header.readUInt32BE(4)}`
}

function expectPng(src, size) {
  const path = join(dist, src)
  if (!existsSync(path)) {
    problems.push(`${src} is missing from dist`)
  } else if (pngSize(path) !== size) {
    problems.push(`${src} is ${pngSize(path)}, expected ${size}`)
  }
}

const manifestPath = join(dist, 'manifest.json')
if (!existsSync(manifestPath)) {
  problems.push('manifest.json is missing from dist')
} else {
  for (const icon of JSON.parse(readFileSync(manifestPath, 'utf8')).icons) {
    expectPng(icon.src, icon.sizes)
  }
}
expectPng('/apple-touch-icon.png', '180x180')

if (problems.length > 0) {
  console.error(problems.join('\n'))
  process.exit(1)
}
console.log('Manifest and icons are in dist with their declared sizes')
