import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { OrderForm } from '../../src/components/OrderForm'
import type { OrderField } from '../../src/types/orders'
import {
  PRICE_DIGITS_ONLY,
  PRICE_PASTE_INVALID,
  QUANTITY_DIGITS_ONLY,
  QUANTITY_TOO_LONG,
} from '../../src/validation/inputMasks'
import { INVALID_MESSAGES, REQUIRED_MESSAGES } from '../../src/validation/orderForm'

function renderForm(options: { submitting?: boolean; resending?: boolean; serverInvalidFields?: OrderField[] } = {}) {
  const onSubmit = vi.fn()
  const onEdit = vi.fn()
  const user = userEvent.setup()
  render(
    <OrderForm
      submitting={options.submitting ?? false}
      serverInvalidFields={options.serverInvalidFields ?? []}
      resending={options.resending}
      onEdit={onEdit}
      onSubmit={onSubmit}
    />,
  )
  return {
    onSubmit,
    onEdit,
    user,
    symbol: screen.getByLabelText('Símbolo'),
    buy: screen.getByRole('radio', { name: 'Compra' }),
    sell: screen.getByRole('radio', { name: 'Venda' }),
    quantity: screen.getByLabelText('Quantidade'),
    price: screen.getByLabelText('Preço (R$)'),
  }
}

describe('OrderForm', () => {
  it('given the form, when rendered, then offers exactly the allowed symbols and sides', () => {
    const { symbol } = renderForm()

    const options = Array.from((symbol as HTMLSelectElement).options).map((option) => option.value)
    expect(options).toEqual(['', 'PETR4', 'VALE3', 'VIIA4'])
    expect(screen.getAllByRole('radio').map((radio) => (radio as HTMLInputElement).value)).toEqual(['Buy', 'Sell'])
  })

  it('given an empty form, when submitting, then shows required errors, focuses the first field and does not submit', async () => {
    const { user, onSubmit, symbol, quantity } = renderForm()

    await user.click(screen.getByRole('button', { name: 'Enviar ordem' }))

    expect(onSubmit).not.toHaveBeenCalled()
    expect(symbol).toHaveFocus()
    expect(symbol).toHaveAttribute('aria-invalid', 'true')
    expect(symbol).toHaveAccessibleDescription(REQUIRED_MESSAGES.symbol)
    expect(quantity).toHaveAccessibleDescription(expect.stringContaining(REQUIRED_MESSAGES.quantity))
    expect(screen.getByText(REQUIRED_MESSAGES.side)).toBeInTheDocument()
    expect(screen.getByText(REQUIRED_MESSAGES.price)).toBeInTheDocument()
  })

  it('given letters and separators typed in quantity, when typing, then ignores them and explains why', async () => {
    const { user, quantity } = renderForm()

    await user.type(quantity, '12a,.')

    expect(quantity).toHaveValue('12')
    expect(screen.getByText(QUANTITY_DIGITS_ONLY)).toBeInTheDocument()
  })

  it('given a rejected character, when a valid digit is typed next, then accepts it and clears the message', async () => {
    const { user, quantity } = renderForm()

    await user.type(quantity, '1a2')

    expect(quantity).toHaveValue('12')
    expect(screen.queryByText(QUANTITY_DIGITS_ONLY)).not.toBeInTheDocument()
  })

  it('given a sixth digit in quantity, when typing, then keeps five digits and shows the maximum', async () => {
    const { user, quantity } = renderForm()

    await user.type(quantity, '999999')

    expect(quantity).toHaveValue('99999')
    expect(screen.getByText(QUANTITY_TOO_LONG)).toBeInTheDocument()
  })

  it('given a decimal pasted in quantity, when pasting, then rejects it instead of changing its meaning', async () => {
    const { user, quantity } = renderForm()

    await user.click(quantity)
    await user.paste('1.5')

    expect(quantity).toHaveValue('')
    expect(screen.getByText(QUANTITY_DIGITS_ONLY)).toBeInTheDocument()
  })

  it('given digits typed in price, when typing, then applies the comma mask from the right', async () => {
    const { user, price } = renderForm()

    await user.type(price, '3550')
    expect(price).toHaveValue('35,50')

    await user.type(price, '{Backspace}')
    expect(price).toHaveValue('3,55')
  })

  it('given a letter or dot typed in price, when typing, then ignores it and explains why', async () => {
    const { user, price } = renderForm()

    await user.type(price, '1a.')

    expect(price).toHaveValue('0,01')
    expect(screen.getByText(PRICE_DIGITS_ONLY)).toBeInTheDocument()
  })

  it.each([
    ['35.5', '35,50'],
    ['35,5', '35,50'],
  ])('given %j pasted in price, when pasting, then keeps the value as %j', async (pasted, expected) => {
    const { user, price } = renderForm()

    await user.click(price)
    await user.paste(pasted)

    expect(price).toHaveValue(expected)
  })

  it('given an invalid price pasted, when pasting, then keeps the field and shows the paste error', async () => {
    const { user, price } = renderForm()

    await user.click(price)
    await user.paste('1.000,50')

    expect(price).toHaveValue('')
    expect(screen.getByText(PRICE_PASTE_INVALID)).toBeInTheDocument()
  })

  it('given a valid form, when submitting, then sends the typed order as an API request', async () => {
    const { user, onSubmit, symbol, sell, quantity, price } = renderForm()

    await user.selectOptions(symbol, 'VALE3')
    await user.click(sell)
    await user.type(quantity, '100')
    await user.type(price, '6215')
    await user.click(screen.getByRole('button', { name: 'Enviar ordem' }))

    expect(onSubmit).toHaveBeenCalledExactlyOnceWith({ symbol: 'VALE3', side: 'Sell', quantity: 100, price: 62.15 })
  })

  it('given a price below the minimum, when submitting, then shows the price rule and does not submit', async () => {
    const { user, onSubmit, symbol, buy, quantity, price } = renderForm()

    await user.selectOptions(symbol, 'PETR4')
    await user.click(buy)
    await user.type(quantity, '0')
    await user.type(price, '0')
    await user.click(screen.getByRole('button', { name: 'Enviar ordem' }))

    expect(onSubmit).not.toHaveBeenCalled()
    expect(quantity).toHaveFocus()
    expect(screen.getByText(INVALID_MESSAGES.quantity)).toBeInTheDocument()
    expect(screen.getByText(REQUIRED_MESSAGES.price)).toBeInTheDocument()
  })

  it('given a submission in progress, when rendered, then disables the fields and the button', () => {
    const { symbol, buy, quantity, price } = renderForm({ submitting: true })

    for (const element of [symbol, buy, quantity, price]) {
      expect(element).toBeDisabled()
    }
    expect(screen.getByRole('button', { name: 'Enviando…' })).toBeDisabled()
  })

  it('given a resend in progress, when rendered, then blocks the form without saying it is being sent', () => {
    const { symbol, buy, quantity, price } = renderForm({ resending: true })

    for (const element of [symbol, buy, quantity, price]) {
      expect(element).toBeDisabled()
    }
    expect(screen.getByRole('button', { name: 'Enviar ordem' })).toBeDisabled()
  })

  it('given each field, when its value changes, then reports the edit', async () => {
    const { user, onEdit, symbol, buy, quantity, price } = renderForm()

    await user.selectOptions(symbol, 'PETR4')
    expect(onEdit).toHaveBeenCalledTimes(1)
    await user.click(buy)
    expect(onEdit).toHaveBeenCalledTimes(2)
    await user.type(quantity, '1')
    expect(onEdit).toHaveBeenCalledTimes(3)
    await user.type(price, '5')
    expect(onEdit).toHaveBeenCalledTimes(4)
  })

  it('given input that leaves the value as it was, when typing or pasting, then reports no edit', async () => {
    const { user, onEdit, buy, quantity, price } = renderForm()
    await user.click(buy)
    await user.type(quantity, '1')
    await user.type(price, '3550')
    onEdit.mockClear()

    await user.click(buy)
    await user.type(quantity, 'a')
    await user.click(price)
    await user.paste('35.5')

    expect(onEdit).not.toHaveBeenCalled()
  })

  it('given fields rejected by the server, when rendered and then edited, then shows and clears the server error', async () => {
    const { user, quantity } = renderForm({ serverInvalidFields: ['quantity'] })

    expect(screen.getByText(INVALID_MESSAGES.quantity)).toBeInTheDocument()
    expect(quantity).toHaveAttribute('aria-invalid', 'true')

    await user.type(quantity, '5')

    expect(screen.queryByText(INVALID_MESSAGES.quantity)).not.toBeInTheDocument()
    expect(quantity).not.toHaveAttribute('aria-invalid')
  })
})
