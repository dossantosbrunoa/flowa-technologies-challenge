// Mirrors the OrderGenerator HTTP contract (POST /api/orders).

export const SYMBOLS = ['PETR4', 'VALE3', 'VIIA4'] as const
export type OrderSymbol = (typeof SYMBOLS)[number]

export const ORDER_SIDES = ['Buy', 'Sell'] as const
export type OrderSide = (typeof ORDER_SIDES)[number]

export type OrderStatus = 'Accepted' | 'Rejected'

export const REJECTION_REASONS = ['ExposureLimitExceeded', 'Other'] as const
export type RejectionReason = (typeof REJECTION_REASONS)[number]

export interface CreateOrderRequest {
  symbol: OrderSymbol
  side: OrderSide
  quantity: number
  price: number
}

export interface CreateOrderResponse {
  orderId: string
  status: OrderStatus
  /** For people, in English: the page has its own texts. */
  message: string
  /** Only in a rejection. */
  rejectionReason?: RejectionReason
}

export type OrderField = keyof CreateOrderRequest

export const ORDER_FIELDS: readonly OrderField[] = ['symbol', 'side', 'quantity', 'price']
