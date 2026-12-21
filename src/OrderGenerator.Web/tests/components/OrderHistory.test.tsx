import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { OrderHistory, REJECTION_LABEL } from '../../src/components/OrderHistory'
import type { OrderHistoryItem, OrderHistoryPage } from '../../src/types/orderHistory'
import { DEFAULT_HISTORY_PARAMS } from '../../src/types/orderHistory'

const PROCESSED_AT = new Date(2026, 11, 20, 14, 30, 5).toISOString()

function item(overrides: Partial<OrderHistoryItem> = {}): OrderHistoryItem {
  return {
    orderId: '8b0c8f8e-3f6a-4f61-9d7e-0f1d2c3b4a59',
    symbol: 'PETR4',
    side: 'Sell',
    quantity: 1000,
    price: 35.5,
    totalValue: 35500,
    exposureImpact: -35500,
    status: 'Accepted',
    rejectionReason: null,
    submittedAt: PROCESSED_AT,
    processedAt: PROCESSED_AT,
    ...overrides,
  }
}

const REJECTED = item({
  orderId: '1d6f0a52-7c2e-4b8a-a1f3-5e9d8c7b6a40',
  symbol: 'VALE3',
  side: 'Buy',
  quantity: 99999,
  price: 999.99,
  totalValue: 99998000.01,
  exposureImpact: 0,
  status: 'Rejected',
  rejectionReason: 'ExposureLimitExceeded',
})

function pageOf(items: OrderHistoryItem[], overrides: Partial<OrderHistoryPage> = {}): OrderHistoryPage {
  return { items, page: 1, pageSize: 10, totalCount: items.length, totalPages: items.length ? 1 : 0, ...overrides }
}

function renderHistory(props: Partial<Parameters<typeof OrderHistory>[0]> = {}) {
  const actions = { setFilter: vi.fn(), sortBy: vi.fn(), setPage: vi.fn(), setPageSize: vi.fn() }
  render(
    <OrderHistory
      params={DEFAULT_HISTORY_PARAMS}
      data={pageOf([item(), REJECTED])}
      loading={false}
      failed={false}
      {...actions}
      {...props}
    />,
  )
  return actions
}

const text = (element: HTMLElement) => element.textContent!.replace(/\s/g, ' ')
const rows = () => within(screen.getByRole('table')).getAllByRole('row').slice(1)

describe('OrderHistory', () => {
  it('given orders, when rendered, then shows each one with formatted values in its columns and without its id', () => {
    renderHistory()

    expect(within(screen.getByRole('table')).getAllByRole('columnheader').map((header) => header.textContent)).toEqual([
      'Processada em ▼',
      'Símbolo',
      'Lado',
      'Quantidade',
      'Preço',
      'Total',
      'Impacto na exposição',
      'Status',
    ])
    const cells = within(rows()[0]).getAllByRole('cell').map(text)
    expect(cells).toEqual([
      '20/12/2026, 14:30:05',
      'PETR4',
      'Venda',
      '1.000',
      'R$ 35,50',
      'R$ 35.500,00',
      '-R$ 35.500,00',
      'Aceita',
    ])
    expect(screen.queryByText(/8b0c8f8e/)).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Copiar/ })).not.toBeInTheDocument()
  })

  it('given a rejected order, when rendered, then shows its reason and no impact', () => {
    renderHistory()

    const cells = within(rows()[1]).getAllByRole('cell').map(text)
    expect(cells.slice(3, 8)).toEqual(['99.999', 'R$ 999,99', 'R$ 99.998.000,01', 'R$ 0,00', `Rejeitada${REJECTION_LABEL}`])
  })

  it('given the sort, when rendered, then only its column announces the direction', () => {
    renderHistory({ params: { ...DEFAULT_HISTORY_PARAMS, sortBy: 'price', sortDirection: 'asc' } })

    expect(screen.getByRole('columnheader', { name: /Preço/ })).toHaveAttribute('aria-sort', 'ascending')
    expect(screen.getByRole('columnheader', { name: /Processada em/ })).not.toHaveAttribute('aria-sort')
    expect(screen.getByRole('columnheader', { name: 'Símbolo' })).not.toHaveAttribute('aria-sort')
    expect(screen.getByRole('table')).toHaveAccessibleName(/ordenadas por preço, crescente/)
  })

  it.each([
    ['Processada em', 'processedAt'],
    ['Quantidade', 'quantity'],
    ['Preço', 'price'],
    ['Total', 'totalValue'],
  ])('given orders, when clicking the %s header, then sorts by %s', async (label, field) => {
    const { sortBy } = renderHistory()

    await userEvent.setup().click(screen.getByRole('button', { name: new RegExp(`^${label}`) }))

    expect(sortBy).toHaveBeenCalledWith(field)
  })

  it('given the filters, when choosing values, then changes each filter and "Todos" clears it', async () => {
    const { setFilter } = renderHistory()
    const user = userEvent.setup()

    await user.selectOptions(screen.getByLabelText('Símbolo'), 'VIIA4')
    await user.selectOptions(screen.getByLabelText('Lado'), 'Compra')
    await user.selectOptions(screen.getByLabelText('Status'), 'Rejeitada')

    expect(setFilter.mock.calls).toEqual([
      ['symbol', 'VIIA4'],
      ['side', 'Buy'],
      ['status', 'Rejected'],
    ])
  })

  it('given a chosen filter, when choosing "Todos", then clears it', async () => {
    const { setFilter } = renderHistory({ params: { ...DEFAULT_HISTORY_PARAMS, side: 'Sell' } })

    await userEvent.setup().selectOptions(screen.getByLabelText('Lado'), 'Todos')

    expect(setFilter).toHaveBeenCalledWith('side', null)
  })

  it('given the page size, when choosing another, then asks for it as a number', async () => {
    const { setPageSize } = renderHistory()

    await userEvent.setup().selectOptions(screen.getByLabelText('Por página'), '50')

    expect(setPageSize).toHaveBeenCalledWith(50)
  })

  it('given a later page, when rendered, then shows which orders of the total are listed and the pages', async () => {
    const { setPage } = renderHistory({
      params: { ...DEFAULT_HISTORY_PARAMS, page: 2 },
      data: pageOf([item(), REJECTED], { page: 2, totalCount: 12, totalPages: 2 }),
    })

    expect(screen.getByText('Ordens 11–12 de 12')).toBeInTheDocument()
    await userEvent.setup().click(screen.getByRole('button', { name: 'Página 1' }))
    expect(setPage).toHaveBeenCalledWith(1)
  })

  it.each([
    [{}, 'Nenhuma ordem avaliada.'],
    [{ status: 'Rejected' as const }, 'Nenhuma ordem com esses filtros.'],
  ])('given no order, when rendered with filters %j, then says so without a table', (filters, message) => {
    renderHistory({ params: { ...DEFAULT_HISTORY_PARAMS, ...filters }, data: pageOf([]) })

    expect(screen.getByText(message)).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
    expect(screen.queryByRole('navigation')).not.toBeInTheDocument()
  })

  it('given the first query in progress, when rendered, then shows loading and no table', () => {
    renderHistory({ data: null, loading: true })

    expect(screen.getByText('Carregando histórico…')).toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Histórico de ordens' })).toHaveAttribute('aria-busy', 'true')
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  it('given a failure without data, when rendered, then says it is unavailable instead of showing no orders', () => {
    renderHistory({ data: null, failed: true })

    expect(screen.getByText('Histórico indisponível no momento.')).toBeInTheDocument()
    expect(screen.queryByText(/Nenhuma ordem/)).not.toBeInTheDocument()
  })

  it('given a failure after data, when rendered, then keeps the orders and warns in a live region', () => {
    renderHistory({ failed: true })

    const warning = screen.getByText('Não foi possível atualizar o histórico. Os valores abaixo podem estar desatualizados.')
    expect(warning.closest('[aria-live]')).toHaveAttribute('aria-live', 'polite')
    expect(rows()).toHaveLength(2)
  })
})
