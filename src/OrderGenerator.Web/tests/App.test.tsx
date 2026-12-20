import { act, fireEvent, render, screen } from '@testing-library/react'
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

const SEND = { name: 'Enviar ordem' }
const RESEND = { name: 'Reenviar com segurança' }
const UUID = /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/

type Answer = 'accepted' | 'rejected' | 'network' | number

/** Answers each request in turn and records the key and the order of each one. */
function stubApi(...answers: Answer[]) {
  const requests: { key: string | null; order: unknown }[] = []
  const fetchMock = vi.fn(async (_url: string, init: RequestInit) => {
    const answer = answers[requests.length]
    requests.push({
      key: new Headers(init.headers).get('Idempotency-Key'),
      order: JSON.parse(init.body as string),
    })
    if (answer === 'network') {
      throw new TypeError('Failed to fetch')
    }
    if (answer === 'accepted' || answer === 'rejected') {
      const status = answer === 'accepted' ? 'Accepted' : 'Rejected'
      return jsonResponse(200, { orderId: ORDER_ID, status, message: 'x' })
    }
    return jsonResponse(answer, { status: answer })
  })
  vi.stubGlobal('fetch', fetchMock)
  return requests
}

async function renderWithOrder() {
  const user = userEvent.setup()
  render(<App />)
  await fillValidOrder(user)
  return user
}

afterEach(() => {
  vi.useRealTimers()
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

  it('given an invalid form, when submitted, then does not call the API', async () => {
    const fetchMock = vi.fn()
    vi.stubGlobal('fetch', fetchMock)
    const user = userEvent.setup()
    render(<App />)

    await user.click(screen.getByRole('button', { name: 'Enviar ordem' }))

    expect(fetchMock).not.toHaveBeenCalled()
  })
})

describe('App, key of the next order', () => {
  it('given a valid order, when submitted, then sends a generated UUID that is not part of the order', async () => {
    const requests = stubApi('accepted')
    const user = await renderWithOrder()

    await user.click(screen.getByRole('button', SEND))
    await screen.findByText('Aceita')

    expect(requests).toHaveLength(1)
    expect(requests[0].key).toMatch(UUID)
    expect(requests[0].order).toEqual({ symbol: 'PETR4', side: 'Buy', quantity: 1000, price: 35.5 })
  })

  it.each([
    ['accepted', 'Aceita'],
    ['rejected', 'Rejeitada'],
  ] as const)('given an order %s, when sending the same data again, then it is a new order with another key', async (answer, label) => {
    const requests = stubApi(answer, 'accepted')
    const user = await renderWithOrder()

    await user.click(screen.getByRole('button', SEND))
    await screen.findByText(label)
    await user.click(screen.getByRole('button', SEND))
    await screen.findByText('Aceita')

    expect(requests).toHaveLength(2)
    expect(requests[1].order).toEqual(requests[0].order)
    expect(requests[1].key).not.toBe(requests[0].key)
  })

  it.each<[Answer, string]>([
    [504, 'Resultado desconhecido'],
    [500, 'Falha técnica'],
    ['network', 'Falha de comunicação'],
    [503, 'Serviço indisponível'],
    [400, 'Dados inválidos'],
  ])('given the answer %s, when sending without changes, then repeats the key', async (answer, label) => {
    const requests = stubApi(answer, 'accepted')
    const user = await renderWithOrder()

    await user.click(screen.getByRole('button', SEND))
    await screen.findByText(label)
    await user.click(screen.getByRole('button', SEND))
    await screen.findByText('Aceita')

    expect(requests[1]).toEqual(requests[0])
  })

  it.each([
    ['symbol', (user: ReturnType<typeof userEvent.setup>) => user.selectOptions(screen.getByLabelText('Símbolo'), 'VALE3')],
    ['side', (user: ReturnType<typeof userEvent.setup>) => user.click(screen.getByRole('radio', { name: 'Venda' }))],
    ['quantity', (user: ReturnType<typeof userEvent.setup>) => user.type(screen.getByLabelText('Quantidade'), '0')],
    ['price', (user: ReturnType<typeof userEvent.setup>) => user.type(screen.getByLabelText('Preço (R$)'), '1')],
  ])('given an unknown result, when the %s changes, then the next order gets another key', async (_, change) => {
    const requests = stubApi(504, 'accepted')
    const user = await renderWithOrder()
    await user.click(screen.getByRole('button', SEND))
    await screen.findByText('Resultado desconhecido')

    await change(user)
    await user.click(screen.getByRole('button', SEND))
    await screen.findByText('Aceita')

    expect(requests[1].key).toMatch(UUID)
    expect(requests[1].key).not.toBe(requests[0].key)
    expect(requests[1].order).not.toEqual(requests[0].order)
  })

  it('given an unknown result, when a value changes and returns, then the next order still gets another key', async () => {
    const requests = stubApi(504, 'accepted')
    const user = await renderWithOrder()
    await user.click(screen.getByRole('button', SEND))
    await screen.findByText('Resultado desconhecido')

    await user.type(screen.getByLabelText('Quantidade'), '0{Backspace}')
    await user.click(screen.getByRole('button', SEND))
    await screen.findByText('Aceita')

    expect(requests[1].order).toEqual(requests[0].order)
    expect(requests[1].key).not.toBe(requests[0].key)
  })
})

describe('App, safe resend', () => {
  it('given an unknown result and an edited form, when resending, then repeats the original key and order', async () => {
    const requests = stubApi(504, 'accepted')
    const user = await renderWithOrder()
    await user.click(screen.getByRole('button', SEND))
    await screen.findByText('Resultado desconhecido')
    await user.type(screen.getByLabelText('Quantidade'), '0')

    await user.click(screen.getByRole('button', RESEND))
    await screen.findByText('Aceita')

    expect(requests).toHaveLength(2)
    expect(requests[1]).toEqual(requests[0])
    expect(screen.getByLabelText('Quantidade')).toHaveValue('10000')
    expect(screen.queryByRole('button', RESEND)).not.toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Resultado' })).toHaveFocus()
  })

  it('given a resent order accepted, when sending the unchanged form, then it is another order', async () => {
    const requests = stubApi(504, 'accepted', 'rejected')
    const user = await renderWithOrder()
    await user.click(screen.getByRole('button', SEND))
    await user.click(await screen.findByRole('button', RESEND))
    await screen.findByText('Aceita')

    await user.click(screen.getByRole('button', SEND))
    await screen.findByText('Rejeitada')

    expect(requests[2].key).not.toBe(requests[0].key)
  })

  it.each<[Answer, RegExp]>([
    [503, /O reenvio não foi feito/],
    [409, /ainda está sendo processada/],
    [400, /O reenvio foi recusado/],
  ])('given an unknown result, when the resend is answered with %s, then the result stays unknown and can be resent', async (answer, text) => {
    const requests = stubApi(504, answer, 'accepted')
    const user = await renderWithOrder()
    await user.click(screen.getByRole('button', SEND))
    await user.click(await screen.findByRole('button', RESEND))

    expect(await screen.findByText(text)).toBeInTheDocument()
    expect(screen.getByText('Resultado desconhecido')).toBeInTheDocument()
    await user.click(screen.getByRole('button', RESEND))
    await screen.findByText('Aceita')

    expect(requests.map((request) => request.key)).toEqual(Array(3).fill(requests[0].key))
  })

  it('given an unknown result, when the unchanged form is sent without service, then the result stays unknown', async () => {
    stubApi(504, 503)
    const user = await renderWithOrder()
    await user.click(screen.getByRole('button', SEND))
    await screen.findByText('Resultado desconhecido')

    await user.click(screen.getByRole('button', SEND))

    expect(await screen.findByText(/O reenvio não foi feito/)).toBeInTheDocument()
    expect(screen.getByText('Resultado desconhecido')).toBeInTheDocument()
  })

  it('given the key belongs to another order, when resending, then stops offering it and the next order gets another key', async () => {
    const requests = stubApi(504, 422, 'accepted')
    const user = await renderWithOrder()
    await user.click(screen.getByRole('button', SEND))
    await user.click(await screen.findByRole('button', RESEND))

    expect(await screen.findByText('Ordem não processada')).toBeInTheDocument()
    expect(screen.queryByRole('button', RESEND)).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', SEND))
    await screen.findByText('Aceita')

    expect(requests[2].key).not.toBe(requests[0].key)
  })

  it('given a resend in progress, when clicking everything again, then sends one request and keeps the focus', async () => {
    let answer!: (response: Response) => void
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(jsonResponse(504, { status: 504 }))
      .mockImplementationOnce(() => new Promise<Response>((resolve) => (answer = resolve)))
    vi.stubGlobal('fetch', fetchMock)
    const user = await renderWithOrder()
    await user.click(screen.getByRole('button', SEND))
    const resend = await screen.findByRole('button', RESEND)

    await user.dblClick(resend)
    await user.click(screen.getByRole('button', SEND))

    expect(screen.getByText('Reenviando a mesma ordem…')).toBeInTheDocument()
    expect(screen.getByText(/Compra de 1.000 PETR4/)).toBeInTheDocument()
    expect(resend).toBeInTheDocument()
    expect(fetchMock).toHaveBeenCalledTimes(2)

    await act(async () => answer(jsonResponse(504, { status: 504 })))
    expect(screen.queryByText('Reenviando a mesma ordem…')).not.toBeInTheDocument()
    expect(screen.getByRole('button', RESEND)).toHaveAttribute('aria-disabled', 'false')
  })

  it('given an unknown result, when time passes, then nothing is resent by itself', async () => {
    const requests = stubApi(504)
    await renderWithOrder()
    // user-event waits on timers of its own, which would never end with these ones.
    vi.useFakeTimers()

    fireEvent.click(screen.getByRole('button', SEND))
    await act(() => vi.advanceTimersByTimeAsync(10 * 60_000))

    expect(screen.getByText('Resultado desconhecido')).toBeInTheDocument()
    expect(requests).toHaveLength(1)
  })
})
