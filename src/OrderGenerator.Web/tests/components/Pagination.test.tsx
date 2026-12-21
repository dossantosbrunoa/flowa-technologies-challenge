import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { Pagination } from '../../src/components/Pagination'

function renderPagination(page: number, totalPages: number) {
  const onChange = vi.fn()
  render(<Pagination page={page} totalPages={totalPages} onChange={onChange} label="Páginas" />)
  return onChange
}

describe('Pagination', () => {
  it.each([0, 1])('given %i pages, when rendered, then shows no navigation', (totalPages) => {
    renderPagination(1, totalPages)

    expect(screen.queryByRole('navigation')).not.toBeInTheDocument()
  })

  it('given a middle page, when rendered, then marks it as current and offers its neighbours and the ends', () => {
    renderPagination(5, 10)

    const pages = screen.getAllByRole('button', { name: /^Página/ })
    expect(pages.map((button) => button.textContent)).toEqual(['1', '4', '5', '6', '10'])
    expect(screen.getByRole('button', { name: 'Página 5' })).toHaveAttribute('aria-current', 'page')
    expect(screen.getByRole('button', { name: 'Página 4' })).not.toHaveAttribute('aria-current')
    expect(screen.getByRole('navigation', { name: 'Páginas' })).toBeInTheDocument()
  })

  it('given the first page, when rendered, then previous and the current page are unavailable and next is available', () => {
    renderPagination(1, 3)

    expect(screen.getByRole('button', { name: 'Anterior' })).toHaveAttribute('aria-disabled', 'true')
    expect(screen.getByRole('button', { name: 'Página 1' })).toHaveAttribute('aria-disabled', 'true')
    expect(screen.getByRole('button', { name: 'Próxima' })).toHaveAttribute('aria-disabled', 'false')
  })

  it('given the last page, when rendered, then next is unavailable and previous is available', () => {
    renderPagination(3, 3)

    expect(screen.getByRole('button', { name: 'Próxima' })).toHaveAttribute('aria-disabled', 'true')
    expect(screen.getByRole('button', { name: 'Anterior' })).toHaveAttribute('aria-disabled', 'false')
  })

  it('given unavailable buttons, when clicking them, then nothing is asked and they keep the focus', async () => {
    const onChange = renderPagination(1, 3)
    const user = userEvent.setup()

    await user.click(screen.getByRole('button', { name: 'Anterior' }))
    await user.click(screen.getByRole('button', { name: 'Página 1' }))

    expect(onChange).not.toHaveBeenCalled()
    expect(screen.getByRole('button', { name: 'Página 1' })).toHaveFocus()
    expect(screen.getAllByRole('button').every((button) => !(button as HTMLButtonElement).disabled)).toBe(true)
  })

  it('given a page, when choosing a number, previous or next, then asks for that page', async () => {
    const onChange = renderPagination(5, 10)
    const user = userEvent.setup()

    await user.click(screen.getByRole('button', { name: 'Página 10' }))
    await user.click(screen.getByRole('button', { name: 'Anterior' }))
    await user.click(screen.getByRole('button', { name: 'Próxima' }))

    expect(onChange.mock.calls).toEqual([[10], [4], [6]])
  })
})
