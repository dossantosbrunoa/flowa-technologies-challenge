import { afterEach, describe, expect, it, vi } from 'vitest'
import { fetchExposures } from '../../src/api/exposures'

const EXPOSURES = [
  { symbol: 'PETR4', currentExposure: -35_500, limit: 100_000_000, utilizationPercentage: 0.0355 },
  { symbol: 'VALE3', currentExposure: 0, limit: 100_000_000, utilizationPercentage: 0 },
  { symbol: 'VIIA4', currentExposure: 100_000_000, limit: 100_000_000, utilizationPercentage: 100 },
]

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

describe('fetchExposures', () => {
  it('given a query, when fetching, then gets the OrderAccumulator through the proxy without cache', async () => {
    const fetchMock = respond(200, EXPOSURES)
    const abort = new AbortController()

    await fetchExposures(abort.signal)

    expect(fetchMock).toHaveBeenCalledTimes(1)
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(url).toBe('/api/accumulator/exposures')
    expect(init.method ?? 'GET').toBe('GET')
    expect(init.cache).toBe('no-store')
    expect(init.signal).toBe(abort.signal)
  })

  it('given the three symbols in any order, when fetching, then returns them in the order of the form', async () => {
    respond(200, [EXPOSURES[2], EXPOSURES[0], EXPOSURES[1]])

    await expect(fetchExposures(signal())).resolves.toEqual({ kind: 'loaded', exposures: EXPOSURES })
  })

  it.each([
    ['a missing symbol', EXPOSURES.slice(0, 2)],
    ['a repeated symbol', [EXPOSURES[0], EXPOSURES[0], EXPOSURES[1]]],
    ['an extra symbol', [...EXPOSURES, { ...EXPOSURES[0], symbol: 'ABCD3' }]],
    ['an unknown symbol', [EXPOSURES[0], EXPOSURES[1], { ...EXPOSURES[2], symbol: 'ABCD3' }]],
    ['a value as text', [{ ...EXPOSURES[0], currentExposure: '-35500' }, EXPOSURES[1], EXPOSURES[2]]],
    ['a missing value', [{ ...EXPOSURES[0], limit: undefined }, EXPOSURES[1], EXPOSURES[2]]],
    ['an object', { exposures: EXPOSURES }],
    ['an invalid body', 'not json'],
  ])('given %s, when fetching, then fails instead of guessing', async (_, body) => {
    respond(200, body)

    await expect(fetchExposures(signal())).resolves.toEqual({ kind: 'failed' })
  })

  it.each([404, 500, 502, 503])('given status %s, when fetching, then fails', async (status) => {
    respond(status, { status })

    await expect(fetchExposures(signal())).resolves.toEqual({ kind: 'failed' })
  })

  it('given no connection, when fetching, then fails', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('Failed to fetch')))

    await expect(fetchExposures(signal())).resolves.toEqual({ kind: 'failed' })
  })

  it('given an aborted query, when fetching, then fails', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new DOMException('Aborted', 'AbortError')))

    await expect(fetchExposures(signal())).resolves.toEqual({ kind: 'failed' })
  })
})
