import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import App from '../src/App'
import { INVALID_MESSAGES } from '../src/validation/orderForm'

const ORDER_ID = '7916c00c-d74f-430d-9496-ba6e4c201c05'

function jsonResponse(status: number, body: unknown) {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
}

async function fillValidOrder(user: ReturnType<typeof userEvent.setup>) {
  await user.selectOptions(screen.getByLabelText('Símbolo'), 'PETR4')
  await user.click(screen.getByRole('radio', { name: 'Compra' }))
  await user.type(screen.getByLabelText('Quantidade'), '1000')
  await user.type(screen.getByLabelText('Preço (R$)'), '3550')
}

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('App', () => {
  it('given the page, when rendered, then shows no provisional processing notice', () => {
    render(<App />)

    expect(screen.queryByRole('note')).not.toBeInTheDocument()
    expect(screen.queryByText(/provisório/i)).not.toBeInTheDocument()
  })

  it('given the limit is exceeded, when submitted, then shows the rejection and its reason', async () => {
    vi.stubGlobal('fetch', vi.fn(async () =>
      jsonResponse(200, {
        orderId: ORDER_ID,
        status: 'Rejected',
        message: 'Financial exposure limit exceeded.',
        rejectionReason: 'ExposureLimitExceeded',
      })))
    const user = userEvent.setup()
    render(<App />)
    await fillValidOrder(user)

    await user.click(screen.getByRole('button', { name: 'Enviar ordem' }))

    expect(await screen.findByText('Rejeitada')).toBeInTheDocument()
    expect(screen.getByText('O limite de exposição financeira do símbolo seria ultrapassado.')).toBeInTheDocument()
    expect(screen.queryByText(/Financial exposure/)).not.toBeInTheDocument()
    expect(screen.getByText(ORDER_ID)).toBeInTheDocument()
  })

  it('given a valid order, when submitted, then shows sending and then the accepted result', async () => {
    let answer!: (response: Response) => void
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>((resolve) => (answer = resolve))))
    const user = userEvent.setup()
    render(<App />)
    await fillValidOrder(user)

    await user.click(screen.getByRole('button', { name: 'Enviar ordem' }))

    expect(screen.getByText('Enviando ordem…')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Enviando…' })).toBeDisabled()

    answer(jsonResponse(200, { orderId: ORDER_ID, status: 'Accepted', message: 'Order accepted successfully.' }))

    expect(await screen.findByText('Aceita')).toBeInTheDocument()
    expect(screen.queryByText(/Order accepted/)).not.toBeInTheDocument()
    expect(screen.getByText(ORDER_ID)).toBeInTheDocument()
    expect(screen.getByLabelText('Quantidade')).toHaveValue('1000')
  })

  it('given a submission in progress, when clicking submit again, then sends only one request', async () => {
    let answer!: (response: Response) => void
    const fetchMock = vi.fn(() => new Promise<Response>((resolve) => (answer = resolve)))
    vi.stubGlobal('fetch', fetchMock)
    const user = userEvent.setup()
    render(<App />)
    await fillValidOrder(user)
    const button = screen.getByRole('button', { name: 'Enviar ordem' })

    await user.click(button)
    await user.click(button)
    await user.keyboard('{Enter}')
    answer(jsonResponse(200, { orderId: ORDER_ID, status: 'Accepted', message: 'ok' }))
    await screen.findByText('Aceita')

    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('given the server rejects a field, when submitted, then marks that field and keeps the typed data', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue(jsonResponse(400, { status: 400, errors: { price: ['Price has an invalid value.'] } })),
    )
    const user = userEvent.setup()
    render(<App />)
    await fillValidOrder(user)

    await user.click(screen.getByRole('button', { name: 'Enviar ordem' }))

    expect(await screen.findByText('Dados inválidos')).toBeInTheDocument()
    expect(screen.getByText(INVALID_MESSAGES.price)).toBeInTheDocument()
    expect(screen.getByLabelText('Preço (R$)')).toHaveValue('35,50')
  })

  it('given an unknown result, when submitted, then does not retry and warns not to resend', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(504, { status: 504, orderId: ORDER_ID }))
    vi.stubGlobal('fetch', fetchMock)
    const user = userEvent.setup()
    render(<App />)
    await fillValidOrder(user)

    await user.click(screen.getByRole('button', { name: 'Enviar ordem' }))

    expect(await screen.findByText('Resultado desconhecido')).toBeInTheDocument()
    expect(screen.getByText(/Não reenvie a ordem/)).toBeInTheDocument()
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('given an invalid form, when submitted, then does not call the API', async () => {
    const fetchMock = vi.fn()
    vi.stubGlobal('fetch', fetchMock)
    const user = userEvent.setup()
    render(<App />)

    await user.click(screen.getByRole('button', { name: 'Enviar ordem' }))

    expect(fetchMock).not.toHaveBeenCalled()
  })
})
