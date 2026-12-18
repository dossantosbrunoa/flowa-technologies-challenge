import type { SubmitOrderResult } from '../api/orders'
import { describeOrder } from '../format'
import type { CreateOrderRequest, RejectionReason } from '../types/orders'

export interface Submission {
  order: CreateOrderRequest
  result: SubmitOrderResult
}

interface OrderResultProps {
  submitting: boolean
  submission: Submission | null
}

type Tone = 'success' | 'danger' | 'warning' | 'neutral'

interface View {
  tone: Tone
  label: string
  text: string
  orderId?: string
  reason?: string
  showOrder: boolean
}

const REJECTION_TEXTS: Record<RejectionReason, string> = {
  ExposureLimitExceeded: 'O limite de exposição financeira do símbolo seria ultrapassado.',
  Other: 'O motivo não foi informado.',
}

const DO_NOT_RESEND = 'Não reenvie a ordem sem antes confirmar se ela foi processada.'

function toView({ result }: Submission): View {
  switch (result.kind) {
    case 'accepted':
      return {
        tone: 'success',
        label: 'Aceita',
        text: 'A ordem foi aceita.',
        orderId: result.orderId,
        showOrder: true,
      }
    case 'rejected':
      return {
        tone: 'danger',
        label: 'Rejeitada',
        text: 'A ordem foi rejeitada e não foi executada.',
        orderId: result.orderId,
        reason: REJECTION_TEXTS[result.reason],
        showOrder: true,
      }
    case 'validation':
      return {
        tone: 'neutral',
        label: 'Dados inválidos',
        text:
          result.fields.length > 0
            ? 'A ordem não foi enviada. Corrija os campos indicados no formulário.'
            : 'A ordem não foi enviada. Os dados não puderam ser processados; revise o formulário.',
        showOrder: false,
      }
    case 'unavailable':
      return {
        tone: 'warning',
        label: 'Serviço indisponível',
        text: 'O serviço de ordens está indisponível e a ordem não foi enviada. Tente novamente mais tarde.',
        showOrder: true,
      }
    case 'unknown':
      return {
        tone: 'warning',
        label: 'Resultado desconhecido',
        text: `Não houve confirmação a tempo. A ordem pode ter sido processada. ${DO_NOT_RESEND}`,
        orderId: result.orderId,
        showOrder: true,
      }
    case 'failure':
      return {
        tone: 'danger',
        label: 'Falha técnica',
        text: `Ocorreu uma falha técnica e não é possível confirmar o resultado. ${DO_NOT_RESEND}`,
        showOrder: true,
      }
    case 'network':
      return {
        tone: 'danger',
        label: 'Falha de comunicação',
        text: `Não foi possível obter resposta do servidor e não é possível confirmar o resultado. ${DO_NOT_RESEND}`,
        showOrder: true,
      }
  }
}

export function OrderResult({ submitting, submission }: OrderResultProps) {
  const view = submission ? toView(submission) : null

  return (
    <section className="result" aria-labelledby="result-title">
      <h2 id="result-title">Resultado</h2>
      {/* Always rendered so screen readers announce every change. */}
      <div aria-live="polite" aria-atomic="true">
        {submitting && <p className="result-pending">Enviando ordem…</p>}
        {!submitting && !view && <p className="result-empty">Nenhuma ordem enviada nesta sessão.</p>}
        {!submitting && view && submission && (
          <div className={`result-card tone-${view.tone}`}>
            <p className="result-label">
              <strong>{view.label}</strong>
            </p>
            <p>{view.text}</p>
            <dl className="result-details">
              {view.showOrder && (
                <>
                  <dt>Ordem</dt>
                  <dd>{describeOrder(submission.order)}</dd>
                </>
              )}
              {view.orderId && (
                <>
                  <dt>ID da ordem</dt>
                  <dd className="order-id">{view.orderId}</dd>
                </>
              )}
              {view.reason && (
                <>
                  <dt>Motivo</dt>
                  <dd>{view.reason}</dd>
                </>
              )}
            </dl>
          </div>
        )}
      </div>
    </section>
  )
}
