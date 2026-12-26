import type { ReactNode } from 'react'

/** UI 上で扱う 4 段階のログレベル。サーバーの 7 段階は Logs 画面で写像する。 */
export type LogLevel = 'ERROR' | 'WARN' | 'INFO' | 'DEBUG'

export function Card({
  title,
  actions,
  children,
  className = '',
}: {
  title?: string
  actions?: ReactNode
  children: ReactNode
  className?: string
}) {
  return (
    <section className={`card p-4 ${className}`}>
      {(title || actions) && (
        <header className="mb-3 flex items-center justify-between gap-3">
          {title && <h2 className="card-title">{title}</h2>}
          {actions && <div className="flex items-center gap-2">{actions}</div>}
        </header>
      )}
      {children}
    </section>
  )
}

const levelStyles: Record<LogLevel, string> = {
  ERROR: 'bg-err/15 text-err',
  WARN: 'bg-warn/15 text-warn',
  INFO: 'bg-info/15 text-info',
  DEBUG: 'bg-ink-600 text-slate-400',
}

export function LevelBadge({ level }: { level: LogLevel }) {
  return <span className={`badge ${levelStyles[level]}`}>{level}</span>
}

export function StatusDot({ on }: { on: boolean }) {
  return (
    <span className="inline-flex items-center gap-1.5 text-xs font-semibold">
      <span
        className={`h-2 w-2 rounded-full ${on ? 'bg-ok shadow-[0_0_6px_#34d399]' : 'bg-slate-600'}`}
      />
      <span className={on ? 'text-ok' : 'text-slate-500'}>{on ? 'RUNNING' : 'STOPPED'}</span>
    </span>
  )
}

export function Stat({
  label,
  value,
  sub,
  tone = 'accent',
}: {
  label: string
  value: string | number
  sub?: string
  tone?: 'accent' | 'ok' | 'warn' | 'err'
}) {
  const tones = {
    accent: 'text-accent-400',
    ok: 'text-ok',
    warn: 'text-warn',
    err: 'text-err',
  } as const
  return (
    <div className="card px-4 py-3">
      <div className="text-[11px] uppercase tracking-widest text-slate-500">{label}</div>
      <div className={`mt-1 font-mono text-2xl font-bold ${tones[tone]}`}>{value}</div>
      {sub && <div className="mt-0.5 text-[11px] text-slate-500">{sub}</div>}
    </div>
  )
}

export function Sparkline({ data, width = 96, height = 24 }: { data: number[]; width?: number; height?: number }) {
  if (data.length === 0) return null
  const min = Math.min(...data)
  const max = Math.max(...data)
  const span = max - min || 1
  const pts = data
    .map((v, i) => {
      const x = (i / (data.length - 1)) * (width - 2) + 1
      const y = height - 2 - ((v - min) / span) * (height - 4)
      return `${x.toFixed(1)},${y.toFixed(1)}`
    })
    .join(' ')
  return (
    <svg width={width} height={height} className="overflow-visible">
      <polyline points={pts} fill="none" stroke="#22d3ee" strokeWidth="1.5" />
    </svg>
  )
}
