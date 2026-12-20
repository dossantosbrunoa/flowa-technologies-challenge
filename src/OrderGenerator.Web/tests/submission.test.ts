import { describe, expect, it } from 'vitest'
import type { SubmitOrderResult } from '../src/api/orders'
import { afterAttempt, isUnresolved, type Submission } from '../src/submission'

const PREVIOUS: Submission = {
  key: '3f2b8c1e-5d4a-4e6f-9a7b-0c1d2e3f4a5b',
  order: { symbol: 'PETR4', side: 'Buy', quantity: 1000, price: 35.5 },
  result: { kind: 'unknown' },
}

describe('isUnresolved', () => {
  it.each<[SubmitOrderResult, boolean]>([
    [{ kind: 'unknown' }, true],
    [{ kind: 'failure' }, true],
    [{ kind: 'network' }, true],
    [{ kind: 'inProgress' }, true],
    [{ kind: 'accepted', orderId: 'x' }, false],
    [{ kind: 'rejected', orderId: 'x', reason: 'Other' }, false],
    [{ kind: 'conflict' }, false],
    [{ kind: 'unavailable' }, false],
    [{ kind: 'validation', fields: [] }, false],
  ])('given %o, when checked, then returns %j', (result, expected) => {
    expect(isUnresolved(result)).toBe(expected)
  })
})

describe('afterAttempt', () => {
  it.each<SubmitOrderResult>([
    { kind: 'unavailable' },
    { kind: 'inProgress' },
    { kind: 'validation', fields: ['price'] },
  ])('given an unresolved order, when the resend ends as %o, then keeps the original result with the reason', (result) => {
    expect(afterAttempt(PREVIOUS, { ...PREVIOUS, result })).toEqual({ ...PREVIOUS, failedResend: result.kind })
  })

  it.each<SubmitOrderResult>([
    { kind: 'accepted', orderId: 'x' },
    { kind: 'rejected', orderId: 'x', reason: 'Other' },
    { kind: 'conflict' },
    { kind: 'unknown' },
    { kind: 'failure' },
    { kind: 'network' },
  ])('given an earlier failed resend, when the next one ends as %o, then shows it without the old reason', (result) => {
    const attempt = { ...PREVIOUS, result }

    expect(afterAttempt({ ...PREVIOUS, failedResend: 'unavailable' }, attempt)).toEqual(attempt)
  })

  it('given a first attempt, when the service is unavailable, then shows that result', () => {
    const attempt: Submission = { ...PREVIOUS, result: { kind: 'unavailable' } }

    expect(afterAttempt(null, attempt)).toEqual(attempt)
  })
})
