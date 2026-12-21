import {
  ORDER_FIELDS,
  REJECTION_REASONS,
  type CreateOrderRequest,
  type OrderField,
  type RejectionReason,
} from '../types/orders'

const ORDERS_URL = '/api/generator/orders'

/**
 * Outcome of one submission attempt. Technical payloads are never exposed; only what the UI needs.
 * 'unknown', 'failure' and 'network' mean the order may or may not have been processed. 'inProgress' and
 * 'conflict' are about the key: its order is still being processed, or it belongs to an order with other data.
 */
export type SubmitOrderResult =
  | { kind: 'accepted'; orderId: string }
  | { kind: 'rejected'; orderId: string; reason: RejectionReason }
  | { kind: 'validation'; fields: OrderField[] }
  | { kind: 'unavailable' }
  | { kind: 'inProgress' }
  | { kind: 'conflict' }
  | { kind: 'unknown' }
  | { kind: 'failure' }
  | { kind: 'network' }

/**
 * Sends the order once; resending is always a decision of the user. The key identifies the order: repeating
 * it with the same order never counts the order twice.
 */
export async function submitOrder(request: CreateOrderRequest, key: string): Promise<SubmitOrderResult> {
  let response: Response
  try {
    response = await fetch(ORDERS_URL, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        Accept: 'application/json, application/problem+json',
        'Idempotency-Key': key,
      },
      body: JSON.stringify(request),
    })
  } catch {
    return { kind: 'network' }
  }

  const body = await readJson(response)

  switch (response.status) {
    case 200:
      return parseAnswer(body)
    case 400:
      return { kind: 'validation', fields: readInvalidFields(body) }
    case 409:
      return { kind: 'inProgress' }
    case 422:
      return { kind: 'conflict' }
    case 503:
      return { kind: 'unavailable' }
    case 504:
      return { kind: 'unknown' }
    default:
      return { kind: 'failure' }
  }
}

function parseAnswer(body: unknown): SubmitOrderResult {
  const orderId = readString(body, 'orderId')
  const status = readString(body, 'status')

  if (orderId && status === 'Accepted') {
    return { kind: 'accepted', orderId }
  }
  if (orderId && status === 'Rejected') {
    return { kind: 'rejected', orderId, reason: readRejectionReason(body) }
  }
  // A success status with an unreadable answer: the order may have been processed.
  return { kind: 'unknown' }
}

/** A missing or unknown reason does not change the result: the order was rejected. */
function readRejectionReason(body: unknown): RejectionReason {
  const value = readString(body, 'rejectionReason')
  return REJECTION_REASONS.find((reason) => reason === value) ?? 'Other'
}

function readInvalidFields(body: unknown): OrderField[] {
  const errors = isRecord(body) ? body.errors : undefined
  if (!isRecord(errors)) {
    return []
  }
  return ORDER_FIELDS.filter((field) => field in errors)
}

async function readJson(response: Response): Promise<unknown> {
  try {
    return await response.json()
  } catch {
    return undefined
  }
}

function readString(body: unknown, key: string): string | undefined {
  const value = isRecord(body) ? body[key] : undefined
  return typeof value === 'string' && value.length > 0 ? value : undefined
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}
