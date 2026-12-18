import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import type { SubmitOrderResult } from '../../src/api/orders'
import { OrderResult } from '../../src/components/OrderResult'
import type { CreateOrderRequest } from '../../src/types/orders'

const ORDER: CreateOrderRequest = { symbol: 'PETR4', side: 'Buy', quantity: 1000, price: 35.5 }
const ORDER_ID = '7916c00c-d74f-430d-9496-ba6e4c201c05'
const DO_NOT_RESEND = /Não reenvie a ordem sem antes confirmar/

function renderResult(result: SubmitOrderResult) {
  render(<OrderResult submitting={false} submission={{ order: ORDER, result }} />)
}

describe('OrderResult', () => {
  it('given no submission, when rendered, then shows the empty state in a live region', () => {
    render(<OrderResult submitting={false} submission={null} />)

    expect(screen.getByText('Nenhuma ordem enviada nesta sessão.').closest('[aria-live]')).toHaveAttribute(
      'aria-live',
      'polite',
    )
  })

  it('given a submission in progress, when rendered, then shows the sending message', () => {
    render(<OrderResult submitting submission={null} />)

    expect(screen.getByText('Enviando ordem…')).toBeInTheDocument()
  })

  it('given an accepted order, when rendered, then shows the label, order and id without a reason', () => {
    renderResult({ kind: 'accepted', orderId: ORDER_ID })

    expect(screen.getByText('Aceita')).toBeInTheDocument()
    expect(screen.getByText(/Compra de 1.000 PETR4/)).toBeInTheDocument()
    expect(screen.getByText(ORDER_ID)).toBeInTheDocument()
    expect(screen.queryByText('Motivo')).not.toBeInTheDocument()
  })

  it.each([
    ['ExposureLimitExceeded', 'O limite de exposição financeira do símbolo seria ultrapassado.'],
    ['Other', 'O motivo não foi informado.'],
  ] as const)('given an order rejected for %s, when rendered, then shows the label, id and reason', (reason, text) => {
    renderResult({ kind: 'rejected', orderId: ORDER_ID, reason })

    expect(screen.getByText('Rejeitada')).toBeInTheDocument()
    expect(screen.getByText(ORDER_ID)).toBeInTheDocument()
    expect(screen.getByText('Motivo')).toBeInTheDocument()
    expect(screen.getByText(text)).toBeInTheDocument()
  })

  it('given validation errors, when rendered, then tells the order was not sent without showing the order', () => {
    renderResult({ kind: 'validation', fields: ['price'] })

    expect(screen.getByText('Dados inválidos')).toBeInTheDocument()
    expect(screen.getByText(/A ordem não foi enviada/)).toBeInTheDocument()
    expect(screen.queryByText(/Compra de/)).not.toBeInTheDocument()
  })

  it('given the service is unavailable, when rendered, then tells the order was not sent', () => {
    renderResult({ kind: 'unavailable' })

    expect(screen.getByText('Serviço indisponível')).toBeInTheDocument()
    expect(screen.getByText(/a ordem não foi enviada/)).toBeInTheDocument()
  })

  it('given an unknown result, when rendered, then shows the id and warns not to resend blindly', () => {
    renderResult({ kind: 'unknown', orderId: ORDER_ID })

    expect(screen.getByText('Resultado desconhecido')).toBeInTheDocument()
    expect(screen.getByText(ORDER_ID)).toBeInTheDocument()
    expect(screen.getByText(DO_NOT_RESEND)).toBeInTheDocument()
  })

  it.each([
    [{ kind: 'failure' } as const, 'Falha técnica'],
    [{ kind: 'network' } as const, 'Falha de comunicação'],
  ])('given %o, when rendered, then shows %j and warns not to resend blindly', (result, label) => {
    renderResult(result)

    expect(screen.getByText(label)).toBeInTheDocument()
    expect(screen.getByText(DO_NOT_RESEND)).toBeInTheDocument()
  })
})
