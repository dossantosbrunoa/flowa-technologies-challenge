import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { PageTabs } from '../../src/components/PageTabs'

const TABS = [
  { id: 'order', label: 'Nova ordem' },
  { id: 'history', label: 'Histórico' },
] as const

function renderTabs(selected: 'order' | 'history' = 'order') {
  const onSelect = vi.fn()
  render(<PageTabs tabs={TABS} selected={selected} onSelect={onSelect} label="Seções" />)
  return onSelect
}

describe('PageTabs', () => {
  it('given a selected tab, when rendered, then only it is selected and reachable with Tab', () => {
    renderTabs('history')

    const order = screen.getByRole('tab', { name: 'Nova ordem' })
    const history = screen.getByRole('tab', { name: 'Histórico' })
    expect(screen.getByRole('tablist', { name: 'Seções' })).toBeInTheDocument()
    expect(history).toHaveAttribute('aria-selected', 'true')
    expect(order).toHaveAttribute('aria-selected', 'false')
    expect(history).toHaveAttribute('tabindex', '0')
    expect(order).toHaveAttribute('tabindex', '-1')
    expect(history).toHaveAttribute('aria-controls', 'panel-history')
    expect(history).toHaveAttribute('id', 'tab-history')
  })

  it('given the tabs, when clicking one, then selects it', async () => {
    const onSelect = renderTabs()

    await userEvent.setup().click(screen.getByRole('tab', { name: 'Histórico' }))

    expect(onSelect).toHaveBeenCalledWith('history')
  })

  it.each([
    ['{ArrowRight}', 'history'],
    ['{ArrowLeft}', 'history'],
    ['{End}', 'history'],
    ['{Home}', 'order'],
  ])('given the first tab focused, when pressing %s, then selects %s', async (key, expected) => {
    const onSelect = renderTabs()
    const user = userEvent.setup()
    screen.getByRole('tab', { name: 'Nova ordem' }).focus()

    await user.keyboard(key)

    expect(onSelect).toHaveBeenCalledWith(expected)
    expect(document.activeElement).toBe(screen.getByRole('tab', { name: expected === 'order' ? 'Nova ordem' : 'Histórico' }))
  })

  it('given a focused tab, when pressing another key, then nothing is selected', async () => {
    const onSelect = renderTabs()
    screen.getByRole('tab', { name: 'Nova ordem' }).focus()

    await userEvent.setup().keyboard('a')

    expect(onSelect).not.toHaveBeenCalled()
  })
})
