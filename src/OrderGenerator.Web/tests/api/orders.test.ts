import { afterEach, describe, expect, it, vi } from 'vitest'
import { submitOrder } from '../../src/api/orders'
import type { CreateOrderRequest } from '../../src/types/orders'

const ORDER: CreateOrderRequest = { symbol: 'VALE3', side: 'Sell', quantity: 100, price: 62.15 }
const KEY = '3f2b8c1e-5d4a-4e6f-9a7b-0c1d2e3f4a5b'
const ORDER_ID = '7916c00c-d74f-430d-9496-ba6e4c201c05'

function respond(status: number, body?: unknown, contentType = 'application/json') {
  const fetchMock = vi.fn().mockResolvedValue(
    new Response(body === undefined ? null : typeof body === 'string' ? body : JSON.stringify(body), {
      status,
      headers: { 'Content-Type': contentType },
    }),
  )
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('submitOrder', () => {
  it('given an order, when submitting, then posts it once as JSON to the OrderGenerator through the proxy, with its key', async () => {
    const fetchMock = respond(200, { orderId: ORDER_ID, status: 'Accepted', message: 'ok' })

    await submitOrder(ORDER, KEY)

    expect(fetchMock).toHaveBeenCalledTimes(1)
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(url).toBe('/api/generator/orders')
    expect(init.method).toBe('POST')
    expect(new Headers(init.headers).get('Content-Type')).toBe('application/json')
    expect(new Headers(init.headers).get('Idempotency-Key')).toBe(KEY)
    expect(JSON.parse(init.body as string)).toEqual(ORDER)
  })

  it('given 200 Accepted, when submitting, then returns accepted with its id', async () => {
    respond(200, { orderId: ORDER_ID, status: 'Accepted', message: 'Order accepted successfully.' })

    await expect(submitOrder(ORDER, KEY)).resolves.toEqual({
      kind: 'accepted',
      orderId: ORDER_ID,
    })
  })

  it.each([
    ['the limit reason', { rejectionReason: 'ExposureLimitExceeded' }, 'ExposureLimitExceeded'],
    ['another reason', { rejectionReason: 'Other' }, 'Other'],
    ['an unknown reason', { rejectionReason: 'SomethingNew' }, 'Other'],
    ['no reason', {}, 'Other'],
  ])('given 200 Rejected with %s, when submitting, then returns rejected with id and reason', async (_, extra, reason) => {
    respond(200, { orderId: ORDER_ID, status: 'Rejected', message: 'x', ...extra })

    await expect(submitOrder(ORDER, KEY)).resolves.toEqual({
      kind: 'rejected',
      orderId: ORDER_ID,
      reason,
    })
  })

  it.each([
    ['an unexpected status', { orderId: ORDER_ID, status: 'Pending', message: 'x' }],
    ['no order id', { status: 'Accepted', message: 'x' }],
    ['a non-JSON body', 'not json'],
  ])('given 200 with %s, when submitting, then returns unknown (may have been processed)', async (_, body) => {
    respond(200, body)

    await expect(submitOrder(ORDER, KEY)).resolves.toEqual({ kind: 'unknown' })
  })

  it('given 400 with field errors, when submitting, then returns the invalid known fields', async () => {
    respond(
      400,
      { status: 400, errors: { price: ['Price must be a multiple of 0.01.'], quantity: ['x'], other: ['y'] } },
      'application/problem+json',
    )

    await expect(submitOrder(ORDER, KEY)).resolves.toEqual({ kind: 'validation', fields: ['quantity', 'price'] })
  })

  it('given 400 with only a body error, when submitting, then returns validation without fields', async () => {
    respond(400, { status: 400, errors: { body: ['The request body is invalid.'] } }, 'application/problem+json')

    await expect(submitOrder(ORDER, KEY)).resolves.toEqual({ kind: 'validation', fields: [] })
  })

  it('given 503, when submitting, then returns unavailable', async () => {
    respond(503, { status: 503, title: 'Order service unavailable' }, 'application/problem+json')

    await expect(submitOrder(ORDER, KEY)).resolves.toEqual({ kind: 'unavailable' })
  })

  it('given 504, when submitting, then returns unknown', async () => {
    respond(504, { status: 504, orderId: ORDER_ID }, 'application/problem+json')

    await expect(submitOrder(ORDER, KEY)).resolves.toEqual({ kind: 'unknown' })
  })

  it.each([
    [409, 'SubmissionInProgress', 'inProgress'],
    [422, 'IdempotencyKeyReused', 'conflict'],
  ])('given %i, when submitting, then returns what it says about the key', async (status, code, kind) => {
    const fetchMock = respond(status, { status, code }, 'application/problem+json')

    await expect(submitOrder(ORDER, KEY)).resolves.toEqual({ kind })
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it.each([500, 502, 415, 404])('given status %i, when submitting, then returns a technical failure without retrying', async (status) => {
    const fetchMock = respond(status, { status, detail: 'internal detail' }, 'application/problem+json')

    await expect(submitOrder(ORDER, KEY)).resolves.toEqual({ kind: 'failure' })
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('given a network error, when submitting, then returns network failure without retrying', async () => {
    const fetchMock = vi.fn().mockRejectedValue(new TypeError('Failed to fetch'))
    vi.stubGlobal('fetch', fetchMock)

    await expect(submitOrder(ORDER, KEY)).resolves.toEqual({ kind: 'network' })
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })
})
