import { describe, expect, it } from 'vitest'
import { pageItems } from '../src/pageItems'

describe('pageItems', () => {
  it.each([
    [1, 1, [1]],
    [1, 2, [1, 2]],
    [2, 3, [1, 2, 3]],
    [1, 5, [1, 2, 'gap', 5]],
    [3, 5, [1, 2, 3, 4, 5]],
    [5, 5, [1, 'gap', 4, 5]],
    [1, 4, [1, 2, 3, 4]],
    [5, 10, [1, 'gap', 4, 5, 6, 'gap', 10]],
    [4, 10, [1, 2, 3, 4, 5, 'gap', 10]],
    [50, 100, [1, 'gap', 49, 50, 51, 'gap', 100]],
  ])('given page %i of %i, when listing pages, then offers %j', (page, totalPages, expected) => {
    expect(pageItems(page, totalPages)).toEqual(expected)
  })
})
