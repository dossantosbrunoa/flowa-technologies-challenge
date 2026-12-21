import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { ExposurePanel } from '../../src/components/ExposurePanel'
import type { FinancialExposure } from '../../src/types/exposures'

function exposure(symbol: FinancialExposure['symbol'], currentExposure: number): FinancialExposure {
  return { symbol, currentExposure, limit: 100_000_000, utilizationPercentage: (100 * Math.abs(currentExposure)) / 1e8 }
}

const EXPOSURES = [exposure('PETR4', -35_500), exposure('VALE3', 0), exposure('VIIA4', 80_000_000)]

function renderPanel(props: Partial<Parameters<typeof ExposurePanel>[0]> = {}) {
  render(<ExposurePanel exposures={EXPOSURES} loading={false} failed={false} {...props} />)
}

const text = (element: HTMLElement) => element.textContent!.replace(/\s/g, ' ')
const card = (symbol: string) => screen.getByRole('listitem', { name: symbol })

describe('ExposurePanel', () => {
  it('given exposures, when rendered, then shows value, limit and share of each symbol', () => {
    renderPanel()

    expect(screen.getAllByRole('listitem').map((item) => within(item).getByRole('heading').textContent)).toEqual([
      'PETR4',
      'VALE3',
      'VIIA4',
    ])
    expect(text(card('PETR4'))).toContain('-R$ 35.500,00')
    expect(text(card('PETR4'))).toContain('Limite: R$ 100.000.000,00')
    expect(text(card('PETR4'))).toContain('0,03% do limite')
    expect(text(card('VALE3'))).toContain('R$ 0,00')
    expect(text(card('VALE3'))).toContain('0,00% do limite')
    expect(screen.queryByText(/comprad|vendid/i)).not.toBeInTheDocument()
  })

  it.each([
    [79_999_999.99, null],
    [80_000_000, 'Próximo do limite'],
    [-99_999_999.99, 'Próximo do limite'],
    [100_000_000, 'Limite atingido'],
    [-100_000_000, 'Limite atingido'],
  ])('given an exposure of %s, when rendered, then the level text is %s', (value, level) => {
    renderPanel({ exposures: [exposure('PETR4', value), exposure('VALE3', 0), exposure('VIIA4', 0)] })

    const item = card('PETR4')
    if (level) {
      expect(within(item).getByText(level)).toBeInTheDocument()
    } else {
      expect(within(item).queryByText(/limite (atingido)?$/i, { selector: '.exposure-level' })).not.toBeInTheDocument()
    }
    expect(within(card('VALE3')).queryByText(/Próximo do limite|Limite atingido/)).not.toBeInTheDocument()
  })

  it('given the bar, when rendered, then it is hidden from assistive technology and capped at the limit', () => {
    renderPanel()

    const bar = card('VIIA4').querySelector('.exposure-bar')!
    expect(bar).toHaveAttribute('aria-hidden', 'true')
    expect((bar.firstChild as HTMLElement).style.width).toBe('80%')
  })

  it('given the first query in progress, when rendered, then shows loading and no value', () => {
    renderPanel({ exposures: null, loading: true })

    expect(screen.getByText('Carregando exposição…')).toBeInTheDocument()
    expect(screen.queryByRole('listitem')).not.toBeInTheDocument()
  })

  it('given a failure without data, when rendered, then says it is unavailable instead of showing zero', () => {
    renderPanel({ exposures: null, failed: true })

    expect(screen.getByText('Exposição indisponível no momento.')).toBeInTheDocument()
    expect(screen.queryByText(/R\$/)).not.toBeInTheDocument()
  })

  it('given a failure after data, when rendered, then keeps the data and warns that it may be outdated', () => {
    renderPanel({ failed: true })

    expect(
      screen.getByText('Não foi possível atualizar a exposição. Os valores abaixo podem estar desatualizados.'),
    ).toBeInTheDocument()
    expect(screen.getAllByRole('listitem')).toHaveLength(3)
  })

  it('given a failure, when announced, then the message is in a live region', () => {
    renderPanel({ failed: true })

    expect(screen.getByText(/Não foi possível atualizar/).closest('[aria-live]')).toHaveAttribute('aria-live', 'polite')
  })

  it.each([
    ['loaded data', {}],
    ['a query in progress', { loading: true }],
    ['a failure', { failed: true }],
  ])('given %s, when rendered, then there is no refresh button nor reading time', (_, props) => {
    renderPanel(props)

    expect(screen.queryByRole('button')).not.toBeInTheDocument()
    expect(screen.queryByText(/Atualizado|\d{2}:\d{2}/)).not.toBeInTheDocument()
  })
})
