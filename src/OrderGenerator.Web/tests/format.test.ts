import { describe, expect, it } from 'vitest'
import { describeOrder } from '../src/format'

describe('describeOrder', () => {
  it('given an order, when describing, then uses Portuguese labels and pt-BR number formats', () => {
    const text = describeOrder({ symbol: 'PETR4', side: 'Buy', quantity: 1000, price: 35.5 })

    expect(text.replace(/\s/g, ' ')).toBe('Compra de 1.000 PETR4 a R$ 35,50')
  })

  it('given a sell order, when describing, then labels it as Venda', () => {
    expect(describeOrder({ symbol: 'VIIA4', side: 'Sell', quantity: 1, price: 0.01 })).toMatch(/^Venda de 1 VIIA4/)
  })
})
