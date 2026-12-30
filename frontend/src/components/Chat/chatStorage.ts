import type { ChatEntry } from './useChat'

const STORAGE_KEY = 'gymrat_chat_history'
const KINDS: ChatEntry['kind'][] = ['user', 'assistant', 'error']

function isChatEntry(value: unknown): value is ChatEntry {
  if (typeof value !== 'object' || value === null) {
    return false
  }
  const entry = value as ChatEntry
  return typeof entry.id === 'number' && KINDS.includes(entry.kind) && typeof entry.content === 'string'
}

export function loadChatEntries(owner: string): ChatEntry[] {
  try {
    const raw = sessionStorage.getItem(STORAGE_KEY)
    if (!raw) {
      return []
    }
    const parsed: unknown = JSON.parse(raw)
    if (typeof parsed === 'object' && parsed !== null && !Array.isArray(parsed)) {
      const stored = parsed as { owner?: unknown; entries?: unknown }
      if (stored.owner === owner && Array.isArray(stored.entries) && stored.entries.every(isChatEntry)) {
        return stored.entries
      }
    }
    clearChatEntries()
    return []
  } catch {
    return []
  }
}

export function saveChatEntries(owner: string, entries: ChatEntry[]): void {
  try {
    sessionStorage.setItem(STORAGE_KEY, JSON.stringify({ owner, entries }))
  } catch {
    return
  }
}

export function clearChatEntries(): void {
  try {
    sessionStorage.removeItem(STORAGE_KEY)
  } catch {
    return
  }
}
