import type {
  CliCommandsDto,
  CliRunRequestDto,
  CliRunResultDto,
  DeviceInfoDto,
  DeviceSnapshotDto,
  DeviceWriteBody,
  LogEntryDto,
  ProtocolDto,
  RuntimeStatsDto,
  SeriesDto,
  SimulatorDto,
  SnapshotResultDto,
  StartSimulatorRequest,
  UiSettingsDto,
} from './types'

/** API 到達不能などのエラー。UI 側でメッセージ表示に使う。 */
export class ApiError extends Error {
  readonly status: number

  constructor(message: string, status = 0) {
    super(message)
    this.name = 'ApiError'
    this.status = status
  }
}

/** 開発時は Vite プロキシ経由（相対 /api）、本番は同一オリジンの /api。 */
export const DEFAULT_API_BASE = '/api'

/**
 * /api 配下の REST クライアント。
 * 戻り値の型はすべて `./types` の DTO に固定し、ページ側で再変換しない。
 */
export class ApiClient {
  private readonly base: string

  constructor(base: string = DEFAULT_API_BASE) {
    this.base = base.replace(/\/+$/, '')
  }

  /** 相対 URL を解決する。 */
  url(path: string): string {
    return `${this.base}${path.startsWith('/') ? path : `/${path}`}`
  }

  private async request<T>(path: string, init?: RequestInit): Promise<T> {
    let res: Response
    try {
      res = await fetch(this.url(path), {
        ...init,
        headers: { Accept: 'application/json', ...(init?.body ? { 'Content-Type': 'application/json' } : {}) },
      })
    } catch (e) {
      throw new ApiError(e instanceof Error ? e.message : String(e))
    }

    if (!res.ok) {
      throw new ApiError(await this.readErrorMessage(res), res.status)
    }

    if (res.status === 204) return undefined as T
    return (await res.json()) as T
  }

  private async readErrorMessage(res: Response): Promise<string> {
    try {
      const text = await res.text()
      if (!text) return `${res.status} ${res.statusText}`
      try {
        const parsed = JSON.parse(text) as { error?: string }
        return parsed.error ?? text
      } catch {
        return text
      }
    } catch {
      return `${res.status} ${res.statusText}`
    }
  }

  // --- カタログ ---------------------------------------------------------

  /** 対応プロトコル一覧 */
  protocols(): Promise<ProtocolDto[]> {
    return this.request<ProtocolDto[]>('/catalog/protocols')
  }

  /** プロトコルのシリーズ一覧（三菱のみ複数、他は 1 件） */
  series(protocol: string): Promise<SeriesDto[]> {
    return this.request<SeriesDto[]>(`/catalog/series?protocol=${encodeURIComponent(protocol)}`)
  }

  /** プロトコル（+ シリーズ）が扱うデバイス種別一覧 */
  devices(protocol: string, series?: string): Promise<DeviceInfoDto[]> {
    const q = new URLSearchParams({ protocol })
    if (series) q.set('series', series)
    return this.request<DeviceInfoDto[]>(`/catalog/devices?${q.toString()}`)
  }

  // --- シミュレータ -----------------------------------------------------

  listSimulators(): Promise<SimulatorDto[]> {
    return this.request<SimulatorDto[]>('/simulators')
  }

  startSimulator(body: StartSimulatorRequest): Promise<SimulatorDto> {
    return this.request<SimulatorDto>('/simulators', { method: 'POST', body: JSON.stringify(body) })
  }

  stopSimulator(id: string): Promise<void> {
    return this.request<void>(`/simulators/${encodeURIComponent(id)}`, { method: 'DELETE' })
  }

  // --- デバイス値 -------------------------------------------------------

  readDevice(id: string, type: string, address: number, size = 1): Promise<DeviceSnapshotDto> {
    return this.request<DeviceSnapshotDto>(
      `/devices/${encodeURIComponent(id)}/${encodeURIComponent(type)}/${address}?size=${size}`,
    )
  }

  writeDevice(id: string, type: string, address: number, body: DeviceWriteBody, size = 1): Promise<DeviceSnapshotDto> {
    return this.request<DeviceSnapshotDto>(
      `/devices/${encodeURIComponent(id)}/${encodeURIComponent(type)}/${address}?size=${size}`,
      { method: 'PUT', body: JSON.stringify(body) },
    )
  }

  // --- シナリオ / スナップショット --------------------------------------

  applyScenario(simulatorId: string, path: string): Promise<{ simulatorId: string; path: string }> {
    return this.request('/scenarios', { method: 'POST', body: JSON.stringify({ simulatorId, path }) })
  }

  snapshot(simulatorId: string, path: string): Promise<SnapshotResultDto> {
    return this.request<SnapshotResultDto>(`/simulators/${encodeURIComponent(simulatorId)}/snapshot`, {
      method: 'POST',
      body: JSON.stringify({ path }),
    })
  }

  // --- 統計 / ログ ------------------------------------------------------

  stats(): Promise<RuntimeStatsDto> {
    return this.request<RuntimeStatsDto>('/stats')
  }

  logs(query: { level?: string; source?: string; text?: string; after?: number; take?: number } = {}): Promise<LogEntryDto[]> {
    const q = new URLSearchParams()
    if (query.level) q.set('level', query.level)
    if (query.source) q.set('source', query.source)
    if (query.text) q.set('text', query.text)
    if (query.after !== undefined) q.set('after', String(query.after))
    if (query.take !== undefined) q.set('take', String(query.take))
    const s = q.toString()
    return this.request<LogEntryDto[]>(`/logs${s ? `?${s}` : ''}`)
  }

  clearLogs(): Promise<{ cleared: number }> {
    return this.request<{ cleared: number }>('/logs', { method: 'DELETE' })
  }

  // --- 設定 -------------------------------------------------------------

  getSettings(): Promise<UiSettingsDto> {
    return this.request<UiSettingsDto>('/settings')
  }

  saveSettings(body: UiSettingsDto): Promise<UiSettingsDto> {
    return this.request<UiSettingsDto>('/settings', { method: 'PUT', body: JSON.stringify(body) })
  }

  resetSettings(): Promise<UiSettingsDto> {
    return this.request<UiSettingsDto>('/settings/reset', { method: 'POST' })
  }

  // --- CLI ブリッジ -----------------------------------------------------

  cliCommands(): Promise<CliCommandsDto> {
    return this.request<CliCommandsDto>('/cli/commands')
  }

  runCli(body: CliRunRequestDto): Promise<CliRunResultDto> {
    return this.request<CliRunResultDto>('/cli', { method: 'POST', body: JSON.stringify(body) })
  }
}

/** デフォルトのシングルトン。 */
export const api = new ApiClient()
