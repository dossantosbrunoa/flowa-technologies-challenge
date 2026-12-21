import { act, renderHook, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { DEFAULT_HISTORY_PARAMS } from '../src/types/orderHistory'
import { ORDER_HISTORY_TIMEOUT_MS, useOrderHistory } from '../src/useOrderHistory'

const ITEM = {
  orderId: '8b0c8f8e-3f6a-4f61-9d7e-0f1d2c3b4a59',
  symbol: 'PETR4',
  side: 'Buy',
  quantity: 100,
  price: 35.5,
  totalValue: 3550,
  exposureImpact: 3550,
  status: 'Accepted',
  rejectionReason: null,
  submittedAt: '2026-12-20T13:00:00+00:00',
  processedAt: '2026-12-20T13:00:01+00:00',
}

function page(pageNumber: number, totalPages: number, items = [ITEM]) {
  return { items, page: pageNumber, pageSize: 10, totalCount: totalPages * 10, totalPages }
}

const ok = (body = page(1, 1)) => new Response(JSON.stringify(body), { status: 200 })

/** Never answers, but rejects when aborted, as fetch does. */
function pendingUntilAborted(_url: string, init: RequestInit) {
  return new Promise<Response>((_, reject) =>
    init.signal?.addEventListener('abort', () => reject(new DOMException('Aborted', 'AbortError'))),
  )
}

const urls = (fetchMock: ReturnType<typeof vi.fn>) =>
  fetchMock.mock.calls.map(([url]) => new URL(String(url), 'http://page').searchParams)

afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

describe('useOrderHistory', () => {
  it('given a closed history, when rendered, then nothing is queried', () => {
    const fetchMock = vi.fn(async () => ok())
    vi.stubGlobal('fetch', fetchMock)

    const { result } = renderHook(() => useOrderHistory(null))

    expect(fetchMock).not.toHaveBeenCalled()
    expect(result.current.loading).toBe(false)
    expect(result.current.data).toBeNull()
    expect(result.current.params).toEqual(DEFAULT_HISTORY_PARAMS)
  })

  it('given an opened history, when the query answers, then holds the page with the default choices', async () => {
    const fetchMock = vi.fn(async () => ok())
    vi.stubGlobal('fetch', fetchMock)

    const { result } = renderHook(() => useOrderHistory(1))

    expect(result.current.loading).toBe(true)
    await waitFor(() => expect(result.current.loading).toBe(false))
    expect(result.current.data).toEqual(page(1, 1))
    expect(result.current.failed).toBe(false)
    expect(Object.fromEntries(urls(fetchMock)[0])).toEqual({
      sortBy: 'processedAt',
      sortDirection: 'desc',
      page: '1',
      pageSize: '10',
    })
  })

  it('given the history opened again, when rendered, then queries again with the same choices', async () => {
    const fetchMock = vi.fn(async () => ok())
    vi.stubGlobal('fetch', fetchMock)
    const { result, rerender } = renderHook(({ opening }) => useOrderHistory(opening), {
      initialProps: { opening: 1 as number | null },
    })
    await waitFor(() => expect(result.current.loading).toBe(false))
    act(() => result.current.setPage(1))

    rerender({ opening: null })
    rerender({ opening: 2 })

    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2))
    expect(urls(fetchMock)[1].toString()).toBe(urls(fetchMock)[0].toString())
  })

  it('given a later page, when a filter changes, then queries the first page with the filter', async () => {
    const fetchMock = vi.fn(async () => ok(page(1, 5)))
    vi.stubGlobal('fetch', fetchMock)
    const { result } = renderHook(() => useOrderHistory(1))
    await waitFor(() => expect(result.current.loading).toBe(false))
    act(() => result.current.setPage(3))
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2))

    act(() => result.current.setFilter('status', 'Rejected'))

    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(3))
    expect(urls(fetchMock)[1].get('page')).toBe('3')
    expect(urls(fetchMock)[2].get('page')).toBe('1')
    expect(urls(fetchMock)[2].get('status')).toBe('Rejected')
    expect(result.current.params.status).toBe('Rejected')
  })

  it.each([
    ['the same field', 'processedAt', 'asc'],
    ['another field', 'price', 'desc'],
  ] as const)('given the default sort, when sorting by %s, then the direction is %s', async (_, field, direction) => {
    vi.stubGlobal('fetch', vi.fn(async () => ok()))
    const { result } = renderHook(() => useOrderHistory(1))

    act(() => result.current.sortBy(field))

    expect(result.current.params).toMatchObject({ sortBy: field, sortDirection: direction, page: 1 })
  })

  it('given repeated sorts by the same field, when sorting, then the direction alternates', () => {
    vi.stubGlobal('fetch', vi.fn(async () => ok()))
    const { result } = renderHook(() => useOrderHistory(1))
    const directions: string[] = []

    for (let i = 0; i < 3; i++) {
      act(() => result.current.sortBy('quantity'))
      directions.push(result.current.params.sortDirection)
    }

    expect(directions).toEqual(['desc', 'asc', 'desc'])
  })

  it('given a later page, when the page size changes, then queries the first page with the new size', async () => {
    const fetchMock = vi.fn(async () => ok(page(1, 5)))
    vi.stubGlobal('fetch', fetchMock)
    const { result } = renderHook(() => useOrderHistory(1))
    act(() => result.current.setPage(2))

    act(() => result.current.setPageSize(50))

    await waitFor(() => expect(result.current.loading).toBe(false))
    expect(urls(fetchMock).at(-1)!.get('pageSize')).toBe('50')
    expect(urls(fetchMock).at(-1)!.get('page')).toBe('1')
  })

  it('given the same choice again, when changing it, then nothing is queried again', async () => {
    const fetchMock = vi.fn(async () => ok())
    vi.stubGlobal('fetch', fetchMock)
    const { result } = renderHook(() => useOrderHistory(1))
    await waitFor(() => expect(result.current.loading).toBe(false))

    act(() => {
      result.current.setFilter('symbol', null)
      result.current.setPage(1)
      result.current.setPageSize(10)
    })

    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('given a page past the last one, when answered, then moves to the last page', async () => {
    const fetchMock = vi.fn(async (url: string) =>
      ok(new URL(url, 'http://page').searchParams.get('page') === '4' ? page(4, 2, []) : page(2, 2)),
    )
    vi.stubGlobal('fetch', fetchMock)
    const { result } = renderHook(() => useOrderHistory(1))
    await waitFor(() => expect(result.current.loading).toBe(false))

    act(() => result.current.setPage(4))

    await waitFor(() => expect(result.current.params.page).toBe(2))
    await waitFor(() => expect(result.current.loading).toBe(false))
    expect(result.current.data?.page).toBe(2)
  })

  it('given loaded orders, when a later query fails, then keeps them', async () => {
    const fetchMock = vi.fn(async () => ok()).mockResolvedValueOnce(ok()).mockResolvedValueOnce(new Response(null, { status: 500 }))
    vi.stubGlobal('fetch', fetchMock)
    const { result } = renderHook(() => useOrderHistory(1))
    await waitFor(() => expect(result.current.data).not.toBeNull())

    act(() => result.current.setFilter('side', 'Sell'))

    await waitFor(() => expect(result.current.failed).toBe(true))
    expect(result.current.data).toEqual(page(1, 1))
    expect(result.current.loading).toBe(false)
  })

  it('given a query in progress, when a choice changes, then the first one is aborted and only the second counts', async () => {
    let answerFirst!: (response: Response) => void
    const fetchMock = vi
      .fn()
      .mockImplementationOnce(() => new Promise<Response>((resolve) => (answerFirst = resolve)))
      .mockImplementationOnce(async () => ok(page(1, 3)))
    vi.stubGlobal('fetch', fetchMock)
    const { result } = renderHook(() => useOrderHistory(1))

    act(() => result.current.setFilter('symbol', 'VALE3'))
    await waitFor(() => expect(result.current.data).toEqual(page(1, 3)))
    await act(async () => answerFirst(ok(page(1, 9))))

    expect(result.current.data).toEqual(page(1, 3))
    expect((fetchMock.mock.calls[0][1] as RequestInit).signal?.aborted).toBe(true)
  })

  it('given a query without answer, when the time limit passes, then it is aborted and fails', async () => {
    vi.useFakeTimers()
    const fetchMock = vi.fn(pendingUntilAborted)
    vi.stubGlobal('fetch', fetchMock)
    const { result } = renderHook(() => useOrderHistory(1))

    await act(() => vi.advanceTimersByTimeAsync(ORDER_HISTORY_TIMEOUT_MS - 1))
    expect(result.current.loading).toBe(true)
    await act(() => vi.advanceTimersByTimeAsync(1))

    expect(result.current.failed).toBe(true)
    expect(result.current.loading).toBe(false)
    expect((fetchMock.mock.calls[0][1] as RequestInit).signal?.aborted).toBe(true)
  })

  it('given a query in progress, when the history is closed, then it is aborted', () => {
    const fetchMock = vi.fn(pendingUntilAborted)
    vi.stubGlobal('fetch', fetchMock)
    const { rerender } = renderHook(({ opening }) => useOrderHistory(opening), {
      initialProps: { opening: 1 as number | null },
    })

    rerender({ opening: null })

    expect((fetchMock.mock.calls[0][1] as RequestInit).signal?.aborted).toBe(true)
  })

  it('given an answered query, when time passes, then nothing is queried by itself', async () => {
    vi.useFakeTimers()
    const fetchMock = vi.fn(async () => ok())
    vi.stubGlobal('fetch', fetchMock)
    renderHook(() => useOrderHistory(1))

    await act(() => vi.advanceTimersByTimeAsync(10 * 60_000))

    expect(fetchMock).toHaveBeenCalledTimes(1)
  })
})
