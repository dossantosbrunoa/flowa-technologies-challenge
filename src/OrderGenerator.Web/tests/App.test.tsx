import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import App from '../src/App'
import { INVALID_MESSAGES } from '../src/validation/orderForm'

const ORDER_ID = '7916c00c-d74f-430d-9496-ba6e4c201c05'

function jsonResponse(status: number, body: unknown) {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
}

const EXPOSURES = [
  { symbol: 'PETR4', currentExposure: 0, limit: 100_000_000, utilizationPercentage: 0 },
  { symbol: 'VALE3', currentExposure: 0, limit: 100_000_000, utilizationPercentage: 0 },
  { symbol: 'VIIA4', currentExposure: 0, limit: 100_000_000, utilizationPercentage: 0 },
]

const isExposureQuery = (url: string) => url === '/api/accumulator/exposures'
const isHistoryQuery = (url: string) => url.startsWith('/api/accumulator/orders?')

const EMPTY_HISTORY = { items: [], page: 1, pageSize: 10, totalCount: 0, totalPages: 0 }

/**
 * Sends order requests to the given mock and answers every exposure query with zero exposure and every history
 * query with no orders, unless answers are given.
 */
function stubOrders(
  orders: (url: string, init: RequestInit) => Promise<Response>,
  exposures: (call: number) => Promise<Response> = async () => jsonResponse(200, EXPOSURES),
  history: (url: string) => Promise<Response> = async () => jsonResponse(200, EMPTY_HISTORY),
) {
  let exposureCalls = 0
  const fetchMock = vi.fn((url: string, init: RequestInit) =>
    isExposureQuery(url) ? exposures(exposureCalls++) : isHistoryQuery(url) ? history(url) : orders(url, init),
  )
  vi.stubGlobal('fetch', fetchMock)
  return {
    exposureCalls: () => fetchMock.mock.calls.filter(([url]) => isExposureQuery(url)).length,
    historyUrls: () => fetchMock.mock.calls.map(([url]) => url).filter(isHistoryQuery),
  }
}

/** Fills the order form; within the order tab once the history, with labels of the same name, was opened. */
async function fillValidOrder(user: ReturnType<typeof userEvent.setup>, scope: Pick<typeof screen, 'getByLabelText' | 'getByRole'> = screen) {
  await user.selectOptions(scope.getByLabelText('Símbolo'), 'PETR4')
  await user.click(scope.getByRole('radio', { name: 'Compra' }))
  await user.type(scope.getByLabelText('Quantidade'), '1000')
  await user.type(scope.getByLabelText('Preço (R$)'), '3550')
}

const SEND = { name: 'Enviar ordem' }
const RESEND = { name: 'Reenviar com segurança' }
const UUID = /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/

type Answer = 'accepted' | 'rejected' | 'network' | number

/** Answers each request in turn and records the key and the order of each one. */
function stubApi(...answers: Answer[]) {
  const requests: { key: string | null; order: unknown }[] = []
  const fetchMock = vi.fn(async (_url: string, init: RequestInit) => {
    expect(_url).toBe('/api/generator/orders')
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
  stubOrders(fetchMock)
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
  window.history.replaceState(null, '', '/')
})

describe('App', () => {
  it('given the page, when rendered, then shows no provisional processing notice', () => {
    stubOrders(vi.fn())
    render(<App />)

    expect(screen.queryByRole('note')).not.toBeInTheDocument()
    expect(screen.queryByText(/provisório/i)).not.toBeInTheDocument()
  })

  it('given the limit is exceeded, when submitted, then shows the rejection and its reason', async () => {
    stubOrders(vi.fn(async () =>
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
    stubOrders(vi.fn(() => new Promise<Response>((resolve) => (answer = resolve))))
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
    stubOrders(fetchMock)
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
    stubOrders(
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

  it('given an invalid form, when submitted, then sends nothing and does not query the exposure again', async () => {
    const fetchMock = vi.fn()
    const api = stubOrders(fetchMock)
    const user = userEvent.setup()
    render(<App />)

    await user.click(screen.getByRole('button', { name: 'Enviar ordem' }))

    expect(fetchMock).not.toHaveBeenCalled()
    expect(api.exposureCalls()).toBe(1)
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
    stubOrders(fetchMock)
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

describe('App, exposure panel', () => {
  function exposuresWith(petr4: number) {
    return EXPOSURES.map((exposure) =>
      exposure.symbol === 'PETR4'
        ? { ...exposure, currentExposure: petr4, utilizationPercentage: (100 * Math.abs(petr4)) / 100_000_000 }
        : exposure,
    )
  }

  const cardOf = (symbol: string) => screen.getByRole('listitem', { name: symbol })

  it('given the page, when opened, then queries the exposure once and shows every symbol below the form', async () => {
    const api = stubOrders(vi.fn())
    render(<App />)

    expect(await screen.findAllByRole('listitem')).toHaveLength(3)
    expect(api.exposureCalls()).toBe(1)
    expect(screen.getByRole('heading', { level: 1, name: 'Ordens e exposição' })).toBeInTheDocument()
    const panel = screen.getByRole('heading', { name: 'Exposição financeira' })
    expect(panel.compareDocumentPosition(screen.getByRole('heading', { name: 'Dados da ordem' }))).toBe(
      Node.DOCUMENT_POSITION_PRECEDING,
    )
    expect(panel.compareDocumentPosition(screen.getByRole('heading', { name: 'Resultado' }))).toBe(
      Node.DOCUMENT_POSITION_PRECEDING,
    )
  })

  it.each<[Answer, string]>([
    ['accepted', 'Aceita'],
    ['rejected', 'Rejeitada'],
    [504, 'Resultado desconhecido'],
    [503, 'Serviço indisponível'],
    ['network', 'Falha de comunicação'],
  ])('given the answer %s, when it arrives, then the exposure is queried again', async (answer, label) => {
    const requests = stubApi(answer)
    const user = await renderWithOrder()
    await screen.findAllByRole('listitem')

    await user.click(screen.getByRole('button', SEND))
    await screen.findByText(label)

    await waitFor(() => expect(fetchCalls(isExposureQuery)).toBe(2))
    expect(requests).toHaveLength(1)
  })

  it('given an unknown result, when resent, then the exposure is queried after each attempt', async () => {
    stubApi(504, 'accepted')
    const user = await renderWithOrder()
    await user.click(screen.getByRole('button', SEND))
    await user.click(await screen.findByRole('button', RESEND))
    await screen.findByText('Aceita')

    await waitFor(() => expect(fetchCalls(isExposureQuery)).toBe(3))
  })

  it('given an accepted order, when the exposure is queried again, then shows the new value', async () => {
    stubOrders(
      async () => jsonResponse(200, { orderId: ORDER_ID, status: 'Accepted', message: 'x' }),
      async (call) => jsonResponse(200, exposuresWith(call === 0 ? 0 : 35_500)),
    )
    const user = await renderWithOrder()

    await user.click(screen.getByRole('button', SEND))

    await waitFor(() => expect(within(cardOf('PETR4')).getByText(/35\.500,00/)).toBeInTheDocument())
  })

  it('given an older query answering after a newer one, when both arrive, then the newer value stays', async () => {
    let answerFirst!: (response: Response) => void
    stubOrders(
      async () => jsonResponse(200, { orderId: ORDER_ID, status: 'Accepted', message: 'x' }),
      (call) =>
        call === 0
          ? new Promise<Response>((resolve) => (answerFirst = resolve))
          : Promise.resolve(jsonResponse(200, exposuresWith(35_500))),
    )
    const user = await renderWithOrder()

    await user.click(screen.getByRole('button', SEND))
    await waitFor(() => expect(within(cardOf('PETR4')).getByText(/35\.500,00/)).toBeInTheDocument())
    await act(async () => answerFirst(jsonResponse(200, exposuresWith(0))))

    expect(within(cardOf('PETR4')).getByText(/35\.500,00/)).toBeInTheDocument()
  })

  it('given a failing exposure query, when sending and resending, then the order flow is not affected', async () => {
    const requests: string[] = []
    stubOrders(
      async (_url, init) => {
        requests.push(new Headers(init.headers).get('Idempotency-Key')!)
        return requests.length === 1
          ? jsonResponse(504, { status: 504 })
          : jsonResponse(200, { orderId: ORDER_ID, status: 'Accepted', message: 'x' })
      },
      async () => jsonResponse(500, { status: 500 }),
    )
    const user = await renderWithOrder()
    expect(await screen.findByText('Exposição indisponível no momento.')).toBeInTheDocument()

    await user.click(screen.getByRole('button', SEND))
    await user.click(await screen.findByRole('button', RESEND))

    expect(await screen.findByText('Aceita')).toBeInTheDocument()
    expect(requests).toEqual([requests[0], requests[0]])
    expect(screen.queryByText(/R\$\s0,00/)).not.toBeInTheDocument()
  })

  it('given an exposure query still pending, when sending, then the order is sent and answered', async () => {
    stubOrders(
      async () => jsonResponse(200, { orderId: ORDER_ID, status: 'Accepted', message: 'x' }),
      () => new Promise<Response>(() => {}),
    )
    const user = await renderWithOrder()
    expect(screen.getByText('Carregando exposição…')).toBeInTheDocument()

    await user.click(screen.getByRole('button', SEND))

    expect(await screen.findByText('Aceita')).toBeInTheDocument()
  })
})

function fetchCalls(filter: (url: string) => boolean) {
  return vi.mocked(fetch).mock.calls.filter(([url]) => filter(String(url))).length
}

describe('App, tabs and order history', () => {
  const HISTORY_ITEM = {
    orderId: ORDER_ID,
    symbol: 'PETR4',
    side: 'Buy',
    quantity: 1000,
    price: 35.5,
    totalValue: 35500,
    exposureImpact: 35500,
    status: 'Accepted',
    rejectionReason: null,
    submittedAt: '2026-12-20T13:00:00+00:00',
    processedAt: '2026-12-20T13:00:01+00:00',
  }
  const ONE_ORDER = { items: [HISTORY_ITEM], page: 1, pageSize: 10, totalCount: 1, totalPages: 1 }
  const tab = (name: string) => screen.getByRole('tab', { name })

  it('given the page, when opened, then has one main region with the tabs and both panels', () => {
    stubOrders(vi.fn())
    render(<App />)

    const main = screen.getByRole('main')
    expect(within(main).getByRole('tablist', { name: 'Seções' })).toBeInTheDocument()
    expect(main.querySelectorAll('[role="tabpanel"]')).toHaveLength(2)
  })

  it('given the page, when opened, then shows the new order tab and does not read the history', async () => {
    const api = stubOrders(vi.fn())
    render(<App />)

    expect(tab('Nova ordem')).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByRole('tabpanel', { name: 'Nova ordem' })).toBeVisible()
    expect(screen.getByRole('heading', { name: 'Dados da ordem' })).toBeVisible()
    await screen.findAllByRole('listitem')
    expect(api.historyUrls()).toEqual([])
  })

  it('given the new order tab, when opening the history, then reads it, shows it and keeps the tab in the address', async () => {
    const api = stubOrders(vi.fn(), undefined, async () => jsonResponse(200, ONE_ORDER))
    const user = userEvent.setup()
    render(<App />)

    await user.click(tab('Histórico'))

    expect(tab('Histórico')).toHaveAttribute('aria-selected', 'true')
    expect(window.location.hash).toBe('#historico')
    expect(await screen.findByRole('table')).toBeVisible()
    expect(screen.getByRole('heading', { name: 'Dados da ordem', hidden: true })).not.toBeVisible()
    expect(api.historyUrls()).toEqual([
      '/api/accumulator/orders?sortBy=processedAt&sortDirection=desc&page=1&pageSize=10',
    ])
  })

  it('given the history, when going back and opening it again, then reads it again with the same choices', async () => {
    const api = stubOrders(vi.fn(), undefined, async () => jsonResponse(200, ONE_ORDER))
    const user = userEvent.setup()
    render(<App />)
    await user.click(tab('Histórico'))
    await screen.findByRole('table')
    await user.selectOptions(screen.getByLabelText('Status'), 'Aceita')
    await waitFor(() => expect(api.historyUrls()).toHaveLength(2))

    await user.click(tab('Nova ordem'))
    await user.click(tab('Histórico'))

    await waitFor(() => expect(api.historyUrls()).toHaveLength(3))
    expect(api.historyUrls()[2]).toBe(api.historyUrls()[1])
    expect(api.historyUrls()[2]).toContain('status=Accepted')
    expect(window.location.hash).toBe('#historico')
  })

  it('given an unknown result and typed data, when visiting the history and coming back, then nothing is lost', async () => {
    stubApi(504)
    const user = await renderWithOrder()
    await user.click(screen.getByRole('button', SEND))
    expect(await screen.findByRole('button', RESEND)).toBeInTheDocument()

    await user.click(tab('Histórico'))
    await user.click(tab('Nova ordem'))

    expect(window.location.hash).toBe('#nova-ordem')
    expect(screen.getByRole('button', RESEND)).toBeVisible()
    expect(screen.getByLabelText('Quantidade')).toHaveValue('1000')
    expect(screen.getByLabelText('Preço (R$)')).toHaveValue('35,50')
  })

  it('given the address of the history, when the page opens, then starts on the history', async () => {
    window.history.replaceState(null, '', '/#historico')
    const api = stubOrders(vi.fn(), undefined, async () => jsonResponse(200, ONE_ORDER))

    render(<App />)

    expect(tab('Histórico')).toHaveAttribute('aria-selected', 'true')
    expect(await screen.findByRole('table')).toBeVisible()
    expect(api.historyUrls()).toHaveLength(1)
  })

  it('given the page open, when the address changes to the history, then shows it', async () => {
    stubOrders(vi.fn(), undefined, async () => jsonResponse(200, ONE_ORDER))
    render(<App />)

    act(() => {
      window.location.hash = '#historico'
    })

    await waitFor(() => expect(tab('Histórico')).toHaveAttribute('aria-selected', 'true'))
    expect(await screen.findByRole('table')).toBeVisible()
  })

  it('given the tabs, when moving with the keyboard, then the other tab is shown and focused', async () => {
    stubOrders(vi.fn())
    const user = userEvent.setup()
    render(<App />)
    tab('Nova ordem').focus()

    await user.keyboard('{ArrowRight}')

    expect(tab('Histórico')).toHaveAttribute('aria-selected', 'true')
    expect(tab('Histórico')).toHaveFocus()
    expect(screen.getByRole('tabpanel', { name: 'Histórico' })).toBeVisible()
  })

  it('given the history fails, when shown, then the exposure and the form still work', async () => {
    stubOrders(
      async () => jsonResponse(200, { orderId: ORDER_ID, status: 'Accepted', message: 'x' }),
      undefined,
      async () => jsonResponse(500, {}),
    )
    const user = userEvent.setup()
    render(<App />)
    await user.click(tab('Histórico'))
    expect(await screen.findByText('Histórico indisponível no momento.')).toBeInTheDocument()

    await user.click(tab('Nova ordem'))
    const orderTab = within(screen.getByRole('tabpanel', { name: 'Nova ordem' }))
    await fillValidOrder(user, orderTab)
    await user.click(orderTab.getByRole('button', SEND))

    expect(await orderTab.findByText('Aceita')).toBeInTheDocument()
    expect(screen.queryByText('Exposição indisponível no momento.')).not.toBeInTheDocument()
  })

  it('given the exposure fails, when opening the history, then the history is shown', async () => {
    stubOrders(vi.fn(), async () => jsonResponse(500, {}), async () => jsonResponse(200, ONE_ORDER))
    const user = userEvent.setup()
    render(<App />)
    expect(await screen.findByText('Exposição indisponível no momento.')).toBeInTheDocument()

    await user.click(tab('Histórico'))

    expect(await screen.findByRole('table')).toBeVisible()
    expect(screen.queryByText('Histórico indisponível no momento.')).not.toBeInTheDocument()
  })
})
