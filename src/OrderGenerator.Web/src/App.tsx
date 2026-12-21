import { useRef, useState } from 'react'
import { submitOrder } from './api/orders'
import { ExposurePanel } from './components/ExposurePanel'
import { OrderForm } from './components/OrderForm'
import { OrderResult } from './components/OrderResult'
import { afterAttempt, isUnresolved, type Submission } from './submission'
import type { CreateOrderRequest } from './types/orders'
import { useExposures } from './useExposures'

export default function App() {
  const [sending, setSending] = useState<'new' | 'resend' | null>(null)
  const [submission, setSubmission] = useState<Submission | null>(null)
  // Guards against a second submission before the first state update renders.
  const inFlight = useRef(false)
  // Identifies the order in the form; null until it is sent, and again when it becomes another order.
  const formKey = useRef<string | null>(null)
  const { refresh: refreshExposures, ...exposures } = useExposures()

  async function send(key: string, order: CreateOrderRequest) {
    if (inFlight.current) {
      return
    }
    inFlight.current = true
    // The same key again, from either button, repeats an order whose result is still shown.
    const previous = submission?.key === key && isUnresolved(submission.result) ? submission : null
    setSending(previous ? 'resend' : 'new')
    if (!previous) {
      setSubmission(null)
    }
    try {
      const next = afterAttempt(previous, { key, order, result: await submitOrder(order, key) })
      setSubmission(next)
      // The form keeps its data: sending it again after an answer is another order.
      if (formKey.current === key && ['accepted', 'rejected', 'conflict'].includes(next.result.kind)) {
        formKey.current = null
      }
    } finally {
      inFlight.current = false
      setSending(null)
      // Whatever the answer, the exposure may have changed.
      refreshExposures()
    }
  }

  function handleSubmit(order: CreateOrderRequest) {
    formKey.current ??= crypto.randomUUID()
    void send(formKey.current, order)
  }

  function handleEdit() {
    formKey.current = null
  }

  const serverInvalidFields = submission?.result.kind === 'validation' ? submission.result.fields : []

  return (
    <div className="page">
      <header className="page-header">
        <h1>Ordens e exposição</h1>
      </header>
      <ExposurePanel {...exposures} />
      <main className="layout">
        <section className="panel" aria-labelledby="form-title">
          <h2 id="form-title">Dados da ordem</h2>
          <OrderForm
            submitting={sending === 'new'}
            resending={sending === 'resend'}
            serverInvalidFields={serverInvalidFields}
            onEdit={handleEdit}
            onSubmit={handleSubmit}
          />
        </section>
        <div className="panel">
          <OrderResult
            submitting={sending === 'new'}
            resending={sending === 'resend'}
            submission={submission}
            onResend={({ key, order }) => void send(key, order)}
          />
        </div>
      </main>
    </div>
  )
}
