import { Fragment, useMemo, useState } from 'react'
import { Card, LevelBadge, type LogLevel } from '../components/ui'
import { ConfirmDialog } from '../components/Modal'
import { useToast } from '../toast-context'
import { useI18n } from '../i18n/locale-context'
import { useAppState } from '../app-context'
import type { LogEntryDto } from '../api/types'

const levels: LogLevel[] = ['ERROR', 'WARN', 'INFO', 'DEBUG']
const RENDER_LIMIT = 500

/** サーバーのログレベルを UI の 4 段階へ寄せる。 */
function toUiLevel(level: LogEntryDto['level']): LogLevel {
  switch (level) {
    case 'Error':
    case 'Critical':
      return 'ERROR'
    case 'Warning':
      return 'WARN'
    case 'Debug':
    case 'Trace':
      return 'DEBUG'
    default:
      return 'INFO'
  }
}

/** 表示用の行。サーバー由来のフィールドに加え、整形済み時刻を持つ。 */
interface Row {
  id: number
  time: string
  level: LogLevel
  source: string
  message: string
  exception: string | null
}

function toRow(entry: LogEntryDto, intl: Intl.LocalesArgument): Row {
  const d = new Date(entry.timestamp)
  return {
    id: entry.id,
    time: Number.isNaN(d.getTime()) ? entry.timestamp : d.toLocaleTimeString(intl, { hour12: false }),
    level: toUiLevel(entry.level),
    source: entry.source,
    message: entry.message,
    exception: entry.exception,
  }
}

function csvEscape(v: string): string {
  return /[",\r\n]/.test(v) ? `"${v.replace(/"/g, '""')}"` : v
}

export default function Logs() {
  const { logs, liveConnected, refreshLogs, clearLogs } = useAppState()
  const toast = useToast()
  const { t, intl } = useI18n()

  const [filter, setFilter] = useState('')
  const [active, setActive] = useState<LogLevel[]>(levels)
  const [paused, setPaused] = useState(false)
  const [open, setOpen] = useState<number | null>(null)
  const [confirmClear, setConfirmClear] = useState(false)
  // 一時停止した時点の最大 ID。これより後のログは表示から除外する
  const [frozenMaxId, setFrozenMaxId] = useState<number | null>(null)

  const source = paused && frozenMaxId !== null ? logs.filter((l) => l.id <= frozenMaxId) : logs

  const rows = useMemo(() => source.map((l) => toRow(l, intl)), [intl, source])

  const counts = useMemo(
    () =>
      levels.reduce(
        (acc, l) => ({ ...acc, [l]: rows.filter((x) => x.level === l).length }),
        {} as Record<LogLevel, number>,
      ),
    [rows],
  )

  const shown = rows.filter((l) => {
    if (!active.includes(l.level)) return false
    if (filter === '') return true
    return l.message.includes(filter) || l.source.includes(filter)
  })

  // 描画は新しい順に RENDER_LIMIT 件まで。全件は CSV エクスポートで取得できる。
  const newest = shown.slice().reverse()
  const visible = newest.length > RENDER_LIMIT ? newest.slice(0, RENDER_LIMIT) : newest

  const onExport = () => {
    const header = 'id,time,level,source,message,exception'
    const body = shown
      .map((l) => [l.id, l.time, l.level, l.source, l.message, l.exception ?? ''].map((v) => csvEscape(String(v))).join(','))
      .join('\r\n')
    const blob = new Blob([`\uFEFF${header}\r\n${body}`], { type: 'text/csv;charset=utf-8' })
    const url = URL.createObjectURL(blob)
    const a = document.createElement('a')
    a.href = url
    a.download = `plc-simulator-logs-${new Date().toISOString().slice(0, 19).replace(/[:T]/g, '')}.csv`
    a.click()
    URL.revokeObjectURL(url)
    toast.push(t('logs.toast.exported', { n: shown.length }), 'success')
  }

  const onClear = async () => {
    setConfirmClear(false)
    try {
      await clearLogs()
      setOpen(null)
      toast.push(t('logs.toast.cleared'), 'warn')
    } catch (e) {
      toast.push(t('logs.toast.clearFailed', { msg: e instanceof Error ? e.message : String(e) }), 'error')
    }
  }

  return (
    <div className="space-y-4">
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        {levels.map((l) => (
          <button
            key={l}
            onClick={() => setActive((prev) => (prev.includes(l) ? prev.filter((x) => x !== l) : [...prev, l]))}
            aria-pressed={active.includes(l)}
            className={`card px-4 py-3 text-left transition ${active.includes(l) ? '' : 'opacity-40'}`}
          >
            <div className="flex items-center justify-between">
              <LevelBadge level={l} />
              <span className="font-mono text-lg font-bold text-slate-200">{counts[l]}</span>
            </div>
            <div className="mt-1 text-[11px] text-slate-500">{t('logs.filterToggle')}</div>
          </button>
        ))}
      </div>

      <Card
        title={t('logs.title', { n: shown.length })}
        actions={
          <>
            <span
              className={`badge ${liveConnected ? 'bg-ok/15 text-ok' : 'bg-ink-700 text-slate-500'}`}
              role="status"
              aria-live="polite"
            >
              {liveConnected ? t('logs.live') : t('app.liveOff')}
            </span>
            <label className="flex items-center gap-1.5 text-xs text-slate-400">
              <input
                type="checkbox"
                checked={paused}
                onChange={(e) => {
                  const next = e.target.checked
                  setFrozenMaxId(next ? logs.reduce((m, l) => Math.max(m, l.id), 0) : null)
                  setPaused(next)
                }}
                className="accent-cyan-500"
              />
              {t('logs.pause')}
            </label>
            <input
              className="field w-40 md:w-56"
              placeholder={t('logs.searchPh')}
              value={filter}
              onChange={(e) => setFilter(e.target.value)}
              aria-label={t('logs.searchAria')}
            />
            <button className="btn btn-ghost" onClick={() => void refreshLogs()}>
              {t('dash.monitor.refresh')}
            </button>
            <button className="btn btn-ghost" onClick={onExport} disabled={shown.length === 0}>
              CSV
            </button>
            <button className="btn btn-danger" onClick={() => setConfirmClear(true)} disabled={rows.length === 0}>
              {t('logs.clear')}
            </button>
          </>
        }
      >
        <div className="scroll-thin max-h-[60vh] overflow-auto">
          <table className="tbl">
            <thead className="sticky top-0 bg-ink-850">
              <tr>
                <th scope="col" className="w-24">
                  {t('logs.col.time')}
                </th>
                <th scope="col" className="w-20">
                  {t('logs.col.level')}
                </th>
                <th scope="col" className="w-32">
                  {t('logs.col.source')}
                </th>
                <th scope="col">{t('logs.col.message')}</th>
              </tr>
            </thead>
            <tbody>
              {visible.map((l) => (
                  <Fragment key={l.id}>
                    <tr
                      onClick={() => setOpen(open === l.id ? null : l.id)}
                      className="cursor-pointer"
                      aria-expanded={open === l.id}
                    >
                      <td className="font-mono text-xs text-slate-500">{l.time}</td>
                      <td>
                        <LevelBadge level={l.level} />
                      </td>
                      <td className="font-mono text-xs text-slate-400">{l.source}</td>
                      <td className="text-slate-300">
                        <span className={open === l.id ? '' : 'line-clamp-1'}>{l.message}</span>
                      </td>
                    </tr>
                    {open === l.id && (
                      <tr>
                        <td colSpan={4} className="bg-ink-900 !py-3">
                          <div className="grid gap-2 font-mono text-[11px] text-slate-400 sm:grid-cols-3">
                            <div>
                              <span className="text-slate-500">id: </span>#{l.id}
                            </div>
                            <div>
                              <span className="text-slate-500">source: </span>
                              {l.source}
                            </div>
                            <div>
                              <span className="text-slate-500">level: </span>
                              {l.level}
                            </div>
                          </div>
                          <p className="mt-2 break-all font-mono text-xs text-slate-300">{l.message}</p>
                          {l.exception && (
                            <>
                              <div className="mt-2 text-[11px] uppercase tracking-widest text-err">{t('logs.col.exception')}</div>
                              <pre className="scroll-thin mt-1 max-h-40 overflow-auto break-all font-mono text-[11px] text-err/90">
                                {l.exception}
                              </pre>
                            </>
                          )}
                        </td>
                      </tr>
                    )}
                  </Fragment>
                ))}
              {shown.length === 0 && (
                <tr>
                  <td colSpan={4} className="py-10 text-center text-slate-500">
                    {t('logs.empty')}
                  </td>
                </tr>
              )}
            </tbody>
          </table>
        </div>
        {newest.length > RENDER_LIMIT && (
          <p className="mt-2 text-[11px] text-slate-500">{t('logs.truncated', { shown: RENDER_LIMIT, total: newest.length })}</p>
        )}
        {paused && <p className="mt-2 text-[11px] text-warn">{t('logs.pausedHint')}</p>}
      </Card>

      {confirmClear && (
        <ConfirmDialog
          title={t('logs.confirm.title')}
          message={t('logs.confirm.msg', { n: rows.length })}
          confirmLabel={t('logs.clear')}
          danger
          onCancel={() => setConfirmClear(false)}
          onConfirm={() => void onClear()}
        />
      )}
    </div>
  )
}
