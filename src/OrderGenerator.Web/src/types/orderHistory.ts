// Mirrors the OrderAccumulator HTTP contract (GET /api/orders).
import type { OrderSide, OrderStatus, OrderSymbol } from './orders'

export const ORDER_STATUSES = ['Accepted', 'Rejected'] as const satisfies readonly OrderStatus[]

export const SORT_FIELDS = ['processedAt', 'quantity', 'price', 'totalValue'] as const
export type OrderSortBy = (typeof SORT_FIELDS)[number]

export type SortDirection = 'desc' | 'asc'

export const PAGE_SIZES = [10, 20, 50] as const
export type PageSize = (typeof PAGE_SIZES)[number]

/** An order evaluated by the OrderAccumulator. */
export interface OrderHistoryItem {
  /** The identifier the page received when sending the order. */
  orderId: string
  symbol: OrderSymbol
  side: OrderSide
  quantity: number
  price: number
  /** Price × quantity, whatever the decision. */
  totalValue: number
  /** The total with the sign of its effect on the exposure; zero when rejected. */
  exposureImpact: number
  status: OrderStatus
  /** Only in a rejection. */
  rejectionReason: 'ExposureLimitExceeded' | null
  /** ISO 8601, sent by the OrderGenerator. */
  submittedAt: string
  /** ISO 8601, when the OrderAccumulator decided. */
  processedAt: string
}

export interface OrderHistoryPage {
  items: OrderHistoryItem[]
  page: number
  pageSize: number
  totalCount: number
  /** Zero when no order matches. */
  totalPages: number
}

/** What to list; null filters mean any value. */
export interface OrderHistoryParams {
  symbol: OrderSymbol | null
  side: OrderSide | null
  status: OrderStatus | null
  sortBy: OrderSortBy
  sortDirection: SortDirection
  page: number
  pageSize: PageSize
}

export const DEFAULT_HISTORY_PARAMS: OrderHistoryParams = {
  symbol: null,
  side: null,
  status: null,
  sortBy: 'processedAt',
  sortDirection: 'desc',
  page: 1,
  pageSize: 10,
}
