import type { Clock } from './types'

/**
 * 由伺服器給的讀數倒數 elapsedMs 之後的顯示值。
 * 只用於畫面，是否超時一律由伺服器判定。
 */
export function countDown(clock: Clock, elapsedMs: number, periodMs: number): Clock {
  if (elapsedMs < clock.mainMs) return { ...clock, mainMs: clock.mainMs - elapsedMs }

  const inPeriods = elapsedMs - clock.mainMs
  if (inPeriods < clock.periodLeftMs) {
    return { mainMs: 0, periods: clock.periods, periodLeftMs: clock.periodLeftMs - inPeriods }
  }

  const rest = inPeriods - clock.periodLeftMs
  const periods = clock.periods - 1 - Math.floor(rest / periodMs)
  return periods > 0
    ? { mainMs: 0, periods, periodLeftMs: periodMs - (rest % periodMs) }
    : { mainMs: 0, periods: 0, periodLeftMs: 0 }
}

/** 時間顯示為 分:秒，超過一小時為 時:分:秒。無條件進位，還有時間時不會顯示 0:00。 */
export function formatTime(ms: number): string {
  const total = Math.ceil(ms / 1000)
  const seconds = String(total % 60).padStart(2, '0')
  const minutes = Math.floor(total / 60)
  if (minutes < 60) return `${minutes}:${seconds}`
  return `${Math.floor(minutes / 60)}:${String(minutes % 60).padStart(2, '0')}:${seconds}`
}
