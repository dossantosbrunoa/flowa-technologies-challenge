import { useCallback, useEffect, useRef, useState } from 'react'
import { fetchExposures } from './api/exposures'
import type { FinancialExposure } from './types/exposures'

/** Without an answer by then, the query fails: a paused service would otherwise keep it pending forever. */
export const EXPOSURES_TIMEOUT_MS = 15_000

export interface ExposuresState {
  /** The last exposure read, kept when a later query fails. */
  exposures: FinancialExposure[] | null
  loading: boolean
  /** Whether the last query failed. */
  failed: boolean
}

/**
 * Reads the exposure on mount and on each refresh. A new query cancels the previous one, whose answer is then
 * ignored, so an older answer never replaces a newer one.
 */
export function useExposures(): ExposuresState & { refresh: () => void } {
  const [state, setState] = useState<ExposuresState>({ exposures: null, loading: true, failed: false })
  const current = useRef<AbortController | null>(null)

  // Starts a query; the caller marks the state as loading.
  const query = useCallback(() => {
    current.current?.abort()
    const controller = new AbortController()
    current.current = controller
    const timeout = setTimeout(() => controller.abort(), EXPOSURES_TIMEOUT_MS)

    void fetchExposures(controller.signal).then((result) => {
      clearTimeout(timeout)
      if (current.current !== controller) {
        return
      }
      current.current = null
      setState((previous) =>
        result.kind === 'loaded'
          ? { exposures: result.exposures, loading: false, failed: false }
          : { ...previous, loading: false, failed: true },
      )
    })
  }, [])

  const refresh = useCallback(() => {
    setState((previous) => ({ ...previous, loading: true }))
    query()
  }, [query])

  // The initial state is already loading.
  useEffect(() => {
    query()
    return () => {
      current.current?.abort()
      current.current = null
    }
  }, [query])

  return { ...state, refresh }
}
