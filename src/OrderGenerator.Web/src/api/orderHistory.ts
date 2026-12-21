import type { OrderHistoryItem, OrderHistoryPage, OrderHistoryParams } from '../types/orderHistory'
import { ORDER_STATUSES } from '../types/orderHistory'
import { ORDER_SIDES, SYMBOLS } from '../types/orders'

const ORDERS_URL = '/api/accumulator/orders'

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i

/** What a query told about the evaluated orders. A failure never means that there are none. */
export type FetchOrderHistoryResult = { kind: 'loaded'; page: OrderHistoryPage } | { kind: 'failed' }

/** The query string of a request: filters only when chosen, sort and page always. */
export function orderHistoryUrl(params: OrderHistoryParams): string {
  const query = new URLSearchParams()
  for (const filter of ['symbol', 'side', 'status'] as const) {
    const value = params[filter]
    if (value !== null) {
      query.set(filter, value)
    }
  }
  query.set('sortBy', params.sortBy)
  query.set('sortDirection', params.sortDirection)
  query.set('page', String(params.page))
  query.set('pageSize', String(params.pageSize))
  return `${ORDERS_URL}?${query}`
}

/** Reads one page of the evaluated orders. Any other answer, an invalid one or an aborted request is a failure. */
export async function fetchOrderHistory(
  params: OrderHistoryParams,
  signal: AbortSignal,
): Promise<FetchOrderHistoryResult> {
  try {
    const response = await fetch(orderHistoryUrl(params), {
      headers: { Accept: 'application/json' },
      // Every query must reach the server: an old answer would hide new orders.
      cache: 'no-store',
      signal,
    })
    if (response.status !== 200) {
      return { kind: 'failed' }
    }
    const page = parsePage(await response.json())
    return page ? { kind: 'loaded', page } : { kind: 'failed' }
  } catch {
    return { kind: 'failed' }
  }
}

function parsePage(body: unknown): OrderHistoryPage | null {
  if (!isRecord(body) || !Array.isArray(body.items)) {
    return null
  }
  const { items, page, pageSize, totalCount, totalPages } = body
  const countsOk = [page, pageSize, totalCount, totalPages].every(
    (value) => Number.isSafeInteger(value) && (value as number) >= 0,
  )
  return countsOk && items.every(isItem) ? (body as unknown as OrderHistoryPage) : null
}

function isItem(item: unknown): item is OrderHistoryItem {
  if (!isRecord(item)) {
    return false
  }
  const { orderId, symbol, side, quantity, price, totalValue, exposureImpact, status, rejectionReason } = item
  return (
    typeof orderId === 'string' &&
    UUID.test(orderId) &&
    SYMBOLS.some((known) => known === symbol) &&
    ORDER_SIDES.some((known) => known === side) &&
    ORDER_STATUSES.some((known) => known === status) &&
    Number.isSafeInteger(quantity) &&
    [price, totalValue, exposureImpact].every((value) => typeof value === 'number' && Number.isFinite(value)) &&
    (status === 'Rejected' ? rejectionReason === 'ExposureLimitExceeded' : rejectionReason === null) &&
    isDate(item.submittedAt) &&
    isDate(item.processedAt)
  )
}

function isDate(value: unknown): boolean {
  return typeof value === 'string' && !Number.isNaN(Date.parse(value))
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null
}
