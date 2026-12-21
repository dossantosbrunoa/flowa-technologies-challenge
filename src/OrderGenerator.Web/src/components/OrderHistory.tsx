import { formatCurrency, formatDateTime, formatQuantity, formatSignedCurrency, SIDE_LABELS, STATUS_LABELS } from '../format'
import type { OrderHistoryItem, OrderHistoryParams, OrderSortBy, PageSize } from '../types/orderHistory'
import { ORDER_STATUSES, PAGE_SIZES } from '../types/orderHistory'
import { ORDER_SIDES, SYMBOLS } from '../types/orders'
import type { HistoryFilter, OrderHistoryActions, OrderHistoryState } from '../useOrderHistory'
import { Pagination } from './Pagination'

export const REJECTION_LABEL = 'Limite de exposição excedido'

const SORTABLE: { field: OrderSortBy; label: string }[] = [
  { field: 'processedAt', label: 'Processada em' },
  { field: 'quantity', label: 'Quantidade' },
  { field: 'price', label: 'Preço' },
  { field: 'totalValue', label: 'Total' },
]

const FILTERS: { filter: HistoryFilter; label: string; options: readonly string[]; labels?: Record<string, string> }[] = [
  { filter: 'symbol', label: 'Símbolo', options: SYMBOLS },
  { filter: 'side', label: 'Lado', options: ORDER_SIDES, labels: SIDE_LABELS },
  { filter: 'status', label: 'Status', options: ORDER_STATUSES, labels: STATUS_LABELS },
]

export function OrderHistory(props: OrderHistoryState & OrderHistoryActions) {
  const { params, data, loading, failed, setFilter, sortBy, setPage, setPageSize } = props
  const filtered = params.symbol !== null || params.side !== null || params.status !== null

  return (
    <section className="panel history" aria-labelledby="history-title" aria-busy={loading}>
      <h2 id="history-title">Histórico de ordens</h2>
      <div className="history-controls">
        {FILTERS.map(({ filter, label, options, labels }) => (
          <div className="field" key={filter}>
            <label htmlFor={`history-${filter}`}>{label}</label>
            <select
              id={`history-${filter}`}
              value={params[filter] ?? ''}
              onChange={(event) =>
                setFilter(filter, (event.target.value || null) as OrderHistoryParams[typeof filter])
              }
            >
              <option value="">Todos</option>
              {options.map((option) => (
                <option key={option} value={option}>
                  {labels?.[option] ?? option}
                </option>
              ))}
            </select>
          </div>
        ))}
        <div className="field">
          <label htmlFor="history-page-size">Por página</label>
          <select
            id="history-page-size"
            value={params.pageSize}
            onChange={(event) => setPageSize(Number(event.target.value) as PageSize)}
          >
            {PAGE_SIZES.map((size) => (
              <option key={size} value={size}>
                {size}
              </option>
            ))}
          </select>
        </div>
      </div>
      <div aria-live="polite">
        {failed && !data && <p className="history-status">Histórico indisponível no momento.</p>}
        {failed && data && (
          <p className="history-status">
            Não foi possível atualizar o histórico. Os valores abaixo podem estar desatualizados.
          </p>
        )}
        {data && !loading && <p className="hint">{describeRange(data.page, data.pageSize, data.totalCount, data.items.length)}</p>}
      </div>
      {!data && loading && <p className="hint">Carregando histórico…</p>}
      {data && data.totalCount === 0 && (
        <p className="history-empty">{filtered ? 'Nenhuma ordem com esses filtros.' : 'Nenhuma ordem avaliada.'}</p>
      )}
      {data && data.items.length > 0 && (
        <div className="history-table-wrapper">
          <table className="history-table">
            <caption className="visually-hidden">
              Ordens avaliadas, ordenadas por {SORTABLE.find(({ field }) => field === params.sortBy)!.label.toLowerCase()},{' '}
              {params.sortDirection === 'desc' ? 'decrescente' : 'crescente'}
            </caption>
            <thead>
              <tr>
                <SortableHeader params={params} field="processedAt" onSort={sortBy} />
                <th scope="col">Símbolo</th>
                <th scope="col">Lado</th>
                <SortableHeader params={params} field="quantity" onSort={sortBy} />
                <SortableHeader params={params} field="price" onSort={sortBy} />
                <SortableHeader params={params} field="totalValue" onSort={sortBy} />
                <th scope="col">Impacto na exposição</th>
                <th scope="col">Status</th>
              </tr>
            </thead>
            <tbody>
              {data.items.map((order) => (
                <OrderRow key={order.orderId} order={order} />
              ))}
            </tbody>
          </table>
        </div>
      )}
      {data && (
        <Pagination
          page={params.page}
          totalPages={data.totalPages}
          onChange={setPage}
          label="Páginas do histórico"
        />
      )}
    </section>
  )
}

function describeRange(page: number, pageSize: number, totalCount: number, shown: number): string {
  if (totalCount === 0 || shown === 0) {
    return `${totalCount} ${totalCount === 1 ? 'ordem' : 'ordens'}`
  }
  const first = (page - 1) * pageSize + 1
  return `Ordens ${first}–${first + shown - 1} de ${totalCount}`
}

function SortableHeader({
  params,
  field,
  onSort,
}: {
  params: OrderHistoryParams
  field: OrderSortBy
  onSort: (field: OrderSortBy) => void
}) {
  const label = SORTABLE.find((sortable) => sortable.field === field)!.label
  const active = params.sortBy === field
  const sort = active ? (params.sortDirection === 'desc' ? 'descending' : 'ascending') : undefined

  return (
    <th scope="col" aria-sort={sort}>
      <button type="button" className="sort" onClick={() => onSort(field)}>
        {label}
        <span aria-hidden="true">{active ? (params.sortDirection === 'desc' ? ' ▼' : ' ▲') : ''}</span>
      </button>
    </th>
  )
}

function OrderRow({ order }: { order: OrderHistoryItem }) {
  return (
    <tr className={order.status === 'Rejected' ? 'rejected' : undefined}>
      <td>{formatDateTime(order.processedAt)}</td>
      <td>{order.symbol}</td>
      <td>{SIDE_LABELS[order.side]}</td>
      <td className="number">{formatQuantity(order.quantity)}</td>
      <td className="number">{formatCurrency(order.price)}</td>
      <td className="number">{formatCurrency(order.totalValue)}</td>
      <td className="number">{formatSignedCurrency(order.exposureImpact)}</td>
      <td>
        {STATUS_LABELS[order.status]}
        {order.rejectionReason && <span className="rejection-reason">{REJECTION_LABEL}</span>}
      </td>
    </tr>
  )
}
