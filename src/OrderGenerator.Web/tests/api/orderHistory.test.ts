import { afterEach, describe, expect, it, vi } from 'vitest'
import { fetchOrderHistory, orderHistoryUrl } from '../../src/api/orderHistory'
import { DEFAULT_HISTORY_PARAMS } from '../../src/types/orderHistory'

const ITEM = {
  orderId: '8b0c8f8e-3f6a-4f61-9d7e-0f1d2c3b4a59',
  symbol: 'PETR4',
  side: 'Sell',
  quantity: 1000,
  price: 35.5,
  totalValue: 35500,
  exposureImpact: -35500,
  status: 'Accepted',
  rejectionReason: null,
  submittedAt: '2026-12-20T13:00:00.123+00:00',
  processedAt: '2026-12-20T13:00:00.456+00:00',
}

const REJECTED = { ...ITEM, status: 'Rejected', exposureImpact: 0, rejectionReason: 'ExposureLimitExceeded' }

const PAGE = { items: [ITEM, REJECTED], page: 2, pageSize: 10, totalCount: 12, totalPages: 2 }

function respond(status: number, body: unknown) {
  const fetchMock = vi.fn().mockResolvedValue(
    new Response(typeof body === 'string' ? body : JSON.stringify(body), {
      status,
      headers: { 'Content-Type': 'application/json' },
    }),
  )
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

const signal = () => new AbortController().signal

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('orderHistoryUrl', () => {
  it('given the default choices, when building the address, then sends sort and page without filters', () => {
    expect(orderHistoryUrl(DEFAULT_HISTORY_PARAMS)).toBe(
      '/api/accumulator/orders?sortBy=processedAt&sortDirection=desc&page=1&pageSize=10',
    )
  })

  it('given every choice, when building the address, then sends each one with its exact name', () => {
    const url = orderHistoryUrl({
      symbol: 'VIIA4',
      side: 'Buy',
      status: 'Rejected',
      sortBy: 'totalValue',
      sortDirection: 'asc',
      page: 3,
      pageSize: 50,
    })

    expect(url).toBe(
      '/api/accumulator/orders?symbol=VIIA4&side=Buy&status=Rejected&sortBy=totalValue&sortDirection=asc&page=3&pageSize=50',
    )
  })
})

describe('fetchOrderHistory', () => {
  it('given a query, when fetching, then gets the OrderAccumulator through the proxy without cache', async () => {
    const fetchMock = respond(200, PAGE)
    const abort = new AbortController()

    await fetchOrderHistory(DEFAULT_HISTORY_PARAMS, abort.signal)

    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(url).toBe(orderHistoryUrl(DEFAULT_HISTORY_PARAMS))
    expect(init.method ?? 'GET').toBe('GET')
    expect(init.cache).toBe('no-store')
    expect(init.signal).toBe(abort.signal)
  })

  it('given a valid page, when fetching, then returns it as received', async () => {
    respond(200, PAGE)

    expect(await fetchOrderHistory(DEFAULT_HISTORY_PARAMS, signal())).toEqual({ kind: 'loaded', page: PAGE })
  })

  it('given no matching order, when fetching, then returns an empty page, not a failure', async () => {
    const empty = { items: [], page: 1, pageSize: 10, totalCount: 0, totalPages: 0 }
    respond(200, empty)

    expect(await fetchOrderHistory(DEFAULT_HISTORY_PARAMS, signal())).toEqual({ kind: 'loaded', page: empty })
  })

  it.each([
    ['status 400', 400, PAGE],
    ['status 500', 500, PAGE],
    ['status 502 from the proxy', 502, ''],
    ['not JSON', 200, '<html>'],
    ['a list instead of a page', 200, [ITEM]],
    ['no items', 200, { ...PAGE, items: undefined }],
    ['a negative total', 200, { ...PAGE, totalCount: -1 }],
    ['a fractional page', 200, { ...PAGE, page: 1.5 }],
    ['an unknown symbol', 200, { ...PAGE, items: [{ ...ITEM, symbol: 'ITUB4' }] }],
    ['an unknown side', 200, { ...PAGE, items: [{ ...ITEM, side: 'buy' }] }],
    ['an unknown status', 200, { ...PAGE, items: [{ ...ITEM, status: 'New' }] }],
    ['an id that is not a UUID', 200, { ...PAGE, items: [{ ...ITEM, orderId: '42' }] }],
    ['a price as text', 200, { ...PAGE, items: [{ ...ITEM, price: '35.50' }] }],
    ['a fractional quantity', 200, { ...PAGE, items: [{ ...ITEM, quantity: 1.5 }] }],
    ['an invalid date', 200, { ...PAGE, items: [{ ...ITEM, processedAt: 'yesterday' }] }],
    ['a rejection without reason', 200, { ...PAGE, items: [{ ...REJECTED, rejectionReason: null }] }],
    ['an acceptance with a reason', 200, { ...PAGE, items: [{ ...ITEM, rejectionReason: 'ExposureLimitExceeded' }] }],
  ])('given %s, when fetching, then fails', async (_, status, body) => {
    respond(status, body)

    expect(await fetchOrderHistory(DEFAULT_HISTORY_PARAMS, signal())).toEqual({ kind: 'failed' })
  })

  it('given a network error or an aborted request, when fetching, then fails', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('Failed to fetch')))
    const abort = new AbortController()
    abort.abort()

    expect(await fetchOrderHistory(DEFAULT_HISTORY_PARAMS, signal())).toEqual({ kind: 'failed' })
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new DOMException('Aborted', 'AbortError')))
    expect(await fetchOrderHistory(DEFAULT_HISTORY_PARAMS, abort.signal)).toEqual({ kind: 'failed' })
  })
})
