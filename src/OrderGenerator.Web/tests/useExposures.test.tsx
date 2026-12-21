import { act, renderHook, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { EXPOSURES_TIMEOUT_MS, useExposures } from '../src/useExposures'

const EXPOSURES = ['PETR4', 'VALE3', 'VIIA4'].map((symbol) => ({
  symbol,
  currentExposure: 0,
  limit: 100_000_000,
  utilizationPercentage: 0,
}))

const ok = () => new Response(JSON.stringify(EXPOSURES), { status: 200 })

/** Never answers, but rejects when aborted, as fetch does. */
function pendingUntilAborted(_url: string, init: RequestInit) {
  return new Promise<Response>((_, reject) =>
    init.signal?.addEventListener('abort', () => reject(new DOMException('Aborted', 'AbortError'))),
  )
}

afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

describe('useExposures', () => {
  it('given a mounted hook, when the query answers, then holds the exposures', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok()))

    const { result } = renderHook(() => useExposures())

    expect(result.current.loading).toBe(true)
    await waitFor(() => expect(result.current.loading).toBe(false))
    expect(result.current.exposures).toHaveLength(3)
    expect(result.current.failed).toBe(false)
  })

  it('given loaded exposures, when a refresh fails, then keeps them', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValueOnce(ok()).mockResolvedValueOnce(new Response(null, { status: 500 })))
    const { result } = renderHook(() => useExposures())
    await waitFor(() => expect(result.current.exposures).not.toBeNull())

    act(() => result.current.refresh())

    await waitFor(() => expect(result.current.failed).toBe(true))
    expect(result.current.exposures).toHaveLength(3)
    expect(result.current.loading).toBe(false)
  })

  it('given a query without answer, when the time limit passes, then it is aborted and fails', async () => {
    vi.useFakeTimers()
    const fetchMock = vi.fn(pendingUntilAborted)
    vi.stubGlobal('fetch', fetchMock)
    const { result } = renderHook(() => useExposures())

    await act(() => vi.advanceTimersByTimeAsync(EXPOSURES_TIMEOUT_MS - 1))
    expect(result.current.loading).toBe(true)
    await act(() => vi.advanceTimersByTimeAsync(1))

    expect(result.current.failed).toBe(true)
    expect(result.current.exposures).toBeNull()
    expect((fetchMock.mock.calls[0][1] as RequestInit).signal?.aborted).toBe(true)
  })

  it('given a query in progress, when refreshing, then the first one is aborted and only the second counts', async () => {
    const fetchMock = vi.fn(pendingUntilAborted).mockImplementationOnce(pendingUntilAborted)
    fetchMock.mockImplementationOnce(async () => ok())
    vi.stubGlobal('fetch', fetchMock)
    const { result } = renderHook(() => useExposures())

    act(() => result.current.refresh())

    await waitFor(() => expect(result.current.exposures).toHaveLength(3))
    expect((fetchMock.mock.calls[0][1] as RequestInit).signal?.aborted).toBe(true)
    expect(result.current.failed).toBe(false)
  })

  it('given a query in progress, when unmounted, then it is aborted', () => {
    const fetchMock = vi.fn(pendingUntilAborted)
    vi.stubGlobal('fetch', fetchMock)
    const { unmount } = renderHook(() => useExposures())

    unmount()

    expect((fetchMock.mock.calls[0][1] as RequestInit).signal?.aborted).toBe(true)
  })

  it('given an answered query, when time passes, then nothing is queried by itself', async () => {
    vi.useFakeTimers()
    const fetchMock = vi.fn(async () => ok())
    vi.stubGlobal('fetch', fetchMock)
    renderHook(() => useExposures())

    await act(() => vi.advanceTimersByTimeAsync(10 * 60_000))

    expect(fetchMock).toHaveBeenCalledTimes(1)
  })
})
