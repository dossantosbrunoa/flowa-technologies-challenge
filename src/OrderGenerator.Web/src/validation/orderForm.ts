import {
  ORDER_SIDES,
  SYMBOLS,
  type CreateOrderRequest,
  type OrderField,
  type OrderSide,
  type OrderSymbol,
} from '../types/orders'

/** Raw form state: inputs keep exactly what the user typed. */
export interface OrderFormValues {
  symbol: OrderSymbol | ''
  side: OrderSide | ''
  quantity: string
  price: string
}

export type FieldErrors = Partial<Record<OrderField, string>>

export const EMPTY_FORM: OrderFormValues = { symbol: '', side: '', quantity: '', price: '' }

const MIN_QUANTITY = 1
const MAX_QUANTITY = 99_999
const MIN_PRICE = 0.01
const MAX_PRICE = 999.99

const QUANTITY_PATTERN = /^\d+$/
// Up to two decimal places; comma or dot as decimal separator. Never rounded.
const PRICE_PATTERN = /^\d+(?:[.,]\d{1,2})?$/

export const REQUIRED_MESSAGES: Record<OrderField, string> = {
  symbol: 'Selecione o símbolo.',
  side: 'Selecione o lado da ordem.',
  quantity: 'Informe a quantidade.',
  price: 'Informe o preço.',
}

export const INVALID_MESSAGES: Record<OrderField, string> = {
  symbol: 'Selecione PETR4, VALE3 ou VIIA4.',
  side: 'Selecione Compra ou Venda.',
  quantity: 'A quantidade deve ser um número inteiro entre 1 e 99.999.',
  price: 'O preço deve estar entre 0,01 e 999,99, com no máximo duas casas decimais.',
}

export type ValidationResult =
  | { valid: true; request: CreateOrderRequest }
  | { valid: false; errors: FieldErrors }

/** Same input rules the API enforces; the API remains the authority. */
export function validateOrderForm(values: OrderFormValues): ValidationResult {
  const errors: FieldErrors = {}

  if (values.symbol === '') {
    errors.symbol = REQUIRED_MESSAGES.symbol
  } else if (!SYMBOLS.includes(values.symbol)) {
    errors.symbol = INVALID_MESSAGES.symbol
  }

  if (values.side === '') {
    errors.side = REQUIRED_MESSAGES.side
  } else if (!ORDER_SIDES.includes(values.side)) {
    errors.side = INVALID_MESSAGES.side
  }

  const quantityText = values.quantity.trim()
  const quantity = Number(quantityText)
  if (quantityText === '') {
    errors.quantity = REQUIRED_MESSAGES.quantity
  } else if (!QUANTITY_PATTERN.test(quantityText) || quantity < MIN_QUANTITY || quantity > MAX_QUANTITY) {
    errors.quantity = INVALID_MESSAGES.quantity
  }

  const priceText = values.price.trim()
  const price = Number(priceText.replace(',', '.'))
  if (priceText === '') {
    errors.price = REQUIRED_MESSAGES.price
  } else if (!PRICE_PATTERN.test(priceText) || price < MIN_PRICE || price > MAX_PRICE) {
    errors.price = INVALID_MESSAGES.price
  }

  if (Object.keys(errors).length > 0 || values.symbol === '' || values.side === '') {
    return { valid: false, errors }
  }

  return { valid: true, request: { symbol: values.symbol, side: values.side, quantity, price } }
}
