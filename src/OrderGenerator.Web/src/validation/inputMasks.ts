// Input filters for the order form. A change that would alter the meaning of what the user
// typed is rejected (the previous value is kept) instead of being silently transformed.

export type InputResult = { accepted: true; value: string } | { accepted: false; message: string }

const MAX_QUANTITY_DIGITS = 5
const MAX_PRICE_DIGITS = 5

export const QUANTITY_DIGITS_ONLY = 'Digite apenas números inteiros, sem vírgula ou ponto.'
export const QUANTITY_TOO_LONG = 'A quantidade máxima é 99.999.'
export const PRICE_DIGITS_ONLY = 'Digite apenas números; a vírgula é inserida automaticamente.'
export const PRICE_TOO_LONG = 'O preço máximo é 999,99.'
export const PRICE_PASTE_INVALID = 'Valor colado inválido. Use, por exemplo, 35,50.'

/** Quantity accepts digits only (no decimals, signs or letters), up to 5 digits. */
export function filterQuantityInput(raw: string): InputResult {
  if (!/^\d*$/.test(raw)) {
    return { accepted: false, message: QUANTITY_DIGITS_ONLY }
  }
  if (raw.length > MAX_QUANTITY_DIGITS) {
    return { accepted: false, message: QUANTITY_TOO_LONG }
  }
  return { accepted: true, value: raw }
}

/**
 * Currency-style mask: digits fill from the right and the comma is placed automatically
 * ("3" -> "0,03", "3550" -> "35,50"). Letters, dots and other characters are rejected.
 */
export function maskPriceInput(raw: string): InputResult {
  if (!/^[\d,]*$/.test(raw)) {
    return { accepted: false, message: PRICE_DIGITS_ONLY }
  }
  const digits = raw.replace(/\D/g, '').replace(/^0+/, '')
  if (digits.length > MAX_PRICE_DIGITS) {
    return { accepted: false, message: PRICE_TOO_LONG }
  }
  return { accepted: true, value: digits === '' ? '' : formatCents(digits) }
}

/** Pasted prices keep their value: "35.5" or "35,5" becomes "35,50"; anything else is rejected. */
export function parsePastedPrice(text: string): InputResult {
  const match = /^\s*(\d{1,3})(?:[.,](\d{1,2}))?\s*$/.exec(text)
  if (!match) {
    return { accepted: false, message: PRICE_PASTE_INVALID }
  }
  const integer = String(Number(match[1]))
  const decimals = (match[2] ?? '').padEnd(2, '0')
  return { accepted: true, value: `${integer},${decimals}` }
}

function formatCents(digits: string): string {
  const padded = digits.padStart(3, '0')
  return `${padded.slice(0, -2)},${padded.slice(-2)}`
}
