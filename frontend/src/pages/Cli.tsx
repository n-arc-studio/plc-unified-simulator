import { useMemo, useState } from 'react'
import { Card } from '../components/ui'
import { useToast } from '../toast-context'
import { useI18n } from '../i18n/locale-context'
import type { TKey } from '../i18n/dict'
import { useAppState } from '../app-context'
import { api, ApiError } from '../api/client'

type Cmd = 'read' | 'write' | 'list-devices' | 'status'

const exitCodes: Array<{ code: number; key: TKey; tone: string }> = [
  { code: 0, key: 'cli.exit.0', tone: 'text-ok' },
  { code: 1, key: 'cli.exit.1', tone: 'text-warn' },
  { code: 2, key: 'cli.exit.2', tone: 'text-err' },
]

const restRows: Array<[string, string, TKey]> = [
  ['GET', '/api/simulators', 'cli.rest.list'],
  ['POST', '/api/simulators', 'cli.rest.start'],
  ['DELETE', '/api/simulators/{id}', 'cli.rest.stop'],
  ['GET', '/api/devices/{id}/{type}/{address}', 'cli.rest.read'],
  ['PUT', '/api/devices/{id}/{type}/{address}', 'cli.rest.write'],
  ['GET', '/api/scenarios', 'cli.rest.scenList'],
  ['POST', '/api/scenarios', 'cli.rest.scenApply'],
]

const logLevels = ['Trace', 'Debug', 'Information', 'Warning', 'Error', 'Critical', 'None']

const configJson = `{
  "simulators": [
    { "protocol": "mitsubishi", "series": "QJ71E71_Binary_Station1", "tcp": 5000, "udp": 5100 },
    { "protocol": "omron", "tcp": 9600, "scenario": "examples/scenario-timer.json" }
  ],
  "api": { "enabled": true, "port": 8080 },
  "logging": { "level": "Information" }
}`

export default function Cli() {
  const toast = useToast()
  const { t } = useI18n()
  const { protocols, refresh } = useAppState()

  const [cmd, setCmd] = useState<Cmd>('read')
  const [protocol, setProtocol] = useState('mitsubishi')
  const [series, setSeries] = useState('QJ71E71_Binary_Station1')
  const [address, setAddress] = useState('D100')
  const [value, setValue] = useState('1234')
  const [format, setFormat] = useState('short')
  const [host, setHost] = useState('127.0.0.1')
  const [port, setPort] = useState('5000')
  const [udp, setUdp] = useState(false)
  const [json, setJson] = useState(true)

  const [running, setRunning] = useState(false)
  const [result, setResult] = useState<{ exitCode: number; stdout: string; stderr: string; elapsedMs: number } | null>(null)

  const seriesOptions = useMemo(() => protocols.find((p) => p.id === protocol)?.series ?? [], [protocol, protocols])

  const args = useMemo(() => {
    const a: string[] = ['--protocol', protocol]
    if (protocol === 'mitsubishi' && cmd !== 'status') a.push('--series', series)
    if (cmd === 'read' || cmd === 'write') a.push('--address', address)
    if (cmd === 'write') a.push('--value', value)
    if (cmd === 'read') a.push('--format', format)
    a.push('--host', host, '--port', port)
    if (udp) a.push('--udp')
    if (json) a.push('--json')
    return a
  }, [address, cmd, format, host, json, port, protocol, series, udp, value])

  const commandLine = useMemo(() => ['PLCUnifiedSimulator.Console', cmd, ...args].join(' '), [args, cmd])

  const run = async () => {
    setRunning(true)
    try {
      const res = await api.runCli({ command: cmd, args })
      setResult(res)
      toast.push(t('cli.toast.done', { code: res.exitCode, ms: res.elapsedMs }), res.exitCode === 0 ? 'success' : 'warn')
      if (cmd === 'write' || cmd === 'status') void refresh()
    } catch (e) {
      if (e instanceof ApiError && e.status === 404) {
        toast.push(t('cli.bridgeOff'), 'error')
      } else {
        toast.push(t('dash.toast.startFailed', { msg: e instanceof Error ? e.message : String(e) }), 'error')
      }
      setResult(null)
    } finally {
      setRunning(false)
    }
  }

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(commandLine)
      toast.push(t('cli.toast.copied'), 'info')
    } catch {
      toast.push(t('cli.toast.copied'), 'info')
    }
  }

  return (
    <div className="space-y-4">
      <Card title={t('cli.title')}>
        <p className="mb-3 text-xs text-slate-500">{t('cli.desc')}</p>

        <div className="mb-3 flex flex-wrap gap-1">
          {(['read', 'write', 'list-devices', 'status'] as Cmd[]).map((c) => (
            <button key={c} onClick={() => setCmd(c)} className={`btn ${cmd === c ? 'btn-primary' : 'btn-ghost'}`}>
              {c}
            </button>
          ))}
        </div>

        <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
          <label className="text-xs text-slate-400">
            {t('common.protocol')}
            <select className="field mt-1 w-full" value={protocol} onChange={(e) => setProtocol(e.target.value)}>
              {protocols
                .filter((p) => p.simulatorAvailable)
                .map((p) => (
                  <option key={p.id} value={p.id}>
                    {p.id}
                  </option>
                ))}
            </select>
          </label>

          {protocol === 'mitsubishi' && (
            <label className="text-xs text-slate-400">
              {t('common.series')}
              <select className="field mt-1 w-full" value={series} onChange={(e) => setSeries(e.target.value)}>
                {seriesOptions.map((s) => (
                  <option key={s} value={s}>
                    {s}
                  </option>
                ))}
              </select>
            </label>
          )}

          {(cmd === 'read' || cmd === 'write') && (
            <label className="text-xs text-slate-400">
              {t('common.address')}
              <input className="field mt-1 w-full font-mono" value={address} onChange={(e) => setAddress(e.target.value)} />
            </label>
          )}

          {cmd === 'write' && (
            <label className="text-xs text-slate-400">
              {t('client.writeVal')}
              <input className="field mt-1 w-full font-mono" value={value} onChange={(e) => setValue(e.target.value)} />
            </label>
          )}

          {cmd === 'read' && (
            <label className="text-xs text-slate-400">
              {t('cli.format')}
              <select className="field mt-1 w-full" value={format} onChange={(e) => setFormat(e.target.value)}>
                {['short', 'dec', 'hex', 'bin', 'float'].map((f) => (
                  <option key={f}>{f}</option>
                ))}
              </select>
            </label>
          )}

          <label className="text-xs text-slate-400">
            {t('common.host')}
            <input className="field mt-1 w-full font-mono" value={host} onChange={(e) => setHost(e.target.value)} />
          </label>
          <label className="text-xs text-slate-400">
            {t('common.port')}
            <input className="field mt-1 w-full font-mono" value={port} onChange={(e) => setPort(e.target.value)} />
          </label>

          <div className="flex items-end gap-4 pb-1">
            <label className="flex items-center gap-1.5 text-xs text-slate-400">
              <input type="checkbox" checked={udp} onChange={(e) => setUdp(e.target.checked)} className="accent-cyan-500" />
              UDP
            </label>
            <label className="flex items-center gap-1.5 text-xs text-slate-400">
              <input type="checkbox" checked={json} onChange={(e) => setJson(e.target.checked)} className="accent-cyan-500" />
              --json
            </label>
          </div>
        </div>

        <div className="mt-4 rounded-md border border-line bg-ink-900 p-3">
          <div className="mb-1 text-[11px] uppercase tracking-widest text-slate-500">{t('cli.command')}</div>
          <code className="block break-all font-mono text-xs text-accent-400">{commandLine}</code>
        </div>

        <div className="mt-3 flex items-center gap-2">
          <button className="btn btn-primary" onClick={() => void run()} disabled={running}>
            {running && <span className="spinner" aria-hidden="true" />}
            {t('common.run')}
          </button>
          <button className="btn btn-ghost" onClick={() => void copy()}>
            {t('common.copy')}
          </button>
          {result && (
            <span className={`badge ${result.exitCode === 0 ? 'bg-ok/15 text-ok' : 'bg-warn/15 text-warn'}`}>
              exit {result.exitCode} · {result.elapsedMs} ms
            </span>
          )}
        </div>

        {result ? (
          <div className="mt-3 grid gap-3 lg:grid-cols-2">
            <div>
              <div className="mb-1 text-[11px] uppercase tracking-widest text-slate-500">{t('cli.stdout')}</div>
              <pre className="scroll-thin max-h-72 overflow-auto rounded-md bg-ink-950 p-3 font-mono text-[11px] leading-relaxed text-slate-300">
                {result.stdout.trim() === '' ? t('cli.noOutput') : result.stdout}
              </pre>
            </div>
            <div>
              <div className="mb-1 text-[11px] uppercase tracking-widest text-slate-500">{t('cli.stderr')}</div>
              <pre className="scroll-thin max-h-72 overflow-auto rounded-md bg-ink-950 p-3 font-mono text-[11px] leading-relaxed text-err/90">
                {result.stderr.trim() === '' ? t('cli.noOutput') : result.stderr}
              </pre>
            </div>
          </div>
        ) : (
          <pre className="scroll-thin mt-3 max-h-72 overflow-auto rounded-md bg-ink-950 p-3 font-mono text-[11px] leading-relaxed text-slate-500">
            {t('cli.noOutput')}
          </pre>
        )}
      </Card>

      <div className="grid gap-4 lg:grid-cols-2">
        <Card title={t('cli.exitCodes')}>
          <table className="tbl">
            <thead>
              <tr>
                <th className="w-16">{t('cli.col.code')}</th>
                <th>{t('cli.col.meaning')}</th>
              </tr>
            </thead>
            <tbody>
              {exitCodes.map((e) => (
                <tr key={e.code}>
                  <td className={`font-mono font-bold ${e.tone}`}>{e.code}</td>
                  <td>{t(e.key)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </Card>

        <Card title={t('cli.headless.title')}>
          <p className="mb-2 text-xs text-slate-500">
            <code className="font-mono text-accent-400">PLCUnifiedSimulator.Web --config simulator.json</code>
            {t('cli.headless.descAfter')}
          </p>
          <pre className="scroll-thin max-h-56 overflow-auto rounded-md bg-ink-950 p-3 font-mono text-[11px] leading-relaxed text-slate-300">
            {configJson}
          </pre>
          <div className="mt-3 flex gap-2">
            <button
              className="btn btn-ghost"
              onClick={() => void copy().then(() => navigator.clipboard.writeText(configJson))}
            >
              {t('common.copy')}
            </button>
          </div>
        </Card>
      </div>

      <Card title={t('cli.rest.title', { n: restRows.length, scope: protocol })}>
        <table className="tbl">
          <thead>
            <tr>
              <th className="w-24">{t('cli.rest.col.method')}</th>
              <th>{t('cli.rest.col.path')}</th>
              <th>{t('common.description')}</th>
            </tr>
          </thead>
          <tbody>
            {restRows.map(([m, p, d]) => (
              <tr key={`${m} ${p}`}>
                <td className="font-mono text-xs text-accent-400">{m}</td>
                <td className="font-mono text-xs">{p}</td>
                <td className="text-xs text-slate-500">{t(d)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </Card>

      <Card title={t('cli.logLevel')}>
        <div className="flex flex-wrap gap-1">
          {logLevels.map((l) => (
            <span
              key={l}
              className={`badge ${l === 'Information' ? 'bg-accent-600/20 text-accent-400' : 'bg-ink-700 text-slate-400'}`}
            >
              {l}
            </span>
          ))}
        </div>
      </Card>
    </div>
  )
}
