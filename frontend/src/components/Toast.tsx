import { useState, useCallback, type ReactNode } from 'react'
import { ToastCtx, type ToastItem, type ToastVariant } from '../toast-context'
import { useI18n } from '../i18n/locale-context'

const variantStyle: Record<ToastVariant, string> = {
  success: 'border-ok/40 bg-ok/10 text-ok',
  error: 'border-err/40 bg-err/10 text-err',
  warn: 'border-warn/40 bg-warn/10 text-warn',
  info: 'border-accent-400/40 bg-accent-500/10 text-accent-300',
}

const variantIcon: Record<ToastVariant, string> = {
  success: 'M20 6L9 17l-5-5',
  error: 'M18 6L6 18M6 6l12 12',
  warn: 'M12 9v4m0 4h.01M10.29 3.86L1.82 18a2 2 0 001.71 3h16.94a2 2 0 001.71-3L13.71 3.86a2 2 0 00-3.42 0z',
  info: 'M12 16v-4m0-4h.01M12 22a10 10 0 100-20 10 10 0 000 20z',
}

export function ToastProvider({ children }: { children: ReactNode }) {
  const [toasts, setToasts] = useState<ToastItem[]>([])
  const { t } = useI18n()

  const push = useCallback((message: string, variant: ToastVariant = 'info') => {
    const id = Date.now() + Math.random()
    setToasts((prev) => [...prev, { id, message, variant }])
    setTimeout(() => setToasts((prev) => prev.filter((x) => x.id !== id)), 3200)
  }, [])

  const dismiss = (id: number) => setToasts((prev) => prev.filter((x) => x.id !== id))

  return (
    <ToastCtx.Provider value={{ push }}>
      {children}
      <div
        className="fixed bottom-4 right-4 z-50 flex w-[min(22rem,calc(100vw-2rem))] flex-col gap-2"
        role="status"
        aria-live="polite"
      >
        {toasts.map((toast) => (
          <div
            key={toast.id}
            className={`toast-in flex items-start gap-2.5 rounded-lg border px-3.5 py-3 text-[13px] shadow-2xl backdrop-blur-sm ${variantStyle[toast.variant]}`}
          >
            <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" className="mt-0.5 shrink-0">
              <path d={variantIcon[toast.variant]} />
            </svg>
            <span className="flex-1">{toast.message}</span>
            <button
              onClick={() => dismiss(toast.id)}
              aria-label={t('a11y.close')}
              className="shrink-0 opacity-60 transition hover:opacity-100"
            >
              <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round">
                <path d="M18 6L6 18M6 6l12 12" />
              </svg>
            </button>
          </div>
        ))}
      </div>
    </ToastCtx.Provider>
  )
}
