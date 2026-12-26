/**
 * 「D100」「M0」「W1A」のようなデバイス指定を、API が扱う
 * (デバイス種別, 数値アドレス) に分解する。
 */
export interface ParsedAddress {
  type: string
  address: number
}

/** 16 進表記を使うデバイス（三菱 X/Y/W/B/SB/SW、オムロン IO/W 等）。 */
const HEX_TYPES = new Set(['X', 'Y', 'W', 'B', 'SB', 'SW', 'Z', 'ZR', 'IO', 'WR', 'LR', 'HR', 'A', 'C', 'CS', 'CC'])

/**
 * デバイス指定を解析する。
 * @param raw 例 "D100" / "M0" / "X1F"
 * @returns 解析結果。不正なら null
 */
export function parseAddress(raw: string): ParsedAddress | null {
  const m = /^\s*([A-Za-z_]+)\s*([0-9]+)\s*$/.exec(raw.trim())
  if (!m) return null

  const type = m[1].toUpperCase()
  const digits = m[2]

  // X/Y/W 系は 16 進で入力されることが多いが、API は 10 進アドレスを要求する。
  // 先頭 0 を除いた 10 進として解釈し、16 進指定は "0x" 表記で受け付ける。
  if (digits.startsWith('0x') || digits.startsWith('0X')) {
    const v = Number.parseInt(digits.slice(2), 16)
    return Number.isFinite(v) ? { type, address: v } : null
  }

  const address = Number.parseInt(digits, 10)
  if (!Number.isFinite(address) || address < 0) return null
  return { type, address }
}

/**
 * (種別, アドレス) を "D100" 様の表示文字列へ戻す。
 */
export function formatAddress(type: string, address: number, hex = false): string {
  return `${type}${hex ? address.toString(16).toUpperCase() : address}`
}

/** その種別が 16 進表示に向くかどうか。 */
export function isHexType(type: string): boolean {
  return HEX_TYPES.has(type.toUpperCase())
}
