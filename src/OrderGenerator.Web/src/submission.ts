import type { SubmitOrderResult } from './api/orders'
import type { CreateOrderRequest } from './types/orders'

/** An order as sent, which later changes in the form do not affect, and what is known about it. */
export interface Submission {
  key: string
  order: CreateOrderRequest
  result: SubmitOrderResult
  /** Why the last resend told nothing new about the order. */
  failedResend?: FailedResend
}

export type FailedResend = 'unavailable' | 'inProgress' | 'validation'

/** Whether the order may have been processed without an answer, so it can be resent with the same key. */
export function isUnresolved(result: SubmitOrderResult): boolean {
  return ['unknown', 'failure', 'network', 'inProgress'].includes(result.kind)
}

/**
 * What is known after an attempt. A resend that was not processed says nothing about the previous attempt,
 * so the unresolved result is kept.
 */
export function afterAttempt(previous: Submission | null, attempt: Submission): Submission {
  const { kind } = attempt.result
  if (previous && (kind === 'unavailable' || kind === 'inProgress' || kind === 'validation')) {
    return { ...previous, failedResend: kind }
  }
  return attempt
}
