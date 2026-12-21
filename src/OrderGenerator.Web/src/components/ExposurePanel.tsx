import { formatCurrency, formatUtilization } from '../format'
import type { FinancialExposure } from '../types/exposures'
import type { ExposuresState } from '../useExposures'

/** From this share of the limit on, the symbol is highlighted. */
export const NEAR_LIMIT_PERCENTAGE = 80

export function ExposurePanel({ exposures, loading, failed }: ExposuresState) {
  return (
    <section className="panel exposure-panel" aria-labelledby="exposure-title" aria-busy={loading}>
      <h2 id="exposure-title">Exposição financeira</h2>
      <div aria-live="polite">
        {failed && !exposures && <p className="exposure-status">Exposição indisponível no momento.</p>}
        {failed && exposures && (
          <p className="exposure-status">
            Não foi possível atualizar a exposição. Os valores abaixo podem estar desatualizados.
          </p>
        )}
      </div>
      {!exposures && loading && <p className="hint">Carregando exposição…</p>}
      {exposures && (
        <ul className="exposure-list">
          {exposures.map((exposure) => (
            <ExposureCard key={exposure.symbol} exposure={exposure} />
          ))}
        </ul>
      )}
    </section>
  )
}

function ExposureCard({ exposure }: { exposure: FinancialExposure }) {
  const { symbol, currentExposure, limit, utilizationPercentage } = exposure
  const level =
    utilizationPercentage >= 100 ? 'at-limit' : utilizationPercentage >= NEAR_LIMIT_PERCENTAGE ? 'near-limit' : null

  return (
    <li className={`exposure-card${level ? ` ${level}` : ''}`} aria-labelledby={`exposure-${symbol}`}>
      <h3 id={`exposure-${symbol}`}>{symbol}</h3>
      <p className="exposure-value">{formatCurrency(currentExposure)}</p>
      <p className="hint">Limite: {formatCurrency(limit)}</p>
      <p>{formatUtilization(utilizationPercentage)} do limite</p>
      {/* Decorative: the text above carries the same information. */}
      <div className="exposure-bar" aria-hidden="true">
        <div style={{ width: `${Math.min(utilizationPercentage, 100)}%` }} />
      </div>
      {level === 'at-limit' && <p className="exposure-level">Limite atingido</p>}
      {level === 'near-limit' && <p className="exposure-level">Próximo do limite</p>}
    </li>
  )
}
