/**
 * バックエンド（PLCUnifiedSimulator.Web / Hosting）が返す DTO の型定義。
 * src/PLCUnifiedSimulator.Hosting/Models.cs・DeviceCatalog.cs・InMemoryLogSink.cs・
 * AppSettingsStore.cs・CliApiEndpoints.cs と 1:1 で対応させる。
 */

export type ProtocolId = 'mitsubishi' | 'omron' | 'keyence' | 'modbus' | 'opcua'

/** GET /api/catalog/protocols */
export interface ProtocolDto {
  id: string
  displayName: string
  vendor: string
  description: string
  defaultPort: number
  simulatorAvailable: boolean
  transports: string[]
  series: string[]
}

/** GET /api/catalog/devices の 1 件 */
export interface DeviceInfoDto {
  type: string
  code: number
  name: string
  isWord: boolean
}

/** GET /api/catalog/series */
export interface SeriesDto {
  protocol: string
  name: string
  description: string
  defaultPort: number
  isBinary: boolean
  devices: DeviceInfoDto[]
}

/** POST /api/simulators の要求本文（SimulatorConfig） */
export interface StartSimulatorRequest {
  protocol: string
  series?: string | null
  tcp?: number | null
  udp?: number | null
  scenario?: string | null
}

/** 起動中シミュレータ（RunningSimulatorInfo） */
export interface SimulatorDto {
  id: string
  protocol: string
  series: string | null
  tcp: number | null
  udp: number | null
  running: boolean
  uptimeSec: number
  connections: number
  readOperations: number
  writeOperations: number
}

/** GET /api/stats */
export interface RuntimeStatsDto {
  systemOnline: boolean
  runningCount: number
  totalCount: number
  connections: number
  readOperations: number
  writeOperations: number
  throughputPerSec: number
  sampledAt: string
}

/** GET /api/logs の 1 件（LogEntryDto） */
export interface LogEntryDto {
  id: number
  timestamp: string
  level: 'Trace' | 'Debug' | 'Information' | 'Warning' | 'Error' | 'Critical'
  source: string
  message: string
  exception: string | null
}

/** GET/PUT /api/settings（UiSettings） */
export interface UiSettingsDto {
  autoRefresh: boolean
  refreshIntervalMs: number
  logBufferLimit: number
  restoreOnStartup: boolean
  restApiBaseUrl: string
  hubUrl: string
  logLevel: string
  enabledProtocols: string[]
}

/** GET /api/devices/{id}/{type}/{address} */
export interface DeviceSnapshotDto {
  id: string
  type: string
  address: number
  size: number
  bytes: number[]
  word: number | null
  bit: boolean | null
}

/** PUT /api/devices/{id}/{type}/{address} の要求本文 */
export interface DeviceWriteBody {
  word?: number
  bit?: boolean
  bytes?: number[]
}

/** POST /api/cli の要求本文 */
export interface CliRunRequestDto {
  command: string
  args: string[]
}

/** POST /api/cli の結果 */
export interface CliRunResultDto {
  command: string
  exitCode: number
  stdout: string
  stderr: string
  elapsedMs: number
}

/** POST /api/simulators/{id}/snapshot の結果 */
export interface SnapshotResultDto {
  simulatorId: string
  path: string
}

/** GET /api/cli/commands */
export type CliCommandsDto = string[]
