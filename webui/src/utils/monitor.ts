const BYTE_UNITS = ['B', 'KB', 'MB', 'GB', 'TB', 'PB']

export function clampPercent(value: number | null | undefined): number {
  if (typeof value !== 'number' || Number.isNaN(value) || value <= 0)
    return 0
  return value >= 100 ? 100 : value
}

export function formatPercent(value: number | null | undefined): string {
  return `${Math.round(clampPercent(value))}`
}

export function formatBytes(value: number | null | undefined): string {
  let number = typeof value === 'number' && Number.isFinite(value) ? Math.max(0, value) : 0
  let unit = 0
  while (number >= 1024 && unit < BYTE_UNITS.length - 1) {
    number /= 1024
    unit++
  }
  if (unit === 0)
    return `${Math.round(number)} ${BYTE_UNITS[unit]}`

  const digits = number >= 100 ? 0 : number >= 10 ? 1 : 2
  return `${number.toFixed(digits)} ${BYTE_UNITS[unit]}`
}

export function formatRate(value: number | null | undefined): string {
  return `${formatBytes(value)}/s`
}

export function formatCount(value: number | null | undefined): string {
  const number = typeof value === 'number' && Number.isFinite(value) ? Math.max(0, value) : 0
  if (number >= 1_000_000_000)
    return `${(number / 1_000_000_000).toFixed(2)}B`
  if (number >= 1_000_000)
    return `${(number / 1_000_000).toFixed(2)}M`
  if (number >= 10_000)
    return `${(number / 1000).toFixed(1)}k`
  return String(Math.round(number))
}

/** 包速率这类没有字节单位的计数，压缩成 105.0k / 1.5M。 */
export function formatRateCount(value: number | null | undefined): string {
  const number = typeof value === 'number' && Number.isFinite(value) ? Math.max(0, value) : 0
  if (number >= 1_000_000)
    return `${(number / 1_000_000).toFixed(1)}M`
  if (number >= 1000)
    return `${(number / 1000).toFixed(1)}k`
  return String(Math.round(number))
}

export function formatUptime(seconds: number | null | undefined): string {
  let total = Math.max(0, Math.floor(seconds ?? 0))
  const days = Math.floor(total / 86_400)
  total %= 86_400
  const hours = Math.floor(total / 3600)
  total %= 3600
  const minutes = Math.floor(total / 60)
  const rest = total % 60

  if (days > 0)
    return `${days} 天 ${hours} 小时`
  if (hours > 0)
    return `${hours} 小时 ${minutes} 分`
  return `${minutes} 分 ${rest} 秒`
}

export function formatSeconds(seconds: number | null | undefined): string {
  if (seconds == null || !Number.isFinite(seconds) || seconds <= 0)
    return '—'
  return formatUptime(seconds)
}

export function formatClock(value: string | null | undefined): string {
  if (!value)
    return '--:--:--'
  const date = new Date(value)
  if (Number.isNaN(date.getTime()))
    return '--:--:--'
  return date.toLocaleTimeString('zh-CN', { hour12: false })
}

export function formatDateTime(value: string | null | undefined): string {
  if (!value)
    return '—'
  const date = new Date(value)
  if (Number.isNaN(date.getTime()))
    return '—'
  return date.toLocaleString('zh-CN', {
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    hour12: false,
  })
}

export function formatGpuName(value: string | null | undefined): string {
  if (!value)
    return 'NVIDIA GPU'
  for (const prefix of ['NVIDIA GeForce ', 'NVIDIA ', 'AMD Radeon ', 'AMD ']) {
    if (value.startsWith(prefix))
      return value.slice(prefix.length)
  }
  return value
}

export function formatGpuMemory(mb: number | null | undefined): string {
  if (mb == null || !Number.isFinite(mb))
    return '—'
  if (mb >= 1024)
    return `${(mb / 1024).toFixed(1)} GB`
  return `${Math.round(mb)} MB`
}

export function formatGpuClock(mhz: number | null | undefined): string {
  if (mhz == null || !Number.isFinite(mhz) || mhz <= 0)
    return '—'
  return `${(mhz / 1000).toFixed(2)} GHz`
}

export function formatLatency(ms: number | null | undefined): string {
  if (ms == null || !Number.isFinite(ms) || ms <= 0)
    return '—'
  return ms >= 10 ? `${ms.toFixed(0)} ms` : `${ms.toFixed(1)} ms`
}

export function usageLevel(percent: number | null | undefined): 'normal' | 'warn' | 'danger' {
  const value = clampPercent(percent)
  if (value >= 90)
    return 'danger'
  if (value >= 70)
    return 'warn'
  return 'normal'
}

export function usageColor(percent: number | null | undefined, base: string): string {
  const value = clampPercent(percent)
  if (value >= 90)
    return 'var(--monitor-danger)'
  if (value >= 70)
    return 'var(--monitor-warn)'
  return base
}
