import '@testing-library/jest-dom/vitest'
import { cleanup } from '@testing-library/react'
import { afterEach, vi } from 'vitest'
import { resetSaveQueue } from '../components/Execution/saveQueue'
import { resetOutbox } from '../components/Execution/setOutbox'

class TestIntersectionObserver {
  readonly root = null
  readonly rootMargin = ''
  readonly thresholds = []
  observe() {}
  unobserve() {}
  disconnect() {}
  takeRecords() {
    return []
  }
}

if (!('IntersectionObserver' in globalThis)) {
  Object.defineProperty(globalThis, 'IntersectionObserver', { value: TestIntersectionObserver, writable: true })
}

afterEach(() => {
  cleanup()
  resetSaveQueue()
  resetOutbox()
  localStorage.clear()
  vi.unstubAllGlobals()
})
