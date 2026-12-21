import type { CreateOrderRequest, OrderSide } from './types/orders'

export const SIDE_LABELS: Record<OrderSide, string> = { Buy: 'Compra', Sell: 'Venda' }

const integerFormat = new Intl.NumberFormat('pt-BR')
const currencyFormat = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' })
// Truncated, so that 100% appears only when the limit is reached.
const utilizationFormat = new Intl.NumberFormat('pt-BR', {
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
  roundingMode: 'trunc',
})
export function describeOrder(order: CreateOrderRequest): string {
  return `${SIDE_LABELS[order.side]} de ${integerFormat.format(order.quantity)} ${order.symbol} a ${formatCurrency(order.price)}`
}

export function formatCurrency(value: number): string {
  return currencyFormat.format(value)
}

/** A percentage of the limit, never rounded up; a tiny exposure is not shown as zero. */
export function formatUtilization(percentage: number): string {
  return percentage > 0 && percentage < 0.01 ? 'menos de 0,01%' : `${utilizationFormat.format(percentage)}%`
}
