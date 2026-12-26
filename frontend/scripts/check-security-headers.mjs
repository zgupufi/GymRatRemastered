import { readFileSync } from 'node:fs'

const vercel = JSON.parse(readFileSync(new URL('../vercel.json', import.meta.url), 'utf8'))
const nginx = readFileSync(new URL('../security-headers.conf', import.meta.url), 'utf8')

const fromVercel = new Map(
  vercel.headers.find((rule) => rule.source === '/(.*)').headers.map(({ key, value }) => [key, value]),
)
const fromNginx = new Map(
  [...nginx.matchAll(/^add_header ([A-Za-z-]+) "(.*)" always;$/gm)].map(([, key, value]) => [key, value]),
)

const problems = []
for (const key of new Set([...fromVercel.keys(), ...fromNginx.keys()])) {
  if (fromVercel.get(key) !== fromNginx.get(key)) {
    problems.push(
      `${key} differs.\n  vercel.json:           ${fromVercel.get(key)}\n  security-headers.conf: ${fromNginx.get(key)}`,
    )
  }
}

if (problems.length > 0) {
  console.error(`The security headers of vercel.json and security-headers.conf must agree.\n${problems.join('\n')}`)
  process.exit(1)
}

console.log(`Security headers agree (${fromVercel.size} headers).`)
