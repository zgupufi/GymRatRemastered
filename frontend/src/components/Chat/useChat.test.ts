import { act, renderHook, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { sendChatMessage } from '../../api/chat'
import { applySuggestion } from '../../api/coach'
import { announceWorkoutsChanged } from '../../lib/workoutsChanged'
import { saveChatEntries } from './chatStorage'
import { type ChatEntry, toHistory, useChat } from './useChat'

vi.mock('../../api/chat')
vi.mock('../../api/coach')
vi.mock('../../lib/workoutsChanged', () => ({ announceWorkoutsChanged: vi.fn() }))

function entry(id: number, kind: ChatEntry['kind'], content = `m${id}`): ChatEntry {
  return { id, kind, content }
}

describe('toHistory', () => {
  it('keeps only the last 10 messages', () => {
    const entries = Array.from({ length: 16 }, (_, index) => entry(index, index % 2 === 0 ? 'user' : 'assistant'))

    const history = toHistory(entries)

    expect(history).toHaveLength(10)
    expect(history[0]).toEqual({ role: 'User', content: 'm6' })
    expect(history[9]).toEqual({ role: 'Assistant', content: 'm15' })
  })

  it('never starts with an assistant message', () => {
    const entries = [
      entry(0, 'user'),
      ...Array.from({ length: 10 }, (_, index) => entry(index + 1, index % 2 === 0 ? 'assistant' : 'user')),
    ]

    const history = toHistory(entries)

    expect(history[0].role).toBe('User')
    expect(history).toHaveLength(9)
  })

  it('drops errors and the user message of a failed send', () => {
    const entries = [
      entry(0, 'user'),
      entry(1, 'assistant'),
      entry(2, 'user', 'failed'),
      entry(3, 'error'),
      entry(4, 'user', 'next'),
    ]

    expect(toHistory(entries)).toEqual([
      { role: 'User', content: 'm0' },
      { role: 'Assistant', content: 'm1' },
      { role: 'User', content: 'next' },
    ])
  })

  it('cuts long texts at 8000 characters', () => {
    const history = toHistory([entry(0, 'user', 'x'.repeat(9000))])

    expect(history[0].content).toHaveLength(8000)
  })

  it('is empty when there is no user message', () => {
    expect(toHistory([entry(0, 'assistant')])).toEqual([])
  })
})

describe('useChat persistence', () => {
  afterEach(() => {
    sessionStorage.clear()
    vi.resetAllMocks()
  })

  it('restores the conversation after a remount and keeps ids unique', async () => {
    vi.mocked(sendChatMessage).mockResolvedValue({ reply: 'Hello', workoutsChanged: false, suggestions: [] })
    const first = renderHook(() => useChat('ana'))
    await act(() => first.result.current.send('Hi'))
    first.unmount()

    const second = renderHook(() => useChat('ana'))
    expect(second.result.current.entries.map((item) => item.content)).toEqual(['Hi', 'Hello'])

    await act(() => second.result.current.send('Again'))
    await waitFor(() => expect(second.result.current.entries).toHaveLength(4))
    expect(new Set(second.result.current.entries.map((item) => item.id)).size).toBe(4)
  })

  it('drops a reply that lands after unmount', async () => {
    let resolve: (value: { reply: string; workoutsChanged: boolean; suggestions: never[] }) => void = () => {}
    vi.mocked(sendChatMessage).mockReturnValue(new Promise((done) => (resolve = done)))
    const first = renderHook(() => useChat('ana'))
    let sending: Promise<void> = Promise.resolve()
    act(() => {
      sending = first.result.current.send('Hi')
    })
    first.unmount()
    sessionStorage.clear()

    await act(async () => {
      resolve({ reply: 'Late reply', workoutsChanged: false, suggestions: [] })
      await sending
    })

    expect(sessionStorage.getItem('gymrat_chat_history')).toBeNull()
    expect(first.result.current.entries.map((item) => item.content)).toEqual(['Hi'])
  })

  it('writes nothing when a card action finishes after unmount', async () => {
    saveChatEntries('ana', [
      { id: 0, kind: 'user', content: 'Hi' },
      {
        id: 1,
        kind: 'assistant',
        content: 'Try',
        suggestions: [{ id: 's1', kind: 'ExerciseChange', status: 'Pending' } as never],
      },
    ])
    let finish: () => void = () => {}
    vi.mocked(applySuggestion).mockReturnValue(new Promise((done) => (finish = () => done(undefined))))
    const { result, unmount } = renderHook(() => useChat('ana'))
    let resolving: Promise<void> = Promise.resolve()
    act(() => {
      resolving = result.current.resolveSuggestion('s1', 'apply')
    })
    unmount()
    sessionStorage.clear()

    await act(async () => {
      finish()
      await resolving
    })

    expect(sessionStorage.getItem('gymrat_chat_history')).toBeNull()
    expect(announceWorkoutsChanged).not.toHaveBeenCalled()
  })

  it('ignores a conversation stored for another owner', () => {
    saveChatEntries('bogdan', [{ id: 0, kind: 'user', content: 'Secret' }])

    const { result } = renderHook(() => useChat('ana'))

    expect(result.current.entries).toEqual([])
  })

  it('sends one request when send is called twice quickly', async () => {
    vi.mocked(sendChatMessage).mockResolvedValue({ reply: 'Hello', workoutsChanged: false, suggestions: [] })
    const { result } = renderHook(() => useChat('ana'))

    await act(async () => {
      void result.current.send('One')
      void result.current.send('Two')
    })

    expect(sendChatMessage).toHaveBeenCalledTimes(1)
    expect(result.current.entries.map((item) => item.content)).toEqual(['One', 'Hello'])
  })

  it('stops waiting after the time limit and frees the input', async () => {
    vi.useFakeTimers()
    try {
      vi.mocked(sendChatMessage).mockImplementation(
        (_message, _history, signal) =>
          new Promise((_resolve, reject) => {
            signal?.addEventListener('abort', () => reject(new DOMException('aborted', 'AbortError')))
          }),
      )
      const { result } = renderHook(() => useChat('ana'))
      act(() => {
        void result.current.send('Slow')
      })

      await act(() => vi.advanceTimersByTimeAsync(125_000))

      const last = result.current.entries.at(-1)
      expect(last?.kind).toBe('error')
      expect(last?.content).toBe('The coach took too long. Check your workouts before you try again.')
      expect(result.current.pending).toBe(false)
    } finally {
      vi.useRealTimers()
    }
  })

  it('keeps later messages when an old error is retried', async () => {
    vi.mocked(sendChatMessage)
      .mockRejectedValueOnce(new Error('network'))
      .mockResolvedValueOnce({ reply: 'Second answer', workoutsChanged: false, suggestions: [] })
      .mockResolvedValueOnce({ reply: 'First answer', workoutsChanged: false, suggestions: [] })
    const { result } = renderHook(() => useChat('ana'))
    await act(() => result.current.send('First question'))
    await act(() => result.current.send('Second question'))
    const errorId = result.current.entries.find((item) => item.kind === 'error')?.id ?? -1

    await act(async () => {
      await result.current.retry(errorId)
    })

    expect(result.current.entries.map((item) => item.content)).toEqual([
      'Second question',
      'Second answer',
      'First question',
      'First answer',
    ])
  })

  it('shows an error with retry for a blank reply', async () => {
    vi.mocked(sendChatMessage).mockResolvedValue({ reply: '  ', workoutsChanged: false, suggestions: [] })
    const { result } = renderHook(() => useChat('ana'))

    await act(() => result.current.send('Hi'))

    const last = result.current.entries.at(-1)
    expect(last?.kind).toBe('error')
    expect(last?.retryText).toBe('Hi')
  })

  it('keeps the card of a blank reply and gives it a text', async () => {
    vi.mocked(sendChatMessage).mockResolvedValue({
      reply: '',
      workoutsChanged: false,
      suggestions: [{ id: 's1', kind: 'AddSet', status: 'Pending' } as never],
    })
    const { result } = renderHook(() => useChat('ana'))

    await act(() => result.current.send('Hi'))

    const last = result.current.entries.at(-1)
    expect(last?.kind).toBe('assistant')
    expect(last?.content).toBe('Here is what I prepared.')
    expect(last?.suggestions).toHaveLength(1)
  })

  it('says done for a blank reply that changed workouts', async () => {
    vi.mocked(sendChatMessage).mockResolvedValue({ reply: '', workoutsChanged: true, suggestions: [] })
    const { result } = renderHook(() => useChat('ana'))

    await act(() => result.current.send('Hi'))

    expect(result.current.entries.at(-1)).toMatchObject({ kind: 'assistant', content: 'Done.', workoutsChanged: true })
  })

  it('leaves blank entries out of the history of the next message', async () => {
    vi.mocked(sendChatMessage).mockResolvedValue({ reply: 'Fine', workoutsChanged: false, suggestions: [] })
    saveChatEntries('ana', [
      { id: 0, kind: 'user', content: 'Hi' },
      { id: 1, kind: 'assistant', content: '' },
    ])
    const { result } = renderHook(() => useChat('ana'))

    await act(() => result.current.send('Again'))

    expect(vi.mocked(sendChatMessage).mock.calls[0][1]).toEqual([{ role: 'User', content: 'Hi' }])
  })

  it('removes the stored conversation when it is cleared', async () => {
    vi.mocked(sendChatMessage).mockResolvedValue({ reply: 'Hello', workoutsChanged: false, suggestions: [] })
    const { result } = renderHook(() => useChat('ana'))
    await act(() => result.current.send('Hi'))
    expect(sessionStorage.getItem('gymrat_chat_history')).not.toBeNull()

    act(() => result.current.clear())

    expect(result.current.entries).toEqual([])
    expect(sessionStorage.getItem('gymrat_chat_history')).toBeNull()
  })

  it.each(['<tool_call><function=create_workout></function></tool_call>', 'Sure <function=create_workout>'])(
    'shows an error with retry instead of tool call markup',
    async (reply) => {
      vi.mocked(sendChatMessage).mockResolvedValue({ reply, workoutsChanged: false, suggestions: [] })
      const { result } = renderHook(() => useChat('ana'))

      await act(() => result.current.send('Build me a leg day'))

      const last = result.current.entries.at(-1)
      expect(last?.kind).toBe('error')
      expect(last?.retryText).toBe('Build me a leg day')
      expect(result.current.entries.some((item) => item.content.includes('tool_call'))).toBe(false)
    },
  )
})
