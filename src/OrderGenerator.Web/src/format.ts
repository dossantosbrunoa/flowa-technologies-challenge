import type { CreateOrderRequest, OrderSide } from './types/orders'

export const SIDE_LABELS: Record<OrderSide, string> = { Buy: 'Compra', Sell: 'Venda' }

const integerFormat = new Intl.NumberFormat('pt-BR')
const priceFormat = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' })

export function describeOrder(order: CreateOrderRequest): string {
  return `${SIDE_LABELS[order.side]} de ${integerFormat.format(order.quantity)} ${order.symbol} a ${priceFormat.format(order.price)}`
}
