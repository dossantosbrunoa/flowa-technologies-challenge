import { ORDER_FIELDS, type CreateOrderRequest, type OrderField } from '../types/orders'

const ORDERS_URL = '/api/orders'

/**
 * Outcome of one submission attempt. Technical payloads are never exposed; only what the UI needs.
 * 'unknown', 'failure' and 'network' mean the order may or may not have been processed.
 */
export type SubmitOrderResult =
  | { kind: 'accepted'; orderId: string; message: string }
  | { kind: 'rejected'; orderId: string; message: string }
  | { kind: 'validation'; fields: OrderField[] }
  | { kind: 'unavailable' }
  | { kind: 'unknown'; orderId?: string }
  | { kind: 'failure' }
  | { kind: 'network' }

/** Sends the order once. Never retries: a repeated order could be processed twice. */
export async function submitOrder(request: CreateOrderRequest): Promise<SubmitOrderResult> {
  let response: Response
  try {
    response = await fetch(ORDERS_URL, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Accept: 'application/json, application/problem+json' },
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
    case 503:
      return { kind: 'unavailable' }
    case 504:
      return { kind: 'unknown', orderId: readString(body, 'orderId') }
    default:
      return { kind: 'failure' }
  }
}

function parseAnswer(body: unknown): SubmitOrderResult {
  const orderId = readString(body, 'orderId')
  const status = readString(body, 'status')
  const message = readString(body, 'message') ?? ''

  if (orderId && status === 'Accepted') {
    return { kind: 'accepted', orderId, message }
  }
  if (orderId && status === 'Rejected') {
    return { kind: 'rejected', orderId, message }
  }
  // A success status with an unreadable answer: the order may have been processed.
  return { kind: 'unknown', orderId }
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
