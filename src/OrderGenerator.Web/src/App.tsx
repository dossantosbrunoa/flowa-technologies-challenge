import { useCallback, useEffect, useRef, useState } from 'react'
import { submitOrder } from './api/orders'
import { ExposurePanel } from './components/ExposurePanel'
import { OrderForm } from './components/OrderForm'
import { OrderHistory } from './components/OrderHistory'
import { OrderResult } from './components/OrderResult'
import { PageTabs } from './components/PageTabs'
import { afterAttempt, isUnresolved, type Submission } from './submission'
import type { CreateOrderRequest } from './types/orders'
import { useExposures } from './useExposures'
import { useOrderHistory } from './useOrderHistory'

type Tab = 'order' | 'history'

const TABS = [
  { id: 'order', label: 'Nova ordem' },
  { id: 'history', label: 'Histórico' },
] as const satisfies readonly { id: Tab; label: string }[]

/** The tab is kept in the address, so reloading the page keeps it. */
const TAB_HASHES: Record<Tab, string> = { order: '#nova-ordem', history: '#historico' }

function tabOf(hash: string): Tab {
  return hash === TAB_HASHES.history ? 'history' : 'order'
}

export default function App() {
  const [sending, setSending] = useState<'new' | 'resend' | null>(null)
  const [submission, setSubmission] = useState<Submission | null>(null)
  // Guards against a second submission before the first state update renders.
  const inFlight = useRef(false)
  // Identifies the order in the form; null until it is sent, and again when it becomes another order.
  const formKey = useRef<string | null>(null)
  const { refresh: refreshExposures, ...exposures } = useExposures()
  const [tab, setTab] = useState<Tab>(() => tabOf(window.location.hash))
  const shownTab = useRef(tab)
  // Counts how many times the history was opened: each opening reads it again.
  const [historyOpenings, setHistoryOpenings] = useState(() => (tab === 'history' ? 1 : 0))
  const history = useOrderHistory(tab === 'history' ? historyOpenings : null)

  const showTab = useCallback((next: Tab) => {
    if (shownTab.current === next) {
      return
    }
    shownTab.current = next
    setTab(next)
    if (next === 'history') {
      setHistoryOpenings((count) => count + 1)
    }
  }, [])

  function selectTab(next: Tab) {
    showTab(next)
    window.history.replaceState(null, '', TAB_HASHES[next])
  }

  // Follows an address typed or pasted while the page is open.
  useEffect(() => {
    const onHashChange = () => showTab(tabOf(window.location.hash))
    window.addEventListener('hashchange', onHashChange)
    return () => window.removeEventListener('hashchange', onHashChange)
  }, [showTab])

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
      <main>
        <PageTabs tabs={TABS} selected={tab} onSelect={selectTab} label="Seções" />
        {/* Hidden, not removed: the form, the result and the option to resend stay as they were. */}
        <div id="panel-order" role="tabpanel" aria-labelledby="tab-order" hidden={tab !== 'order'}>
          <div className="layout">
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
          </div>
          <ExposurePanel {...exposures} />
        </div>
        <div id="panel-history" role="tabpanel" aria-labelledby="tab-history" hidden={tab !== 'history'}>
          {/* Built on the first opening; its filters and page are kept by the hook above. */}
          {historyOpenings > 0 && <OrderHistory {...history} />}
        </div>
      </main>
    </div>
  )
}
