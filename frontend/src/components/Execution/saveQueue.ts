const SETTLE_TIMEOUT_MS = 10_000
const READINESS_WAIT_MS = 4_000

let tail: Promise<unknown> = Promise.resolve()
let readinessTail: Promise<unknown> = Promise.resolve()

export function enqueueSave(save: () => Promise<void>): Promise<void> {
  const result = tail.then(save)
  tail = result.catch(() => undefined)
  return result
}

export function enqueueReadinessSave(save: () => Promise<void>): Promise<void> {
  const result = readinessTail.then(save)
  readinessTail = result.catch(() => undefined)
  return result
}

export function waitForReadinessSave(): Promise<void> {
  return new Promise((resolve) => {
    const timeout = window.setTimeout(resolve, READINESS_WAIT_MS)
    void readinessTail.then(() => {
      window.clearTimeout(timeout)
      resolve()
    })
  })
}

export function waitForPendingSaves(): Promise<void> {
  return new Promise((resolve, reject) => {
    const timeout = window.setTimeout(() => reject(new Error('Set saves are still pending')), SETTLE_TIMEOUT_MS)
    void tail.then(() => {
      window.clearTimeout(timeout)
      resolve()
    })
  })
}

export function resetSaveQueue(): void {
  tail = Promise.resolve()
  readinessTail = Promise.resolve()
}
