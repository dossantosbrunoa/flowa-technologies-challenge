import { useState, type ChangeEvent, type ClipboardEvent, type FormEvent } from 'react'
import { SIDE_LABELS } from '../format'
import { ORDER_FIELDS, ORDER_SIDES, SYMBOLS, type CreateOrderRequest, type OrderField } from '../types/orders'
import {
  EMPTY_FORM,
  INVALID_MESSAGES,
  validateOrderForm,
  type FieldErrors,
  type OrderFormValues,
} from '../validation/orderForm'
import { filterQuantityInput, maskPriceInput, parsePastedPrice, type InputResult } from '../validation/inputMasks'

interface OrderFormProps {
  submitting: boolean
  /** Blocks the form without presenting its order as the one being sent. */
  resending?: boolean
  /** Fields the API reported as invalid on the last attempt. */
  serverInvalidFields: readonly OrderField[]
  /** Called when the value of a field changes. */
  onEdit?: () => void
  onSubmit: (request: CreateOrderRequest) => void
}

export function OrderForm({ submitting, resending = false, serverInvalidFields, onEdit, onSubmit }: OrderFormProps) {
  const blocked = submitting || resending
  const [values, setValues] = useState<OrderFormValues>(EMPTY_FORM)
  const [errors, setErrors] = useState<FieldErrors>({})
  const [editedSinceSubmit, setEditedSinceSubmit] = useState<readonly OrderField[]>([])

  const errorFor = (field: OrderField): string | undefined =>
    errors[field] ??
    (serverInvalidFields.includes(field) && !editedSinceSubmit.includes(field) ? INVALID_MESSAGES[field] : undefined)

  function update<K extends keyof OrderFormValues>(field: K, value: OrderFormValues[K]) {
    setValues((current) => ({ ...current, [field]: value }))
    setErrors((current) => ({ ...current, [field]: undefined }))
    setEditedSinceSubmit((current) => (current.includes(field) ? current : [...current, field]))
    if (value !== values[field]) {
      onEdit?.()
    }
  }

  /** Applies a filtered input; a rejected change keeps the previous value and explains why. */
  function applyInput(field: 'quantity' | 'price', result: InputResult) {
    if (result.accepted) {
      update(field, result.value)
    } else {
      setErrors((current) => ({ ...current, [field]: result.message }))
    }
  }

  function handlePricePaste(event: ClipboardEvent<HTMLInputElement>) {
    event.preventDefault()
    applyInput('price', parsePastedPrice(event.clipboardData.getData('text')))
  }

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (blocked) {
      return
    }

    const result = validateOrderForm(values)
    if (!result.valid) {
      setErrors(result.errors)
      const firstInvalid = ORDER_FIELDS.find((field) => result.errors[field])
      if (firstInvalid) {
        document.getElementById(fieldId(firstInvalid))?.focus()
      }
      return
    }

    setErrors({})
    setEditedSinceSubmit([])
    onSubmit(result.request)
  }

  const describedBy = (field: OrderField, hint?: string) =>
    [hint, errorFor(field) ? errorId(field) : undefined].filter(Boolean).join(' ') || undefined

  return (
    <form className="order-form" onSubmit={handleSubmit} noValidate aria-busy={blocked}>
      <div className="field">
        <label htmlFor={fieldId('symbol')}>Símbolo</label>
        <select
          id={fieldId('symbol')}
          value={values.symbol}
          onChange={(event: ChangeEvent<HTMLSelectElement>) =>
            update('symbol', event.target.value as OrderFormValues['symbol'])
          }
          aria-required="true"
          aria-invalid={errorFor('symbol') ? true : undefined}
          aria-describedby={describedBy('symbol')}
          disabled={blocked}
        >
          <option value="">Selecione</option>
          {SYMBOLS.map((symbol) => (
            <option key={symbol} value={symbol}>
              {symbol}
            </option>
          ))}
        </select>
        <FieldError field="symbol" message={errorFor('symbol')} />
      </div>

      <fieldset className="field" aria-describedby={describedBy('side')} aria-invalid={errorFor('side') ? true : undefined}>
        <legend>Lado</legend>
        <div className="side-options">
          {ORDER_SIDES.map((side, index) => (
            <label key={side} className="side-option">
              <input
                id={index === 0 ? fieldId('side') : undefined}
                type="radio"
                name="side"
                value={side}
                checked={values.side === side}
                onChange={() => update('side', side)}
                aria-required="true"
                disabled={blocked}
              />
              {SIDE_LABELS[side]}
            </label>
          ))}
        </div>
        <FieldError field="side" message={errorFor('side')} />
      </fieldset>

      <div className="field">
        <label htmlFor={fieldId('quantity')}>Quantidade</label>
        <input
          id={fieldId('quantity')}
          type="text"
          inputMode="numeric"
          autoComplete="off"
          value={values.quantity}
          onChange={(event) => applyInput('quantity', filterQuantityInput(event.target.value))}
          aria-required="true"
          aria-invalid={errorFor('quantity') ? true : undefined}
          aria-describedby={describedBy('quantity', 'quantity-hint')}
          disabled={blocked}
        />
        <p id="quantity-hint" className="hint">
          Somente números inteiros, de 1 a 99.999.
        </p>
        <FieldError field="quantity" message={errorFor('quantity')} />
      </div>

      <div className="field">
        <label htmlFor={fieldId('price')}>Preço (R$)</label>
        <input
          id={fieldId('price')}
          type="text"
          inputMode="numeric"
          autoComplete="off"
          placeholder="0,00"
          value={values.price}
          onChange={(event) => applyInput('price', maskPriceInput(event.target.value))}
          onPaste={handlePricePaste}
          aria-required="true"
          aria-invalid={errorFor('price') ? true : undefined}
          aria-describedby={describedBy('price', 'price-hint')}
          disabled={blocked}
        />
        <p id="price-hint" className="hint">
          Digite apenas números; a vírgula é inserida automaticamente. De 0,01 a 999,99.
        </p>
        <FieldError field="price" message={errorFor('price')} />
      </div>

      <button type="submit" className="submit" disabled={blocked}>
        {submitting ? 'Enviando…' : 'Enviar ordem'}
      </button>
    </form>
  )
}

/** Always rendered (empty when valid) so screen readers announce messages, including rejected keystrokes. */
function FieldError({ field, message }: { field: OrderField; message?: string }) {
  return (
    <p id={errorId(field)} className="field-error" aria-live="polite">
      {message}
    </p>
  )
}

const fieldId = (field: OrderField) => `order-${field}`
const errorId = (field: OrderField) => `order-${field}-error`
