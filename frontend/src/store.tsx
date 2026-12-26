import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { AppCtx, type AppState, type SimProfile, type SimulatorRow } from './app-context'
import { ApiClient, ApiError, DEFAULT_API_BASE } from './api/client'
import { LiveConnection } from './api/live'
import type { LogEntryDto, RuntimeStatsDto, SimulatorDto, StartSimulatorRequest, UiSettingsDto } from './api/types'

const PROFILES_KEY = 'pls.profiles'
const HISTORY_LEN = 40

const defaultProfiles: SimProfile[] = [
  {
    id: 'p-mitsubishi',
    protocol: 'mitsubishi',
    series: 'QJ71E71_Binary_Station1',
    tcp: 5000,
    udp: null,
    scenario: null,
    serverId: null,
  },
  { id: 'p-omron', protocol: 'omron', series: null, tcp: 9600, udp: 9600, scenario: null, serverId: null },
]

function loadProfiles(): SimProfile[] {
  try {
    const raw = localStorage.getItem(PROFILES_KEY)
    if (!raw) return defaultProfiles
    const parsed = JSON.parse(raw) as SimProfile[]
    return Array.isArray(parsed) && parsed.length > 0 ? parsed : defaultProfiles
  } catch {
    return defaultProfiles
  }
}

function saveProfiles(profiles: SimProfile[]): void {
  try {
    localStorage.setItem(PROFILES_KEY, JSON.stringify(profiles))
  } catch {
    // ストレージエラー（プライベートモード等）は無視
  }
}

const emptyStats: RuntimeStatsDto = {
  systemOnline: false,
  runningCount: 0,
  totalCount: 0,
  connections: 0,
  readOperations: 0,
  writeOperations: 0,
  throughputPerSec: 0,
  sampledAt: new Date(0).toISOString(),
}

/**
 * アプリ全体の状態。REST で初期化し、SignalR でリアルタイム更新する (#33)。
 */
export function AppStateProvider({ children }: { children: ReactNode }) {
  const [ready, setReady] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [liveConnected, setLiveConnected] = useState(false)

  const [protocols, setProtocols] = useState<AppState['protocols']>([])
  const [settings, setSettings] = useState<AppState['settings']>(null)
  const [profiles, setProfiles] = useState<SimProfile[]>(loadProfiles)
  const [serverSims, setServerSims] = useState<SimulatorDto[]>([])
  const [stats, setStats] = useState<RuntimeStatsDto>(emptyStats)
  const [statsHistory, setStatsHistory] = useState<number[]>([])
  const [logs, setLogs] = useState<LogEntryDto[]>([])

  const apiRef = useRef(new ApiClient(DEFAULT_API_BASE))
  const profilesRef = useRef(profiles)

  useEffect(() => {
    profilesRef.current = profiles
  }, [profiles])

  const pushStats = useCallback((s: RuntimeStatsDto) => {
    setStats(s)
    setStatsHistory((prev) => [...prev, s.throughputPerSec].slice(-HISTORY_LEN))
  }, [])

  const mergeLogs = useCallback((incoming: LogEntryDto[]) => {
    setLogs((prev) => {
      const byId = new Map(prev.map((l) => [l.id, l]))
      for (const l of incoming) byId.set(l.id, l)
      return Array.from(byId.values())
        .sort((a, b) => a.id - b.id)
        .slice(-5000)
    })
  }, [])

  /** サーバー側 ID をプロファイルへ反映する。 */
  const attachServerId = useCallback((profileId: string, serverId: string | null) => {
    setProfiles((prev) => {
      const next = prev.map((p) => (p.id === profileId ? { ...p, serverId } : p))
      saveProfiles(next)
      return next
    })
  }, [])

  // --- 初期ロード -------------------------------------------------------
  useEffect(() => {
    let cancelled = false
    const a = apiRef.current

    async function init() {
      try {
        const [protos, sims, st, logList, cfg] = await Promise.all([
          a.protocols(),
          a.listSimulators(),
          a.stats(),
          a.logs({ take: 500 }),
          a.getSettings().catch(() => null),
        ])
        if (cancelled) return
        setProtocols(protos)
        setServerSims(sims)
        setStats(st)
        setLogs(logList)
        setSettings(cfg)
        setError(null)
      } catch (e) {
        if (cancelled) return
        setError(e instanceof ApiError ? e.message : String(e))
      } finally {
        if (!cancelled) setReady(true)
      }
    }

    void init()
    return () => {
      cancelled = true
    }
  }, [])

  // --- SignalR ----------------------------------------------------------
  useEffect(() => {
    const live = new LiveConnection('/hubs/live', {
      onLog: (entry) => mergeLogs([entry]),
      onStats: pushStats,
      onSimulators: (s) => setServerSims(s),
      onStatus: (c) => setLiveConnected(c),
    })
    void live.start()
    return () => {
      void live.stop()
    }
  }, [mergeLogs, pushStats])

  // --- 行の組み立て ------------------------------------------------------
  const sims = useMemo<SimulatorRow[]>(() => {
    const byServerId = new Map(serverSims.map((s) => [s.id, s]))
    const claimed = new Set<string>()

    const rows: SimulatorRow[] = profiles.map((p) => {
      const live = p.serverId ? byServerId.get(p.serverId) : undefined
      if (live) claimed.add(live.id)
      return {
        ...p,
        running: Boolean(live?.running),
        connections: live?.connections ?? 0,
        uptimeSec: live?.uptimeSec ?? 0,
        readOperations: live?.readOperations ?? 0,
        writeOperations: live?.writeOperations ?? 0,
        orphan: false,
      }
    })

    // 他クライアントや CLI が起動したインスタンスも逃さない
    for (const s of serverSims) {
      if (claimed.has(s.id)) continue
      rows.push({
        id: s.id,
        protocol: s.protocol,
        series: s.series,
        tcp: s.tcp,
        udp: s.udp,
        scenario: null,
        serverId: s.id,
        running: s.running,
        connections: s.connections,
        uptimeSec: s.uptimeSec,
        readOperations: s.readOperations,
        writeOperations: s.writeOperations,
        orphan: true,
      })
    }

    return rows
  }, [profiles, serverSims])

  // --- アクション --------------------------------------------------------
  const startRow = useCallback(
    async (id: string) => {
      const row = profilesRef.current.find((p) => p.id === id)
      if (!row) throw new ApiError(`プロファイルが見つかりません: ${id}`)
      const created = await apiRef.current.startSimulator({
        protocol: row.protocol,
        series: row.series,
        tcp: row.tcp,
        udp: row.udp,
        scenario: row.scenario,
      })
      attachServerId(id, created.id)
      setServerSims((prev) => [...prev.filter((s) => s.id !== created.id), created])
      setError(null)
    },
    [attachServerId],
  )

  const stopRow = useCallback(
    async (id: string) => {
      const row = profilesRef.current.find((p) => p.id === id)
      const serverId = row?.serverId ?? id
      await apiRef.current.stopSimulator(serverId)
      if (row) attachServerId(id, null)
      setServerSims((prev) => prev.filter((s) => s.id !== serverId))
      setError(null)
    },
    [attachServerId],
  )

  const startAll = useCallback(async () => {
    let n = 0
    for (const p of profilesRef.current.filter((x) => !x.serverId)) {
      try {
        await startRow(p.id)
        n++
      } catch (e) {
        setError(e instanceof ApiError ? e.message : String(e))
      }
    }
    return n
  }, [startRow])

  const stopAll = useCallback(async () => {
    let n = 0
    for (const p of profilesRef.current.filter((x) => x.serverId)) {
      try {
        await stopRow(p.id)
        n++
      } catch (e) {
        setError(e instanceof ApiError ? e.message : String(e))
      }
    }
    return n
  }, [stopRow])

  const addSimulator = useCallback(async (req: StartSimulatorRequest) => {
    const created = await apiRef.current.startSimulator(req)
    const profile: SimProfile = {
      id: `p-${Date.now().toString(36)}`,
      protocol: req.protocol,
      series: req.series ?? null,
      tcp: req.tcp ?? null,
      udp: req.udp ?? null,
      scenario: req.scenario ?? null,
      serverId: created.id,
    }
    setProfiles((prev) => {
      const next = [...prev, profile]
      saveProfiles(next)
      return next
    })
    setServerSims((prev) => [...prev.filter((s) => s.id !== created.id), created])
    setError(null)
    return {
      ...profile,
      running: created.running,
      connections: created.connections,
      uptimeSec: created.uptimeSec,
      readOperations: created.readOperations,
      writeOperations: created.writeOperations,
      orphan: false,
    }
  }, [])

  const removeRow = useCallback((id: string) => {
    setProfiles((prev) => {
      const next = prev.filter((p) => p.id !== id)
      saveProfiles(next)
      return next
    })
  }, [])

  const refreshLogs = useCallback(async () => {
    try {
      setLogs(await apiRef.current.logs({ take: 1000 }))
      setError(null)
    } catch (e) {
      setError(e instanceof ApiError ? e.message : String(e))
    }
  }, [])

  const clearLogs = useCallback(async () => {
    const res = await apiRef.current.clearLogs()
    setLogs([])
    return res.cleared
  }, [])

  const saveSettings = useCallback(async (next: UiSettingsDto) => {
    setSettings(await apiRef.current.saveSettings(next))
    setError(null)
  }, [])

  const resetSettings = useCallback(async () => {
    const next = await apiRef.current.resetSettings()
    setSettings(next)
    setError(null)
    return next
  }, [])

  const refresh = useCallback(async () => {
    try {
      const [list, st] = await Promise.all([apiRef.current.listSimulators(), apiRef.current.stats()])
      setServerSims(list)
      setStats(st)
      setError(null)
    } catch (e) {
      setError(e instanceof ApiError ? e.message : String(e))
    }
  }, [])

  const value = useMemo<AppState>(
    () => ({
      ready,
      error,
      liveConnected,
      protocols,
      settings,
      sims,
      stats,
      statsHistory,
      logs,
      runningCount: sims.filter((s) => s.running).length,
      connectionCount: sims.reduce((a, s) => a + (s.running ? s.connections : 0), 0),
      startRow,
      stopRow,
      startAll,
      stopAll,
      addSimulator,
      removeRow,
      refreshLogs,
      clearLogs,
      saveSettings,
      resetSettings,
      refresh,
    }),
    [
      ready,
      error,
      liveConnected,
      protocols,
      settings,
      sims,
      stats,
      statsHistory,
      logs,
      startRow,
      stopRow,
      startAll,
      stopAll,
      addSimulator,
      removeRow,
      refreshLogs,
      clearLogs,
      saveSettings,
      resetSettings,
      refresh,
    ],
  )

  return <AppCtx.Provider value={value}>{children}</AppCtx.Provider>
}
