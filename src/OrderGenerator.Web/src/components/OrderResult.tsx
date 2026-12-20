import { useEffect, useRef } from 'react'
import { describeOrder } from '../format'
import { isUnresolved, type FailedResend, type Submission } from '../submission'
import type { RejectionReason } from '../types/orders'

interface OrderResultProps {
  submitting: boolean
  /** The submission shown is being sent again. */
  resending?: boolean
  submission: Submission | null
  onResend?: (submission: Submission) => void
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

const HOW_TO_RESEND =
  'Use “Reenviar com segurança” para repetir esta ordem sem risco de duplicá-la. ' +
  '“Enviar ordem” sem alterar os dados também a repete. ' +
  'Alterar os dados cria uma nova ordem; a anterior pode ter sido processada.'

const FAILED_RESEND_TEXTS: Record<FailedResend, string> = {
  unavailable: 'O reenvio não foi feito: o serviço de ordens está indisponível. Tente novamente mais tarde.',
  inProgress: 'A ordem ainda está sendo processada. Aguarde um pouco e reenvie.',
  validation: 'O reenvio foi recusado por dados inválidos e não foi processado.',
}

function toView({ key, result }: Submission): View {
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
    case 'conflict':
      return {
        tone: 'danger',
        label: 'Ordem não processada',
        text: 'O identificador pertence a outra ordem; esta não foi processada.',
        showOrder: true,
      }
    case 'inProgress':
      return {
        tone: 'warning',
        label: 'Em processamento',
        text: `Esta ordem já foi enviada e ainda está sendo processada. ${HOW_TO_RESEND}`,
        orderId: key,
        showOrder: true,
      }
    case 'unknown':
      return {
        tone: 'warning',
        label: 'Resultado desconhecido',
        text: `Não houve confirmação do resultado. A ordem pode ter sido processada. ${HOW_TO_RESEND}`,
        orderId: key,
        showOrder: true,
      }
    case 'failure':
      return {
        tone: 'danger',
        label: 'Falha técnica',
        text: `Ocorreu uma falha técnica e não é possível confirmar o resultado. ${HOW_TO_RESEND}`,
        orderId: key,
        showOrder: true,
      }
    case 'network':
      return {
        tone: 'danger',
        label: 'Falha de comunicação',
        text: `Não foi possível obter resposta do servidor e não é possível confirmar o resultado. ${HOW_TO_RESEND}`,
        orderId: key,
        showOrder: true,
      }
  }
}

export function OrderResult({ submitting, resending = false, submission, onResend }: OrderResultProps) {
  const view = submission ? toView(submission) : null
  const canResend = !submitting && submission !== null && isUnresolved(submission.result)

  // The resend button disappears with the answer; keyboard focus goes to the result instead of being lost.
  const title = useRef<HTMLHeadingElement>(null)
  const wasResending = useRef(false)
  useEffect(() => {
    if (wasResending.current && !resending && !canResend && document.activeElement === document.body) {
      title.current?.focus()
    }
    wasResending.current = resending
  }, [resending, canResend])

  return (
    <section className="result" aria-labelledby="result-title">
      <h2 id="result-title" ref={title} tabIndex={-1}>Resultado</h2>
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
            {resending ? (
              <p className="resend-status">Reenviando a mesma ordem…</p>
            ) : (
              submission.failedResend && (
                <p className="resend-status">{FAILED_RESEND_TEXTS[submission.failedResend]}</p>
              )
            )}
          </div>
        )}
      </div>
      {canResend && (
        // aria-disabled instead of disabled, which would drop the keyboard focus while resending.
        <button
          type="button"
          className="resend"
          aria-disabled={resending}
          onClick={() => {
            if (!resending) {
              onResend?.(submission)
            }
          }}
        >
          Reenviar com segurança
        </button>
      )}
    </section>
  )
}
