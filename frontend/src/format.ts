/** 秒数を "HH:MM:SS" に整形する。 */
export function formatUptime(sec: number): string {
  if (!Number.isFinite(sec) || sec < 0) return '-'
  const h = Math.floor(sec / 3600)
  const m = Math.floor((sec % 3600) / 60)
  const s = Math.floor(sec % 60)
  return `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}`
}

/** ISO 文字列をロケール依存の時刻表示にする。 */
export function formatTime(iso: string, intl: Intl.LocalesArgument): string {
  const d = new Date(iso)
  if (Number.isNaN(d.getTime())) return iso
  return d.toLocaleTimeString(intl, { hour12: false })
}

/** 数値を 3 桁区切りで表示する。 */
export function formatInt(n: number): string {
  return Math.round(n).toLocaleString('en-US')
}
