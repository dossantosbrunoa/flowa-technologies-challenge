import { useRef, useState } from 'react'
import { submitOrder } from './api/orders'
import { OrderForm } from './components/OrderForm'
import { OrderResult, type Submission } from './components/OrderResult'
import type { CreateOrderRequest } from './types/orders'

export default function App() {
  const [submitting, setSubmitting] = useState(false)
  const [submission, setSubmission] = useState<Submission | null>(null)
  // Guards against a second submission before the first state update renders.
  const inFlight = useRef(false)

  async function handleSubmit(order: CreateOrderRequest) {
    if (inFlight.current) {
      return
    }
    inFlight.current = true
    setSubmitting(true)
    setSubmission(null)
    try {
      const result = await submitOrder(order)
      setSubmission({ order, result })
    } finally {
      inFlight.current = false
      setSubmitting(false)
    }
  }

  const serverInvalidFields = submission?.result.kind === 'validation' ? submission.result.fields : []

  return (
    <div className="page">
      <header className="page-header">
        <h1>Nova ordem</h1>
        <p className="provisional-notice" role="note">
          <strong>Processamento provisório.</strong> A ordem é enviada ao OrderAccumulator via FIX, mas o limite
          de exposição ainda não é avaliado: a resposta não indica que o limite foi verificado.
        </p>
      </header>
      <main className="layout">
        <section className="panel" aria-labelledby="form-title">
          <h2 id="form-title">Dados da ordem</h2>
          <OrderForm submitting={submitting} serverInvalidFields={serverInvalidFields} onSubmit={handleSubmit} />
        </section>
        <div className="panel">
          <OrderResult submitting={submitting} submission={submission} />
        </div>
      </main>
    </div>
  )
}
