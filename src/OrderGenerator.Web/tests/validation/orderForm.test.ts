import { describe, expect, it } from 'vitest'
import {
  EMPTY_FORM,
  INVALID_MESSAGES,
  REQUIRED_MESSAGES,
  validateOrderForm,
  type OrderFormValues,
} from '../../src/validation/orderForm'

const VALID: OrderFormValues = { symbol: 'PETR4', side: 'Buy', quantity: '1000', price: '35,50' }

describe('validateOrderForm', () => {
  it('given an empty form, when validating, then reports every field as required', () => {
    expect(validateOrderForm(EMPTY_FORM)).toEqual({ valid: false, errors: REQUIRED_MESSAGES })
  })

  it('given a valid form, when validating, then builds the API request with numbers', () => {
    expect(validateOrderForm(VALID)).toEqual({
      valid: true,
      request: { symbol: 'PETR4', side: 'Buy', quantity: 1000, price: 35.5 },
    })
  })

  it.each([
    ['1', '0,01'],
    ['99999', '999,99'],
    ['10', '35.50'],
    ['10', '35'],
  ])('given boundary or alternative values (quantity %j, price %j), when validating, then is valid', (quantity, price) => {
    expect(validateOrderForm({ ...VALID, quantity, price }).valid).toBe(true)
  })

  it.each(['0', '100000', '1.5', '-1', 'abc', '1e3'])(
    'given quantity %j, when validating, then reports the quantity as invalid',
    (quantity) => {
      expect(validateOrderForm({ ...VALID, quantity })).toEqual({
        valid: false,
        errors: { quantity: INVALID_MESSAGES.quantity },
      })
    },
  )

  it.each(['0', '0,00', '1000', '1000,00', '0,011', '10,001', 'abc', '-1'])(
    'given price %j, when validating, then reports the price as invalid without rounding',
    (price) => {
      expect(validateOrderForm({ ...VALID, price })).toEqual({ valid: false, errors: { price: INVALID_MESSAGES.price } })
    },
  )

  it('given an unknown symbol or side, when validating, then reports them as invalid', () => {
    const values = { ...VALID, symbol: 'ABCD3', side: 'Hold' } as unknown as OrderFormValues

    expect(validateOrderForm(values)).toEqual({
      valid: false,
      errors: { symbol: INVALID_MESSAGES.symbol, side: INVALID_MESSAGES.side },
    })
  })
})
