// Mirrors the OrderAccumulator HTTP contract (GET /api/exposures).
import type { OrderSymbol } from './orders'

export interface FinancialExposure {
  symbol: OrderSymbol
  /** In BRL: accepted buys minus accepted sells, so negative when sells exceed buys. */
  currentExposure: number
  /** In BRL, the same for every symbol. */
  limit: number
  /** Share of the limit in use, from 0 to 100, whatever the sign of the exposure. Not rounded. */
  utilizationPercentage: number
}
