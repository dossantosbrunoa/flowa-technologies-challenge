import { describe, expect, it } from 'vitest'
import {
  filterQuantityInput,
  maskPriceInput,
  parsePastedPrice,
  PRICE_DIGITS_ONLY,
  PRICE_PASTE_INVALID,
  PRICE_TOO_LONG,
  QUANTITY_DIGITS_ONLY,
  QUANTITY_TOO_LONG,
} from '../../src/validation/inputMasks'

describe('filterQuantityInput', () => {
  it.each(['', '1', '99999', '00012'])('given digits only (%j), when filtering, then accepts the value unchanged', (raw) => {
    expect(filterQuantityInput(raw)).toEqual({ accepted: true, value: raw })
  })

  it.each(['1.5', '1,5', '12a', '-1', '1e3', ' 5', '+5'])(
    'given a non-digit character (%j), when filtering, then rejects with the digits-only message',
    (raw) => {
      expect(filterQuantityInput(raw)).toEqual({ accepted: false, message: QUANTITY_DIGITS_ONLY })
    },
  )

  it('given more than five digits, when filtering, then rejects with the maximum message', () => {
    expect(filterQuantityInput('100000')).toEqual({ accepted: false, message: QUANTITY_TOO_LONG })
  })
})

describe('maskPriceInput', () => {
  it('given digits typed one by one, when masking, then fills cents from the right with a comma', () => {
    const typed: string[] = []
    let value = ''
    for (const key of ['3', '5', '5', '0']) {
      const result = maskPriceInput(value + key)
      if (!result.accepted) throw new Error(result.message)
      value = result.value
      typed.push(value)
    }

    expect(typed).toEqual(['0,03', '0,35', '3,55', '35,50'])
  })

  it.each([
    ['35,5', '3,55'],
    ['35,501', '355,01'],
    ['000,01', '0,01'],
    ['35,50,', '35,50'],
    ['0', ''],
    ['', ''],
  ])('given %j, when masking, then shows %j', (raw, expected) => {
    expect(maskPriceInput(raw)).toEqual({ accepted: true, value: expected })
  })

  it.each(['35,50a', '35.50', 'abc', '-1'])('given %j, when masking, then rejects with the digits-only message', (raw) => {
    expect(maskPriceInput(raw)).toEqual({ accepted: false, message: PRICE_DIGITS_ONLY })
  })

  it('given more than five digits, when masking, then rejects with the maximum message', () => {
    expect(maskPriceInput('999,991')).toEqual({ accepted: false, message: PRICE_TOO_LONG })
  })
})

describe('parsePastedPrice', () => {
  it.each([
    ['35.5', '35,50'],
    ['35,5', '35,50'],
    ['35', '35,00'],
    ['0.01', '0,01'],
    ['999,99', '999,99'],
    [' 12,30 ', '12,30'],
  ])('given pasted %j, when parsing, then keeps the value as %j', (text, expected) => {
    expect(parsePastedPrice(text)).toEqual({ accepted: true, value: expected })
  })

  it.each(['1000', '35.555', 'abc', '1.000,50', '', '-1'])('given pasted %j, when parsing, then rejects it', (text) => {
    expect(parsePastedPrice(text)).toEqual({ accepted: false, message: PRICE_PASTE_INVALID })
  })
})
