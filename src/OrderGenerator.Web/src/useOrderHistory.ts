import { useCallback, useEffect, useRef, useState } from 'react'
import { fetchOrderHistory } from './api/orderHistory'
import type { OrderHistoryPage, OrderHistoryParams, OrderSortBy, PageSize } from './types/orderHistory'
import { DEFAULT_HISTORY_PARAMS } from './types/orderHistory'

/** Without an answer by then, the query fails: a paused service would otherwise keep it pending forever. */
export const ORDER_HISTORY_TIMEOUT_MS = 15_000

export type HistoryFilter = 'symbol' | 'side' | 'status'

export interface OrderHistoryState {
  params: OrderHistoryParams
  /** The last page read, kept when a later query fails. */
  data: OrderHistoryPage | null
  loading: boolean
  /** Whether the last query failed. */
  failed: boolean
}

export interface OrderHistoryActions {
  /** Changes a filter and goes back to the first page. */
  setFilter: <F extends HistoryFilter>(filter: F, value: OrderHistoryParams[F]) => void
  /** Sorts by the field: the same field again flips the direction; another one starts from the largest or newest. */
  sortBy: (field: OrderSortBy) => void
  setPage: (page: number) => void
  /** Changes the page size and goes back to the first page. */
  setPageSize: (pageSize: PageSize) => void
}

interface Settled {
  key: string
  data: OrderHistoryPage | null
  failed: boolean
}

/**
 * Lists the evaluated orders while `activation` is not null, again whenever it changes (each time the history is
 * opened) and whenever the filters, sort or page change. A new query cancels the previous one, whose answer is then
 * ignored. A page past the last one, after orders disappear from a filter, moves to the last page.
 */
export function useOrderHistory(activation: number | null): OrderHistoryState & OrderHistoryActions {
  const [params, setParams] = useState(DEFAULT_HISTORY_PARAMS)
  const [settled, setSettled] = useState<Settled>({ key: '', data: null, failed: false })
  const current = useRef<AbortController | null>(null)
  const requestKey = activation === null ? null : `${activation}:${JSON.stringify(params)}`

  useEffect(() => {
    if (requestKey === null) {
      return
    }
    current.current?.abort()
    const controller = new AbortController()
    current.current = controller
    const timeout = setTimeout(() => controller.abort(), ORDER_HISTORY_TIMEOUT_MS)

    void fetchOrderHistory(params, controller.signal).then((result) => {
      clearTimeout(timeout)
      if (current.current !== controller) {
        return
      }
      current.current = null
      if (result.kind === 'loaded' && result.page.totalPages > 0 && params.page > result.page.totalPages) {
        const last = result.page.totalPages
        setParams((previous) => (previous === params ? { ...previous, page: last } : previous))
      }
      setSettled((previous) =>
        result.kind === 'loaded'
          ? { key: requestKey, data: result.page, failed: false }
          : { key: requestKey, data: previous.data, failed: true },
      )
    })
    return () => {
      clearTimeout(timeout)
      controller.abort()
      if (current.current === controller) {
        current.current = null
      }
    }
  }, [requestKey, params])

  // Each change keeps the same object when nothing changes, so that the query is not repeated.
  const setFilter = useCallback(<F extends HistoryFilter>(filter: F, value: OrderHistoryParams[F]) => {
    setParams((previous) => (previous[filter] === value ? previous : { ...previous, [filter]: value, page: 1 }))
  }, [])

  const sortBy = useCallback((field: OrderSortBy) => {
    setParams((previous) => ({
      ...previous,
      sortBy: field,
      sortDirection: previous.sortBy === field && previous.sortDirection === 'desc' ? 'asc' : 'desc',
      page: 1,
    }))
  }, [])

  const setPage = useCallback((page: number) => {
    setParams((previous) => (previous.page === page ? previous : { ...previous, page }))
  }, [])

  const setPageSize = useCallback((pageSize: PageSize) => {
    setParams((previous) => (previous.pageSize === pageSize ? previous : { ...previous, pageSize, page: 1 }))
  }, [])

  return {
    params,
    data: settled.data,
    loading: requestKey !== null && settled.key !== requestKey,
    failed: settled.failed,
    setFilter,
    sortBy,
    setPage,
    setPageSize,
  }
}
