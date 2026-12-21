import type { ComponentProps } from 'react'
import { pageItems } from '../pageItems'

/**
 * A button that cannot be used now but keeps the focus: a disabled button that has the focus loses it, and the
 * keyboard user would start again from the top of the page.
 */
function PageButton({ unavailable, onClick, ...props }: ComponentProps<'button'> & { unavailable: boolean }) {
  return <button type="button" aria-disabled={unavailable} onClick={unavailable ? undefined : onClick} {...props} />
}

interface PaginationProps {
  page: number
  totalPages: number
  /** While a page is loading, choosing another one is still allowed: the newer choice wins. */
  onChange: (page: number) => void
  label: string
}

export function Pagination({ page, totalPages, onChange, label }: PaginationProps) {
  if (totalPages <= 1) {
    return null
  }

  return (
    <nav className="pagination" aria-label={label}>
      <PageButton unavailable={page <= 1} onClick={() => onChange(page - 1)}>
        Anterior
      </PageButton>
      <ul>
        {pageItems(page, totalPages).map((item, index) =>
          item === 'gap' ? (
            <li key={`gap-${index}`} className="pagination-gap" aria-hidden="true">
              …
            </li>
          ) : (
            <li key={item}>
              <PageButton
                unavailable={item === page}
                aria-current={item === page ? 'page' : undefined}
                aria-label={`Página ${item}`}
                onClick={() => onChange(item)}
              >
                {item}
              </PageButton>
            </li>
          ),
        )}
      </ul>
      <PageButton unavailable={page >= totalPages} onClick={() => onChange(page + 1)}>
        Próxima
      </PageButton>
    </nav>
  )
}
