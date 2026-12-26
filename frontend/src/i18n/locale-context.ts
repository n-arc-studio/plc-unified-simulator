import { createContext, useContext } from 'react'
import type { TKey } from './dict'

export type Locale = 'ja' | 'en'

/** データ層（モックの機種名・デバイス説明など）で使う二言語ペア */
export interface LText {
  ja: string
  en: string
}

/** LText を簡潔に作るヘルパー */
export const L = (ja: string, en: string): LText => ({ ja, en })

export interface LocaleInfo {
  id: Locale
  /** その言語の自己表記（切り替え UI に表示） */
  name: string
  short: string
  /** Intl / toLocaleString に渡す BCP-47 タグ */
  intl: string
}

export const locales: LocaleInfo[] = [
  { id: 'ja', name: '日本語', short: 'JA', intl: 'ja-JP' },
  { id: 'en', name: 'English', short: 'EN', intl: 'en-US' },
]

export const DEFAULT_LOCALE: Locale = 'ja'
export const STORAGE_KEY = 'pls.locale'

export function isLocale(v: string | null | undefined): v is Locale {
  return v === 'ja' || v === 'en'
}

/** localStorage → navigator.language → 'ja' の順で初期言語を決める */
export function detectLocale(): Locale {
  try {
    const saved = localStorage.getItem(STORAGE_KEY)
    if (isLocale(saved)) return saved
  } catch {
    /* storage 不可（プライベートモード等）は無視して進める */
  }
  const nav = typeof navigator !== 'undefined' ? navigator.language : 'ja'
  return nav.toLowerCase().startsWith('ja') ? 'ja' : 'en'
}

export interface I18n {
  locale: Locale
  setLocale: (l: Locale) => void
  /** UI 文言をキーで引く。{name} 形式のプレースホルダに params を埋め込む */
  t: (key: TKey, params?: Record<string, string | number>) => string
  /** データ層の LText を現在言語で解決する */
  tl: (text: LText) => string
  /** Intl API 用のロケールタグ */
  intl: string
}

export const LocaleCtx = createContext<I18n | null>(null)

export function useI18n(): I18n {
  const ctx = useContext(LocaleCtx)
  if (!ctx) throw new Error('useI18n must be used within LocaleProvider')
  return ctx
}
