import { afterEach, describe, expect, it, vi } from 'vitest'
import { clearChatEntries, loadChatEntries, saveChatEntries } from './chatStorage'

const entries = [
  { id: 0, kind: 'user' as const, content: 'Hi' },
  { id: 1, kind: 'assistant' as const, content: 'Hello', workoutsChanged: true },
]

describe('chatStorage', () => {
  afterEach(() => {
    sessionStorage.clear()
    vi.restoreAllMocks()
  })

  it('round-trips the saved entries and clears them', () => {
    saveChatEntries('ana', entries)
    expect(loadChatEntries('ana')).toEqual(entries)

    clearChatEntries()
    expect(loadChatEntries('ana')).toEqual([])
  })

  it.each([
    'not json',
    '{"a":1}',
    '{"owner":"ana","entries":[{"id":"x","kind":"user","content":"Hi"}]}',
    '{"owner":"ana","entries":[null]}',
    '[{"id":0,"kind":"user","content":"Hi"}]',
    '[]',
  ])('ignores invalid stored data %s', (raw) => {
    sessionStorage.setItem('gymrat_chat_history', raw)

    expect(loadChatEntries('ana')).toEqual([])
  })

  it('shows nothing of another owner and removes it', () => {
    saveChatEntries('ana', entries)

    expect(loadChatEntries('bogdan')).toEqual([])
    expect(sessionStorage.getItem('gymrat_chat_history')).toBeNull()
  })

  it('removes a chat stored in the old format', () => {
    sessionStorage.setItem('gymrat_chat_history', JSON.stringify(entries))

    expect(loadChatEntries('ana')).toEqual([])
    expect(sessionStorage.getItem('gymrat_chat_history')).toBeNull()
  })

  it('does not throw when storage is unavailable', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('blocked')
    })
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('blocked')
    })
    vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(() => {
      throw new Error('blocked')
    })

    expect(loadChatEntries('ana')).toEqual([])
    expect(() => saveChatEntries('ana', entries)).not.toThrow()
    expect(() => clearChatEntries()).not.toThrow()
  })
})
