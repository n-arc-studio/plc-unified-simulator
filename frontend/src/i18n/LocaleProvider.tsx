import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { dictionaries, type TKey } from './dict'
import {
  DEFAULT_LOCALE,
  LocaleCtx,
  STORAGE_KEY,
  detectLocale,
  locales,
  type I18n,
  type LText,
  type Locale,
} from './locale-context'

function fill(template: string, params?: Record<string, string | number>): string {
  if (!params) return template
  return template.replace(/\{(\w+)\}/g, (_, k: string) => (k in params ? String(params[k]) : `{${k}}`))
}

export function LocaleProvider({ children }: { children: ReactNode }) {
  const [locale, setLocaleState] = useState<Locale>(() => detectLocale())

  useEffect(() => {
    document.documentElement.lang = locale
    try {
      localStorage.setItem(STORAGE_KEY, locale)
    } catch {
      /* storage 不可でも表示は続ける */
    }
  }, [locale])

  const setLocale = useCallback((l: Locale) => setLocaleState(l), [])

  const t = useCallback(
    (key: TKey, params?: Record<string, string | number>) => fill(dictionaries[locale][key], params),
    [locale],
  )

  const tl = useCallback((text: LText) => text[locale], [locale])

  const value = useMemo<I18n>(
    () => ({
      locale,
      setLocale,
      t,
      tl,
      intl: locales.find((l) => l.id === locale)?.intl ?? DEFAULT_LOCALE,
    }),
    [locale, setLocale, t, tl],
  )

  return <LocaleCtx.Provider value={value}>{children}</LocaleCtx.Provider>
}
