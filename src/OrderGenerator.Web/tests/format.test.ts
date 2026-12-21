import { describe, expect, it } from 'vitest'
import {
  describeOrder,
  formatCurrency,
  formatDateTime,
  formatQuantity,
  formatSignedCurrency,
  formatUtilization,
} from '../src/format'

describe('describeOrder', () => {
  it('given an order, when describing, then uses Portuguese labels and pt-BR number formats', () => {
    const text = describeOrder({ symbol: 'PETR4', side: 'Buy', quantity: 1000, price: 35.5 })

    expect(text.replace(/\s/g, ' ')).toBe('Compra de 1.000 PETR4 a R$ 35,50')
  })

  it('given a sell order, when describing, then labels it as Venda', () => {
    expect(describeOrder({ symbol: 'VIIA4', side: 'Sell', quantity: 1, price: 0.01 })).toMatch(/^Venda de 1 VIIA4/)
  })
})

describe('formatCurrency', () => {
  it.each([
    [-35_500, '-R$ 35.500,00'],
    [0, 'R$ 0,00'],
    [100_000_000, 'R$ 100.000.000,00'],
  ])('given %s, when formatting, then shows BRL with its sign', (value, expected) => {
    expect(formatCurrency(value).replace(/\s/g, ' ')).toBe(expected)
  })
})

describe('formatUtilization', () => {
  it.each([
    [0, '0,00%'],
    [0.00000001, 'menos de 0,01%'],
    [0.0355, '0,03%'],
    [79.999, '79,99%'],
    [99.99999999, '99,99%'],
    [100, '100,00%'],
  ])('given %s, when formatting, then truncates to two decimals', (value, expected) => {
    expect(formatUtilization(value)).toBe(expected)
  })
})

describe('formatSignedCurrency', () => {
  it.each([
    [3550, '+R$ 3.550,00'],
    [-35500, '-R$ 35.500,00'],
    [0, 'R$ 0,00'],
    [-0.01, '-R$ 0,01'],
  ])('given %s, when formatting, then shows %s', (value, expected) => {
    expect(formatSignedCurrency(value).replace(/\s/g, ' ')).toBe(expected)
  })
})

describe('formatQuantity', () => {
  it('given a quantity, when formatting, then groups the thousands', () => {
    expect(formatQuantity(99999)).toBe('99.999')
  })
})

describe('formatDateTime', () => {
  it('given a moment, when formatting, then shows date and time with seconds in the local time', () => {
    const local = new Date(2026, 11, 20, 9, 5, 7)

    expect(formatDateTime(local.toISOString())).toBe('20/12/2026, 09:05:07')
  })
})
