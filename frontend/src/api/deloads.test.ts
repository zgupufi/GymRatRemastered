import { afterEach, describe, expect, it, vi } from 'vitest'
import { acceptDeload, declineDeload, endDeload, getDeloads } from './deloads'

function stubFetch(response: () => Response) {
  const fetchMock = vi.fn<typeof fetch>().mockImplementation(() => Promise.resolve(response()))
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

describe('deloads api', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('lists the current deloads', async () => {
    const fetchMock = stubFetch(() => Response.json({ items: [], page: 1, pageSize: 100, totalCount: 0 }))

    expect(await getDeloads()).toEqual({ items: [], page: 1, pageSize: 100, totalCount: 0 })
    expect(fetchMock.mock.calls[0][0]).toBe('/api/deloads?pagination.pageSize=100')
  })

  it('gives up on a deload answer after 15 seconds', async () => {
    const timeout = vi.spyOn(AbortSignal, 'timeout')
    stubFetch(() => new Response(null, { status: 204 }))

    await acceptDeload('w1', 'e1')
    await declineDeload('w1', 'e1')
    await endDeload('d1')

    expect(timeout).toHaveBeenCalledTimes(3)
    expect(timeout).toHaveBeenCalledWith(15_000)
    timeout.mockRestore()
  })

  it('accepts, declines and ends a deload', async () => {
    const fetchMock = stubFetch(() => new Response(null, { status: 204 }))

    await acceptDeload('w1', 'e1')
    await declineDeload('w1', 'e1')
    await endDeload('d1')

    expect(fetchMock.mock.calls.map((call) => [call[0], call[1]?.method, call[1]?.body])).toEqual([
      ['/api/deloads', 'POST', '{"workoutId":"w1","exerciseId":"e1"}'],
      ['/api/deloads/decline', 'POST', '{"workoutId":"w1","exerciseId":"e1"}'],
      ['/api/deloads/d1/end', 'POST', '{}'],
    ])
  })
})
