import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Card, Stat, StatusDot } from '../components/ui'
import { ConfirmDialog, Modal } from '../components/Modal'
import { useToast } from '../toast-context'
import { useAppState, type SimulatorRow } from '../app-context'
import { useI18n } from '../i18n/locale-context'
import { api } from '../api/client'
import { parseAddress } from '../api/address'
import { formatUptime } from '../format'
import type { ProtocolDto, StartSimulatorRequest } from '../api/types'

const WATCH_KEY = 'pls.watch'
const SNAPSHOT_KEY = 'pls.snapshotPath'
const DEFAULT_WATCH = ['D100', 'D101', 'M0', 'M1']

/** 例外を UI 向けメッセージ文字列に潰す。 */
function msg(e: unknown): string {
  return e instanceof Error ? e.message : String(e)
}

interface WatchValue {
  value: string
  updatedAt: string
  unset: boolean
}

function loadWatch(): string[] {
  try {
    const raw = localStorage.getItem(WATCH_KEY)
    if (!raw) return DEFAULT_WATCH
    const parsed = JSON.parse(raw) as string[]
    return Array.isArray(parsed) ? parsed : DEFAULT_WATCH
  } catch {
    return DEFAULT_WATCH
  }
}

function NewSimulatorModal({
  protocols,
  onClose,
  onCreate,
}: {
  protocols: ProtocolDto[]
  onClose: () => void
  onCreate: (req: StartSimulatorRequest) => void
}) {
  const { t } = useI18n()
  const available = protocols.filter((p) => p.simulatorAvailable)
  const [protocol, setProtocol] = useState(available[0]?.id ?? 'mitsubishi')
  const [series, setSeries] = useState<string[]>([])
  const chosen = protocols.find((p) => p.id === protocol) ?? available[0]
  const [seriesName, setSeriesName] = useState(chosen?.series[0] ?? '')
  const [port, setPort] = useState(String(chosen?.defaultPort ?? 5000))
  const [udp, setUdp] = useState(false)
  const [scenario, setScenario] = useState('')
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    let cancelled = false
    api
      .series(protocol)
      .then((rows) => {
        if (cancelled) return
        const names = rows.map((r) => r.name)
        setSeries(names)
        setSeriesName(names[0] ?? '')
        if (rows[0]) setPort(String(rows[0].defaultPort))
      })
      .catch(() => {
        if (!cancelled) setSeries([])
      })
    return () => {
      cancelled = true
    }
  }, [protocol])

  const udpPort = (Number(port) || 0) + 100

  const submit = () => {
    setBusy(true)
    onCreate({
      protocol,
      series: series.length > 0 ? seriesName : null,
      tcp: Number(port) || null,
      udp: udp ? udpPort : null,
      scenario: scenario.trim() === '' ? null : scenario.trim(),
    })
  }

  return (
    <Modal
      title={t('dash.new.title')}
      onClose={onClose}
      footer={
        <>
          <button className="btn btn-ghost" onClick={onClose}>
            {t('common.cancel')}
          </button>
          <button className="btn btn-primary" onClick={submit} disabled={busy}>
            {busy && <span className="spinner" aria-hidden="true" />}
            {t('dash.new.launch')}
          </button>
        </>
      }
    >
      <div className="grid grid-cols-2 gap-3">
        <label className="text-xs text-slate-400">
          {t('common.protocol')}
          <select className="field mt-1 w-full" value={protocol} onChange={(e) => setProtocol(e.target.value)}>
            {available.map((p) => (
              <option key={p.id} value={p.id}>
                {p.displayName}
              </option>
            ))}
          </select>
        </label>
        <label className="text-xs text-slate-400">
          {t('common.series')}
          <select className="field mt-1 w-full" value={seriesName} onChange={(e) => setSeriesName(e.target.value)}>
            {series.length === 0 && <option value="">-</option>}
            {series.map((s) => (
              <option key={s} value={s}>
                {s}
              </option>
            ))}
          </select>
        </label>
        <label className="text-xs text-slate-400">
          {t('common.port')}
          <input className="field mt-1 w-full font-mono" value={port} onChange={(e) => setPort(e.target.value)} />
        </label>
        <div className="flex items-end pb-1">
          <label className="flex items-center gap-1.5 text-xs text-slate-400">
            <input type="checkbox" checked={udp} onChange={(e) => setUdp(e.target.checked)} className="accent-cyan-500" />
            UDP ({udpPort})
          </label>
        </div>
        <label className="col-span-2 text-xs text-slate-400">
          {t('dash.new.scenario')}
          <input
            className="field mt-1 w-full font-mono"
            placeholder="examples/scenario-timer.json"
            value={scenario}
            onChange={(e) => setScenario(e.target.value)}
          />
        </label>
      </div>
      <p className="mt-3 text-[11px] leading-relaxed text-slate-500">
        {t('dash.new.hintBefore')}
        <code className="font-mono text-accent-400">--port --series --scenario</code>
        {t('dash.new.hintAfter')}
      </p>
    </Modal>
  )
}

export default function Dashboard() {
  const {
    sims,
    protocols,
    settings,
    stats,
    statsHistory,
    runningCount,
    connectionCount,
    startRow,
    stopRow,
    startAll,
    stopAll,
    addSimulator,
    removeRow,
  } = useAppState()
  const toast = useToast()
  const { t, intl } = useI18n()

  const [watch, setWatch] = useState<string[]>(loadWatch)
  const [values, setValues] = useState<Record<string, WatchValue>>({})
  const [query, setQuery] = useState('')
  const [newAddr, setNewAddr] = useState('')
  const [autoRefresh, setAutoRefresh] = useState(settings?.autoRefresh ?? true)
  const [intervalMs, setIntervalMs] = useState(String(settings?.refreshIntervalMs ?? 2000))
  const [target, setTarget] = useState('')
  const [showNew, setShowNew] = useState(false)
  const [confirmStopAll, setConfirmStopAll] = useState(false)
  const [scenarioPath, setScenarioPath] = useState('')
  const [snapshotPath, setSnapshotPath] = useState(() => localStorage.getItem(SNAPSHOT_KEY) ?? 'out/snapshot-{timestamp}.json')
  const reading = useRef(false)

  const running = useMemo(() => sims.filter((s) => s.running), [sims])
  const targetId = target !== '' && running.some((s) => (s.serverId ?? '') === target) ? target : (running[0]?.serverId ?? '')

  useEffect(() => {
    try {
      localStorage.setItem(WATCH_KEY, JSON.stringify(watch))
    } catch {
      /* ストレージエラーは無視 */
    }
  }, [watch])

  const readAll = useCallback(async () => {
    if (!targetId || reading.current) return
    reading.current = true
    const stamp = new Date().toLocaleTimeString(intl, { hour12: false })
    const next: Record<string, WatchValue> = {}
    try {
      for (const raw of watch) {
        const parsed = parseAddress(raw)
        if (!parsed) {
          next[raw] = { value: '—', updatedAt: stamp, unset: true }
          continue
        }
        try {
          const snap = await api.readDevice(targetId, parsed.type, parsed.address)
          const unset = snap.bytes.length === 0
          next[raw] = {
            value: unset ? t('dash.toast.unset') : snap.word !== null ? String(snap.word) : snap.bytes.join(' '),
            updatedAt: stamp,
            unset,
          }
        } catch {
          next[raw] = { value: '—', updatedAt: stamp, unset: true }
        }
      }
      setValues((prev) => ({ ...prev, ...next }))
    } finally {
      reading.current = false
    }
  }, [intl, targetId, t, watch])

  useEffect(() => {
    if (!autoRefresh || !targetId) return
    const ms = Math.max(500, Number(intervalMs) || 2000)
    void readAll()
    const id = setInterval(() => void readAll(), ms)
    return () => clearInterval(id)
  }, [autoRefresh, intervalMs, readAll, targetId])

  const shown = useMemo(
    () => watch.filter((w) => query === '' || w.toUpperCase().includes(query.toUpperCase())),
    [query, watch],
  )

  const onToggle = async (row: SimulatorRow) => {
    try {
      if (row.running) {
        await stopRow(row.id)
        toast.push(t('dash.toast.stopped', { name: row.protocol }), 'warn')
      } else {
        await startRow(row.id)
        toast.push(t('dash.toast.started', { name: row.protocol }), 'success')
      }
    } catch (e) {
      toast.push(t(row.running ? 'dash.toast.stopFailed' : 'dash.toast.startFailed', { msg: msg(e) }), 'error')
    }
  }

  const onStartAll = async () => {
    const n = await startAll()
    toast.push(n > 0 ? t('dash.toast.startAll', { n }) : t('dash.toast.startAllNone'), n > 0 ? 'success' : 'info')
  }

  const onStopAll = async () => {
    const n = await stopAll()
    setConfirmStopAll(false)
    toast.push(t('dash.toast.stopAll', { n }), 'warn')
  }

  const onAddDevice = () => {
    const addr = newAddr.trim().toUpperCase()
    if (!addr || !parseAddress(addr)) {
      toast.push(t('dash.toast.deviceRequired'), 'error')
      return
    }
    if (watch.includes(addr)) {
      toast.push(t('dash.toast.deviceExists', { addr }), 'warn')
      return
    }
    setWatch((prev) => [addr, ...prev])
    setNewAddr('')
    toast.push(t('dash.toast.deviceAdded', { addr }), 'success')
  }

  const onSnapshot = async () => {
    if (!targetId) {
      toast.push(t('client.noSim'), 'error')
      return
    }
    try {
      localStorage.setItem(SNAPSHOT_KEY, snapshotPath)
      const res = await api.snapshot(targetId, snapshotPath)
      toast.push(t('dash.toast.snapshotOk', { path: res.path }), 'success')
    } catch (e) {
      toast.push(t('dash.toast.snapshotFailed', { msg: msg(e) }), 'error')
    }
  }

  const onApplyScenario = async () => {
    if (!targetId || scenarioPath.trim() === '') return
    try {
      await api.applyScenario(targetId, scenarioPath.trim())
      toast.push(t('dash.toast.scenarioApplied'), 'success')
      void readAll()
    } catch (e) {
      toast.push(t('dash.toast.scenarioFailed', { msg: msg(e) }), 'error')
    }
  }

  const peak = Math.max(1, ...statsHistory)

  return (
    <div className="space-y-4">
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <Stat
          label={t('dash.stat.system')}
          value={stats.systemOnline ? t('dash.stat.online') : t('dash.stat.idle')}
          tone={stats.systemOnline ? 'ok' : 'warn'}
          sub={stats.systemOnline ? t('dash.stat.systemOk') : t('dash.stat.systemIdle')}
        />
        <Stat label={t('dash.stat.active')} value={`${runningCount} / ${sims.length}`} sub={t('dash.stat.activeSub')} />
        <Stat label={t('dash.stat.connections')} value={connectionCount} tone="accent" sub={t('dash.stat.connectionsSub')} />
        <Stat
          label={t('dash.stat.throughput')}
          value={stats.throughputPerSec.toFixed(1)}
          sub={t('dash.stat.throughputSub', { n: stats.readOperations + stats.writeOperations })}
        />
      </div>

      <div className="grid gap-4 xl:grid-cols-3">
        <Card
          title={t('dash.running')}
          className="xl:col-span-2"
          actions={
            <>
              <button className="btn btn-ghost" onClick={() => setShowNew(true)}>
                {t('dash.btn.new')}
              </button>
              <button className="btn btn-primary" onClick={() => void onStartAll()}>
                {t('dash.btn.startAll')}
              </button>
              <button className="btn btn-danger" onClick={() => setConfirmStopAll(true)} disabled={runningCount === 0}>
                {t('dash.btn.stopAll')}
              </button>
            </>
          }
        >
          <div className="scroll-thin overflow-x-auto">
            <table className="tbl">
              <thead>
                <tr>
                  <th scope="col">{t('dash.col.name')}</th>
                  <th scope="col">{t('dash.col.protocol')}</th>
                  <th scope="col">{t('dash.col.endpoint')}</th>
                  <th scope="col">{t('dash.col.conn')}</th>
                  <th scope="col">{t('dash.col.ops')}</th>
                  <th scope="col">{t('dash.col.uptime')}</th>
                  <th scope="col">{t('dash.col.status')}</th>
                  <th scope="col" className="text-right">
                    {t('common.actions')}
                  </th>
                </tr>
              </thead>
              <tbody>
                {sims.map((s) => (
                  <tr key={s.id}>
                    <td className="font-medium text-slate-200">
                      {s.serverId ?? s.id}
                      {s.orphan && <span className="badge ml-2 bg-warn/15 text-warn">{t('dash.orphan')}</span>}
                    </td>
                    <td>
                      <span className="badge bg-accent-600/20 text-accent-400">
                        {protocols.find((p) => p.id === s.protocol)?.displayName ?? s.protocol}
                      </span>
                    </td>
                    <td className="font-mono text-xs">
                      127.0.0.1:{s.tcp ?? '-'}
                      {s.udp !== null && <span className="text-slate-500"> · UDP {s.udp}</span>}
                    </td>
                    <td className="font-mono">{s.connections}</td>
                    <td className="font-mono text-xs">
                      {s.readOperations} / {s.writeOperations}
                    </td>
                    <td className="font-mono text-xs">{s.running ? formatUptime(s.uptimeSec) : '-'}</td>
                    <td>
                      <StatusDot on={s.running} />
                    </td>
                    <td className="whitespace-nowrap text-right">
                      <button className={`btn ${s.running ? 'btn-danger' : 'btn-primary'}`} onClick={() => void onToggle(s)}>
                        {s.running ? t('common.stop') : t('common.start')}
                      </button>
                      {!s.orphan && (
                        <button className="btn btn-ghost ml-1" onClick={() => removeRow(s.id)} title={t('common.delete')}>
                          ✕
                        </button>
                      )}
                    </td>
                  </tr>
                ))}
                {sims.length === 0 && (
                  <tr>
                    <td colSpan={8} className="py-10 text-center text-slate-500">
                      {t('dash.empty')}
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>
        </Card>

        <Card title={t('dash.available')}>
          <div className="space-y-2">
            {protocols.map((p) => (
              <div
                key={p.id}
                className={`rounded-lg border p-3 ${
                  p.simulatorAvailable ? 'border-line bg-ink-800' : 'border-dashed border-ink-600 opacity-60'
                }`}
              >
                <div className="flex items-center justify-between">
                  <span className="text-sm font-semibold text-slate-200">{p.displayName}</span>
                  <span className="text-[11px] text-slate-500">{p.vendor}</span>
                </div>
                <p className="mt-1 text-[11px] leading-relaxed text-slate-500">{p.description}</p>
                <div className="mt-2 flex flex-wrap gap-1">
                  {p.series.slice(0, 4).map((s) => (
                    <span key={s} className="badge bg-ink-700 text-slate-400">
                      {s}
                    </span>
                  ))}
                  <span className="badge bg-ink-700 text-slate-400">:{p.defaultPort}</span>
                </div>
                <button
                  className="btn btn-ghost mt-3 w-full justify-center"
                  disabled={!p.simulatorAvailable}
                  onClick={() => setShowNew(true)}
                >
                  {p.simulatorAvailable ? t('common.start') : t('settings.planned')}
                </button>
              </div>
            ))}
          </div>
        </Card>
      </div>

      <div className="grid gap-4 xl:grid-cols-3">
        <Card
          title={t('dash.monitor')}
          className="xl:col-span-2"
          actions={
            <>
              <label className="text-xs text-slate-400">
                {t('client.simulator')}
                <select className="field ml-2 w-40" value={targetId} onChange={(e) => setTarget(e.target.value)}>
                  {running.length === 0 && <option value="">-</option>}
                  {running.map((s) => (
                    <option key={s.serverId ?? s.id} value={s.serverId ?? ''}>
                      {s.serverId} ({s.protocol})
                    </option>
                  ))}
                </select>
              </label>
              <label className="flex items-center gap-1.5 text-xs text-slate-400">
                <input
                  type="checkbox"
                  checked={autoRefresh}
                  onChange={(e) => setAutoRefresh(e.target.checked)}
                  className="accent-cyan-500"
                />
                {t('dash.monitor.auto')}
              </label>
              <input
                className="field w-20 font-mono"
                value={intervalMs}
                onChange={(e) => setIntervalMs(e.target.value)}
                aria-label={t('dash.monitor.interval')}
              />
              <button className="btn btn-ghost" onClick={() => void readAll()} disabled={!targetId}>
                {t('dash.monitor.refresh')}
              </button>
            </>
          }
        >
          <div className="mb-3 flex gap-2">
            <input
              className="field w-full"
              placeholder={t('dash.monitor.filterPh')}
              value={query}
              onChange={(e) => setQuery(e.target.value)}
              aria-label={t('dash.monitor.filterAria')}
            />
            <input
              className="field w-32 font-mono"
              placeholder="D200"
              value={newAddr}
              onChange={(e) => setNewAddr(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter') onAddDevice()
              }}
              aria-label={t('dash.monitor.addAria')}
            />
            <button className="btn btn-primary" onClick={onAddDevice}>
              {t('common.add')}
            </button>
          </div>
          {running.length === 0 && <p className="mb-3 text-[11px] text-warn">{t('client.noSim')}</p>}
          <div className="scroll-thin max-h-80 overflow-auto">
            <table className="tbl">
              <thead className="sticky top-0 bg-ink-850">
                <tr>
                  <th scope="col">{t('dash.monitor.col.device')}</th>
                  <th scope="col">{t('dash.monitor.col.value')}</th>
                  <th scope="col">{t('dash.monitor.col.updated')}</th>
                  <th scope="col" className="text-right">
                    {t('common.actions')}
                  </th>
                </tr>
              </thead>
              <tbody>
                {shown.map((addr) => {
                  const v = values[addr]
                  return (
                    <tr key={addr}>
                      <td className="font-mono font-semibold text-accent-400">{addr}</td>
                      <td className={`font-mono ${v?.unset ? 'text-slate-500' : 'text-slate-200'}`}>{v?.value ?? '—'}</td>
                      <td className="font-mono text-xs text-slate-500">{v?.updatedAt ?? '-'}</td>
                      <td className="text-right">
                        <button
                          className="btn btn-ghost"
                          onClick={() => setWatch((prev) => prev.filter((x) => x !== addr))}
                          title={t('common.delete')}
                        >
                          ✕
                        </button>
                      </td>
                    </tr>
                  )
                })}
                {shown.length === 0 && (
                  <tr>
                    <td colSpan={4} className="py-10 text-center text-slate-500">
                      {t('dash.monitor.empty')}
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>
        </Card>

        <Card title={t('dash.scenario')}>
          <label className="block text-xs text-slate-400">
            {t('dash.new.scenario')}
            <input
              className="field mt-1 w-full font-mono"
              placeholder="examples/scenario-timer.json"
              value={scenarioPath}
              onChange={(e) => setScenarioPath(e.target.value)}
            />
          </label>
          <div className="mt-3 flex gap-2">
            <button
              className="btn btn-primary"
              onClick={() => void onApplyScenario()}
              disabled={!targetId || scenarioPath.trim() === ''}
            >
              {t('common.load')}
            </button>
            <button className="btn btn-ghost" onClick={() => void onSnapshot()} disabled={!targetId}>
              {t('common.save')}
            </button>
          </div>
          <div className="mt-3 flex items-center gap-2">
            <input
              className="field w-full font-mono text-xs"
              value={snapshotPath}
              placeholder={t('dash.snapshot.ph')}
              aria-label={t('dash.snapshot.aria')}
              onChange={(e) => setSnapshotPath(e.target.value)}
            />
            <button className="btn btn-ghost" onClick={() => void onSnapshot()} disabled={!targetId}>
              {t('dash.snapshot.btn')}
            </button>
          </div>
        </Card>
      </div>

      <Card title={t('dash.throughput')}>
        {statsHistory.length === 0 ? (
          <p className="py-6 text-center text-sm text-slate-500">{t('common.loading')}</p>
        ) : (
          <div className="flex items-end gap-1" role="img" aria-label={t('dash.throughput')}>
            {statsHistory.map((v, i) => (
              <div
                key={i}
                className="flex-1 rounded-sm bg-accent-600/60 transition hover:bg-accent-500"
                style={{ height: Math.max(2, (v / peak) * 72) }}
                title={`${v.toFixed(1)} ops/s`}
              />
            ))}
          </div>
        )}
      </Card>

      {showNew && (
        <NewSimulatorModal
          protocols={protocols}
          onClose={() => setShowNew(false)}
          onCreate={(req) => {
            void addSimulator(req)
              .then((row) =>
                toast.push(
                  t('dash.toast.simStarted', { name: row.protocol, endpoint: `127.0.0.1:${row.tcp ?? '-'}` }),
                  'success',
                ),
              )
              .catch((e: unknown) => toast.push(t('dash.toast.startFailed', { msg: msg(e) }), 'error'))
            setShowNew(false)
          }}
        />
      )}

      {confirmStopAll && (
        <ConfirmDialog
          title={t('dash.confirm.stopAllTitle')}
          message={t('dash.confirm.stopAllMsg')}
          confirmLabel={t('dash.btn.stopAll')}
          danger
          onCancel={() => setConfirmStopAll(false)}
          onConfirm={() => void onStopAll()}
        />
      )}
    </div>
  )
}
