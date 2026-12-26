import { useEffect, useRef, useState } from 'react'
import { locales } from './locale-context'
import { useI18n } from './locale-context'

export function LanguageSwitcher() {
  const { locale, setLocale, t } = useI18n()
  const [open, setOpen] = useState(false)
  const root = useRef<HTMLDivElement>(null)

  useEffect(() => {
    if (!open) return
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') setOpen(false)
    }
    const onDown = (e: MouseEvent) => {
      if (root.current && !root.current.contains(e.target as Node)) setOpen(false)
    }
    document.addEventListener('keydown', onKey)
    document.addEventListener('mousedown', onDown)
    return () => {
      document.removeEventListener('keydown', onKey)
      document.removeEventListener('mousedown', onDown)
    }
  }, [open])

  const current = locales.find((l) => l.id === locale) ?? locales[0]

  return (
    <div ref={root} className="relative">
      <button
        className="btn btn-ghost h-7 gap-1.5 px-2 font-mono text-[11px]"
        onClick={() => setOpen((v) => !v)}
        aria-haspopup="menu"
        aria-expanded={open}
        aria-label={t('a11y.language')}
        title={t('a11y.language')}
      >
        <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" aria-hidden="true">
          <circle cx="12" cy="12" r="10" />
          <path d="M2 12h20M12 2a15 15 0 010 20M12 2a15 15 0 000 20" />
        </svg>
        {current.short}
      </button>

      {open && (
        <ul
          role="menu"
          aria-label={t('a11y.language')}
          className="absolute right-0 z-50 mt-1 w-40 overflow-hidden rounded-md border border-line bg-ink-850 py-1 shadow-2xl"
        >
          {locales.map((l) => (
            <li key={l.id} role="none">
              <button
                role="menuitemradio"
                aria-checked={l.id === locale}
                className={`flex w-full items-center justify-between gap-2 px-3 py-1.5 text-left text-xs transition ${
                  l.id === locale ? 'bg-accent-600/15 text-accent-400' : 'text-slate-300 hover:bg-ink-800'
                }`}
                onClick={() => {
                  setLocale(l.id)
                  setOpen(false)
                }}
              >
                <span>{l.name}</span>
                <span className="font-mono text-[10px] text-slate-500">{l.short}</span>
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}
