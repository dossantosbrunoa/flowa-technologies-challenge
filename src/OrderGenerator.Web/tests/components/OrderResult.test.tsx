import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import type { SubmitOrderResult } from '../../src/api/orders'
import { OrderResult } from '../../src/components/OrderResult'
import type { CreateOrderRequest } from '../../src/types/orders'

const ORDER: CreateOrderRequest = { symbol: 'PETR4', side: 'Buy', quantity: 1000, price: 35.5 }
const ORDER_ID = '7916c00c-d74f-430d-9496-ba6e4c201c05'
const KEY = '3f2b8c1e-5d4a-4e6f-9a7b-0c1d2e3f4a5b'
const RESEND = { name: 'Reenviar com segurança' }

function renderResult(result: SubmitOrderResult) {
  render(<OrderResult submitting={false} submission={{ key: KEY, order: ORDER, result }} />)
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
    expect(screen.queryByRole('button', RESEND)).not.toBeInTheDocument()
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
    expect(screen.queryByRole('button', RESEND)).not.toBeInTheDocument()
  })

  it.each([
    [{ kind: 'unknown' } as const, 'Resultado desconhecido'],
    [{ kind: 'failure' } as const, 'Falha técnica'],
    [{ kind: 'network' } as const, 'Falha de comunicação'],
    [{ kind: 'inProgress' } as const, 'Em processamento'],
  ])('given %o, when rendered, then shows %j, the id and how to resend the order', (result, label) => {
    renderResult(result)

    expect(screen.getByText(label)).toBeInTheDocument()
    expect(screen.getByText(KEY)).toBeInTheDocument()
    expect(screen.getByText(/repetir esta ordem sem risco de duplicá-la/)).toBeInTheDocument()
    expect(screen.getByText(/“Enviar ordem” sem alterar os dados também a repete/)).toBeInTheDocument()
    expect(screen.getByText(/Alterar os dados cria uma nova ordem; a anterior pode ter sido processada/)).toBeInTheDocument()
    expect(screen.getByRole('button', RESEND).closest('[aria-live]')).toBeNull()
  })

  it('given the key belongs to another order, when rendered, then tells it was not processed without offering to resend', () => {
    renderResult({ kind: 'conflict' })

    expect(screen.getByText('Ordem não processada')).toBeInTheDocument()
    expect(screen.getByText(/pertence a outra ordem; esta não foi processada/)).toBeInTheDocument()
    expect(screen.queryByRole('button', RESEND)).not.toBeInTheDocument()
  })

  it.each([
    ['unavailable', /O reenvio não foi feito/],
    ['inProgress', /ainda está sendo processada/],
    ['validation', /O reenvio foi recusado/],
  ] as const)('given a resend that failed as %s, when rendered, then explains it and keeps the original result', (failedResend, text) => {
    render(
      <OrderResult
        submitting={false}
        submission={{ key: KEY, order: ORDER, result: { kind: 'unknown' }, failedResend }}
      />,
    )

    expect(screen.getByText('Resultado desconhecido')).toBeInTheDocument()
    expect(screen.getByText(text).closest('[aria-live]')).not.toBeNull()
    expect(screen.getByRole('button', RESEND)).toBeInTheDocument()
  })

  it('given a resend in progress, when clicking again, then keeps the order visible and does not resend', async () => {
    const onResend = vi.fn()
    render(
      <OrderResult
        submitting={false}
        resending
        submission={{ key: KEY, order: ORDER, result: { kind: 'unknown' }, failedResend: 'unavailable' }}
        onResend={onResend}
      />,
    )

    await userEvent.click(screen.getByRole('button', RESEND))

    expect(screen.getByText('Reenviando a mesma ordem…')).toBeInTheDocument()
    expect(screen.queryByText(/O reenvio não foi feito/)).not.toBeInTheDocument()
    expect(screen.getByText(/Compra de 1.000 PETR4/)).toBeInTheDocument()
    expect(screen.getByRole('button', RESEND)).toHaveAttribute('aria-disabled', 'true')
    expect(onResend).not.toHaveBeenCalled()
  })
})
