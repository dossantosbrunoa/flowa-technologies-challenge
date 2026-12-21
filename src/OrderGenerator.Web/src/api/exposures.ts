import type { FinancialExposure } from '../types/exposures'
import { SYMBOLS } from '../types/orders'

const EXPOSURES_URL = '/api/accumulator/exposures'

/** What a query told about the exposure. A failure never means zero exposure. */
export type FetchExposuresResult = { kind: 'loaded'; exposures: FinancialExposure[] } | { kind: 'failed' }

/**
 * Reads the saved exposure of every symbol, in the order of the order form. Anything but the three symbols
 * with valid numbers is a failure, and so is an aborted request.
 */
export async function fetchExposures(signal: AbortSignal): Promise<FetchExposuresResult> {
  try {
    const response = await fetch(EXPOSURES_URL, {
      headers: { Accept: 'application/json' },
      // Every query must reach the server: an old answer would show an old exposure.
      cache: 'no-store',
      signal,
    })
    if (response.status !== 200) {
      return { kind: 'failed' }
    }
    const exposures = parseExposures(await response.json())
    return exposures ? { kind: 'loaded', exposures } : { kind: 'failed' }
  } catch {
    return { kind: 'failed' }
  }
}

function parseExposures(body: unknown): FinancialExposure[] | null {
  if (!Array.isArray(body)) {
    return null
  }
  const exposures = body.map(parseExposure)
  const ordered = SYMBOLS.map((symbol) => exposures.find((exposure) => exposure?.symbol === symbol))
  return exposures.length === SYMBOLS.length && ordered.every((exposure) => exposure)
    ? (ordered as FinancialExposure[])
    : null
}

function parseExposure(item: unknown): FinancialExposure | null {
  if (typeof item !== 'object' || item === null) {
    return null
  }
  const { symbol, currentExposure, limit, utilizationPercentage } = item as Record<string, unknown>
  const symbolOk = SYMBOLS.some((known) => known === symbol)
  const numbersOk = [currentExposure, limit, utilizationPercentage].every(
    (value) => typeof value === 'number' && Number.isFinite(value),
  )
  return symbolOk && numbersOk ? (item as FinancialExposure) : null
}
