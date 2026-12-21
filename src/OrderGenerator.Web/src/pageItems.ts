/** A page number, or a gap between distant pages. */
export type PageItem = number | 'gap'

/**
 * The pages to offer: always the first and the last, the current one with its neighbours, and a gap where pages
 * are skipped. A gap of a single page shows that page instead.
 */
export function pageItems(page: number, totalPages: number): PageItem[] {
  const shown = new Set([1, totalPages, page - 1, page, page + 1].filter((n) => n >= 1 && n <= totalPages))
  const sorted = [...shown].sort((a, b) => a - b)
  const items: PageItem[] = []
  for (const n of sorted) {
    const previous = items.at(-1)
    if (typeof previous === 'number' && n - previous === 2) {
      items.push(previous + 1)
    } else if (typeof previous === 'number' && n - previous > 2) {
      items.push('gap')
    }
    items.push(n)
  }
  return items
}
