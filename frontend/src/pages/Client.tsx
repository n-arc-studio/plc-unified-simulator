import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Card, Sparkline } from '../components/ui'
import { useToast } from '../toast-context'
import { useI18n } from '../i18n/locale-context'
import { useAppState } from '../app-context'
import { api } from '../api/client'
import type { DeviceInfoDto } from '../api/types'

const readFormats = ['short', 'dec', 'hex', 'bin', 'float'] as const
type ReadFormat = (typeof readFormats)[number]

const TREND_LEN = 24

interface Monitored {
  type: string
  address: number
  label: string
  value: string
  trend: number[]
}

/** ワード値を指定書式で表示する。 */
function formatWord(word: number | null, bytes: number[], fmt: ReadFormat): string {
  if (word === null) {
    if (bytes.length === 0) return '—'
    return bytes.map((b) => b.toString(16).padStart(2, '0')).join(' ')
  }
  switch (fmt) {
    case 'hex':
      return `0x${word.toString(16).toUpperCase().padStart(4, '0')}`
    case 'bin':
      return word.toString(2).padStart(16, '0')
    case 'float': {
      const view = new DataView(new ArrayBuffer(4))
      view.setUint16(0, word & 0xffff, true)
      view.setUint16(2, 0, true)
      return view.getFloat32(0, true).toFixed(4)
    }
    default:
      return String(word)
  }
}

export default function Client() {
  const { sims, protocols } = useAppState()
  const toast = useToast()
  const { t } = useI18n()

  const running = useMemo(() => sims.filter((s) => s.running), [sims])

  const [target, setTarget] = useState('')
  const [attached, setAttached] = useState('')
  const [list, setList] = useState<Monitored[]>([])
  const [monitoring, setMonitoring] = useState(false)
  const [intervalMs, setIntervalMs] = useState('1000')
  const [format, setFormat] = useState<ReadFormat>('short')
  const [kind, setKind] = useState('D')
  const [number, setNumber] = useState('100')
  const [words, setWords] = useState('1')
  const [writeVal, setWriteVal] = useState('1234')
  const [readResult, setReadResult] = useState<string | null>(null)

  const [devProtocol, setDevProtocol] = useState('mitsubishi')
  const [devSeries, setDevSeries] = useState('')
  const [devices, setDevices] = useState<DeviceInfoDto[]>([])

  // 接続先が停止・削除されたら自動的に切断扱いになる
  const serverId = running.some((s) => (s.serverId ?? '') === attached) ? attached : ''
  const connected = serverId !== ''

  // --- デバイス種別カタログ ---------------------------------------------
  useEffect(() => {
    let cancelled = false
    api
      .devices(devProtocol)
      .then((rows) => {
        if (!cancelled) setDevices(rows)
      })
      .catch(() => {
        if (!cancelled) setDevices([])
      })
    return () => {
      cancelled = true
    }
  }, [devProtocol])

  useEffect(() => {
    let cancelled = false
    api
      .series(devProtocol)
      .then((rows) => {
        if (cancelled) return
        const names = rows.map((r) => r.name)
        setDevSeries((prev) => (names.includes(prev) ? prev : (names[0] ?? '')))
      })
      .catch(() => {
        /* カタログ無しプロトコルは無視 */
      })
    return () => {
      cancelled = true
    }
  }, [devProtocol])

  const addr = useMemo(() => `${kind.toUpperCase()}${number}`, [kind, number])

  const doRead = useCallback(async () => {
    if (!serverId) return
    try {
      const snap = await api.readDevice(serverId, kind.toUpperCase(), Number(number) || 0, Number(words) || 1)
      if (snap.bytes.length === 0) {
        setReadResult(null)
        toast.push(t('client.toast.readEmpty', { addr }), 'warn')
        return
      }
      setReadResult(formatWord(snap.word, snap.bytes, format))
      toast.push(t('client.toast.read', { addr }), 'info')
    } catch (e) {
      toast.push(t('client.toast.readFailed', { msg: message(e) }), 'error')
    }
  }, [addr, format, kind, number, serverId, t, toast, words])

  const doWrite = useCallback(async () => {
    if (!serverId) return
    try {
      const v = Number(writeVal)
      const body = Number.isFinite(v) ? { word: Math.trunc(v) & 0xffff } : { bytes: [0] }
      const snap = await api.writeDevice(serverId, kind.toUpperCase(), Number(number) || 0, body, Number(words) || 1)
      setReadResult(formatWord(snap.word, snap.bytes, format))
      toast.push(t('client.toast.written', { addr, value: writeVal }), 'success')
    } catch (e) {
      toast.push(t('client.toast.writeFailed', { msg: message(e) }), 'error')
    }
  }, [addr, format, kind, number, serverId, t, toast, writeVal, words])

  // --- 監視ポーリング ----------------------------------------------------
  const pollRef = useRef(false)
  useEffect(() => {
    if (!monitoring || !serverId || list.length === 0) return
    const ms = Math.max(250, Number(intervalMs) || 1000)

    const tick = async () => {
      if (pollRef.current) return
      pollRef.current = true
      try {
        for (const m of list) {
          try {
            const snap = await api.readDevice(serverId, m.type, m.address)
            const num = snap.word ?? 0
            setList((prev) =>
              prev.map((x) =>
                x.label === m.label
                  ? { ...x, value: formatWord(snap.word, snap.bytes, format), trend: [...x.trend, num].slice(-TREND_LEN) }
                  : x,
              ),
            )
          } catch {
            /* 一時的な読み取り失敗は無視 */
          }
        }
      } finally {
        pollRef.current = false
      }
    }

    void tick()
    const id = setInterval(() => void tick(), ms)
    return () => clearInterval(id)
  }, [format, intervalMs, list, monitoring, serverId])

  const addMonitored = () => {
    const label = addr
    if (list.some((d) => d.label === label)) {
      toast.push(t('client.toast.monExists', { addr: label }), 'warn')
      return
    }
    setList((p) => [...p, { type: kind.toUpperCase(), address: Number(number) || 0, label, value: '—', trend: [] }])
    toast.push(t('client.toast.monAdded', { addr: label }), 'success')
  }

  return (
    <div className="space-y-4">
      <Card title={t('client.connTitle')}>
        <p className="mb-3 text-xs text-slate-500">{t('client.connDesc')}</p>
        <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
          <label className="text-xs text-slate-400">
            {t('client.simulator')}
            <select className="field mt-1 w-full" value={target} onChange={(e) => setTarget(e.target.value)}>
              <option value="">-</option>
              {running.map((s) => (
                <option key={s.serverId ?? s.id} value={s.serverId ?? ''}>
                  {s.serverId} ({s.protocol})
                </option>
              ))}
            </select>
          </label>
          <label className="text-xs text-slate-400">
            {t('common.protocol')}
            <input className="field mt-1 w-full" value={protocols.find((p) => p.id === running.find((s) => s.serverId === target)?.protocol)?.displayName ?? '-'} readOnly />
          </label>
          <label className="text-xs text-slate-400">
            {t('common.host')}
            <input className="field mt-1 w-full font-mono" defaultValue="127.0.0.1" readOnly />
          </label>
          <label className="text-xs text-slate-400">
            {t('common.port')}
            <input
              className="field mt-1 w-full font-mono"
              value={running.find((s) => s.serverId === target)?.tcp ?? '-'}
              readOnly
            />
          </label>
        </div>
        {running.length === 0 && <p className="mt-3 text-[11px] text-warn">{t('client.noSim')}</p>}
        <div className="mt-4 flex items-center gap-3">
          {connected ? (
            <button
              className="btn btn-danger"
              onClick={() => {
                setAttached('')
                setMonitoring(false)
                toast.push(t('client.toast.disconnected'), 'warn')
              }}
            >
              {t('client.disconnect')}
            </button>
          ) : (
            <button
              className="btn btn-primary"
              disabled={!target}
              onClick={() => {
                setAttached(target)
                const s = running.find((x) => x.serverId === target)
                toast.push(t('client.toast.connected', { protocol: s?.protocol ?? target, transport: 'TCP' }), 'success')
              }}
            >
              {t('client.connect')}
            </button>
          )}
          <span
            className={`badge ${connected ? 'bg-ok/15 text-ok' : 'bg-ink-700 text-slate-500'}`}
            aria-live="polite"
          >
            {connected ? t('client.stateConnected') : t('client.stateDisconnected')}
          </span>
        </div>
      </Card>

      <Card title={t('client.rwTitle')}>
        <div className="grid grid-cols-2 gap-3 md:grid-cols-5">
          <label className="text-xs text-slate-400">
            {t('client.kind')}
            <input className="field mt-1 w-full font-mono" value={kind} onChange={(e) => setKind(e.target.value)} />
          </label>
          <label className="text-xs text-slate-400">
            {t('client.number')}
            <input className="field mt-1 w-full font-mono" value={number} onChange={(e) => setNumber(e.target.value)} />
          </label>
          <label className="text-xs text-slate-400">
            {t('client.words')}
            <input className="field mt-1 w-full font-mono" value={words} onChange={(e) => setWords(e.target.value)} />
          </label>
          <label className="text-xs text-slate-400">
            {t('client.format')}
            <select className="field mt-1 w-full" value={format} onChange={(e) => setFormat(e.target.value as ReadFormat)}>
              {readFormats.map((f) => (
                <option key={f}>{f}</option>
              ))}
            </select>
          </label>
          <label className="text-xs text-slate-400">
            {t('client.writeVal')}
            <input className="field mt-1 w-full font-mono" value={writeVal} onChange={(e) => setWriteVal(e.target.value)} />
          </label>
        </div>
        <div className="mt-3 flex gap-2">
          <button className="btn btn-ghost" disabled={!connected} onClick={() => void doRead()}>
            {t('client.btnRead')}
          </button>
          <button className="btn btn-primary" disabled={!connected} onClick={() => void doWrite()}>
            {t('client.btnWrite')}
          </button>
          <button className="btn btn-ghost" onClick={addMonitored}>
            {t('client.btnAddMon')}
          </button>
          {!connected && <span className="self-center text-[11px] text-slate-500">{t('client.needConnect')}</span>}
        </div>
        <div className="mt-4 rounded-md border border-line bg-ink-900 p-3">
          <div className="text-[11px] uppercase tracking-widest text-slate-500">{t('client.readResult')}</div>
          <div className="mt-1 font-mono text-lg text-accent-400" aria-live="polite">
            {readResult ?? '—'} <span className="text-xs text-slate-500">({format}, {addr})</span>
          </div>
        </div>
      </Card>

      <Card title={t('client.devicesTitle', { n: devices.length })}>
        <div className="mb-3 flex gap-2">
          <select
            className="field w-40"
            value={devProtocol}
            onChange={(e) => setDevProtocol(e.target.value)}
            aria-label={t('common.protocol')}
          >
            {protocols.map((p) => (
              <option key={p.id} value={p.id}>
                {p.displayName}
              </option>
            ))}
          </select>
          {devSeries && (
            <input className="field w-56 font-mono" value={devSeries} readOnly aria-label={t('common.series')} />
          )}
        </div>
        <div className="scroll-thin max-h-72 overflow-auto">
          <table className="tbl">
            <thead className="sticky top-0 bg-ink-850">
              <tr>
                <th className="w-20">{t('client.devCol.type')}</th>
                <th className="w-20">{t('client.devCol.code')}</th>
                <th className="w-20">{t('client.devCol.kind')}</th>
                <th>{t('common.description')}</th>
              </tr>
            </thead>
            <tbody>
              {devices.map((d) => (
                <tr key={`${d.type}-${d.code}`}>
                  <td className="font-mono font-semibold text-accent-400">{d.type}</td>
                  <td className="font-mono text-xs">
                    0x{d.code.toString(16).toUpperCase().padStart(2, '0')}
                  </td>
                  <td>
                    <span className={`badge ${d.isWord ? 'bg-info/15 text-info' : 'bg-warn/15 text-warn'}`}>
                      {d.isWord ? 'word' : 'bit'}
                    </span>
                  </td>
                  <td className="text-xs text-slate-500">{d.name}</td>
                </tr>
              ))}
              {devices.length === 0 && (
                <tr>
                  <td colSpan={4} className="py-10 text-center text-slate-500">
                    {t('common.empty')}
                  </td>
                </tr>
              )}
            </tbody>
          </table>
        </div>
      </Card>

      <Card
        title={t('client.monTitle')}
        actions={
          <>
            <label className="text-xs text-slate-400">
              {t('client.monInterval')}
              <input
                className="field ml-2 w-20 font-mono"
                value={intervalMs}
                onChange={(e) => setIntervalMs(e.target.value)}
              />
            </label>
            {monitoring ? (
              <button
                className="btn btn-danger"
                onClick={() => {
                  setMonitoring(false)
                  toast.push(t('client.toast.monStopped'), 'warn')
                }}
              >
                {t('client.monStop')}
              </button>
            ) : (
              <button
                className="btn btn-primary"
                disabled={!connected || list.length === 0}
                onClick={() => {
                  setMonitoring(true)
                  toast.push(t('client.toast.monStarted'), 'success')
                }}
              >
                {t('client.monStart')}
              </button>
            )}
          </>
        }
      >
        <table className="tbl">
          <thead>
            <tr>
              <th className="w-28">{t('client.monCol.device')}</th>
              <th className="w-32">{t('client.monCol.value')}</th>
              <th className="w-28">{t('client.monCol.trend')}</th>
              <th className="text-right">{t('common.actions')}</th>
            </tr>
          </thead>
          <tbody>
            {list.map((d) => (
              <tr key={d.label}>
                <td className="font-mono font-semibold text-accent-400">{d.label}</td>
                <td className="font-mono text-slate-200">{d.value}</td>
                <td>
                  <Sparkline data={d.trend} />
                </td>
                <td className="text-right">
                  <button
                    className="btn btn-ghost"
                    onClick={() => {
                      setList((p) => p.filter((x) => x.label !== d.label))
                      toast.push(t('client.toast.monRemoved', { addr: d.label }), 'info')
                    }}
                  >
                    {t('common.delete')}
                  </button>
                </td>
              </tr>
            ))}
            {list.length === 0 && (
              <tr>
                <td colSpan={4} className="py-10 text-center text-slate-500">
                  {t('client.monEmpty')}
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </Card>
    </div>
  )
}

function message(e: unknown): string {
  return e instanceof Error ? e.message : String(e)
}
