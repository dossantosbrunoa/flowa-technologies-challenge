import type { CreateOrderRequest, OrderSide, OrderStatus } from './types/orders'

export const SIDE_LABELS: Record<OrderSide, string> = { Buy: 'Compra', Sell: 'Venda' }

export const STATUS_LABELS: Record<OrderStatus, string> = { Accepted: 'Aceita', Rejected: 'Rejeitada' }

const integerFormat = new Intl.NumberFormat('pt-BR')
const currencyFormat = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' })
const signedCurrencyFormat = new Intl.NumberFormat('pt-BR', {
  style: 'currency',
  currency: 'BRL',
  signDisplay: 'exceptZero',
})
const dateTimeFormat = new Intl.DateTimeFormat('pt-BR', { dateStyle: 'short', timeStyle: 'medium' })
// Truncated, so that 100% appears only when the limit is reached.
const utilizationFormat = new Intl.NumberFormat('pt-BR', {
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
  roundingMode: 'trunc',
})
export function describeOrder(order: CreateOrderRequest): string {
  return `${SIDE_LABELS[order.side]} de ${formatQuantity(order.quantity)} ${order.symbol} a ${formatCurrency(order.price)}`
}

export function formatCurrency(value: number): string {
  return currencyFormat.format(value)
}

/** A percentage of the limit, never rounded up; a tiny exposure is not shown as zero. */
export function formatUtilization(percentage: number): string {
  return percentage > 0 && percentage < 0.01 ? 'menos de 0,01%' : `${utilizationFormat.format(percentage)}%`
}

export function formatQuantity(quantity: number): string {
  return integerFormat.format(quantity)
}

/** A change of the exposure: "+" for an increase, "-" for a decrease, no sign for zero. */
export function formatSignedCurrency(value: number): string {
  return signedCurrencyFormat.format(value)
}

/** An ISO 8601 moment in the local time of the browser, such as "20/12/2026, 10:00:05". */
export function formatDateTime(iso: string): string {
  return dateTimeFormat.format(new Date(iso))
}
