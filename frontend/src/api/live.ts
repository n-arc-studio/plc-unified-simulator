import { HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr'
import type { LogEntryDto, RuntimeStatsDto, SimulatorDto } from './types'

/** サーバーからの配信チャンネル。LiveHub.cs の定数と対応させる。 */
export const LiveMethods = {
  log: 'log',
  stats: 'stats',
  simulators: 'simulators',
} as const

export interface LiveHandlers {
  onLog?: (entry: LogEntryDto) => void
  onStats?: (stats: RuntimeStatsDto) => void
  onSimulators?: (sims: SimulatorDto[]) => void
  onStatus?: (connected: boolean) => void
}

/**
 * SignalR 接続のライフサイクル管理。自動再接続し、接続状態を UI に通知する。
 */
export class LiveConnection {
  private readonly url: string
  private readonly handlers: LiveHandlers
  private connection: HubConnection | null = null

  constructor(url: string, handlers: LiveHandlers) {
    this.url = url
    this.handlers = handlers
  }

  get connected(): boolean {
    return this.connection?.state === HubConnectionState.Connected
  }

  /** 接続を開始する。失敗しても自動再接続を続ける。 */
  async start(): Promise<void> {
    if (this.connection) return

    this.connection = new HubConnectionBuilder()
      .withUrl(this.url, { skipNegotiation: false })
      .withAutomaticReconnect([0, 1000, 2000, 5000, 10000, 30000])
      .configureLogging(LogLevel.Warning)
      .build()

    this.connection.on(LiveMethods.log, (e: LogEntryDto) => this.handlers.onLog?.(e))
    this.connection.on(LiveMethods.stats, (s: RuntimeStatsDto) => this.handlers.onStats?.(s))
    this.connection.on(LiveMethods.simulators, (s: SimulatorDto[]) => this.handlers.onSimulators?.(s))

    this.connection.onreconnecting(() => this.handlers.onStatus?.(false))
    this.connection.onreconnected(() => this.handlers.onStatus?.(true))
    this.connection.onclose(() => this.handlers.onStatus?.(false))

    await this.tryStart()
  }

  /** 接続失敗を無視して再接続を試みる（バックエンド起動待ち）。 */
  private async tryStart(): Promise<void> {
    const conn = this.connection
    if (!conn) return
    try {
      await conn.start()
      this.handlers.onStatus?.(true)
    } catch {
      this.handlers.onStatus?.(false)
      // サーバー起動待ちの間、一定間隔で再試行する
      window.setTimeout(() => {
        if (this.connection === conn && conn.state === HubConnectionState.Disconnected) {
          void this.tryStart()
        }
      }, 3000)
    }
  }

  /** 接続を破棄する。 */
  async stop(): Promise<void> {
    const conn = this.connection
    this.connection = null
    if (conn) {
      try {
        await conn.stop()
      } catch {
        // 破棄時の失敗は無視
      }
    }
  }
}
