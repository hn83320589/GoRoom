import { describe, expect, it } from 'vitest'
import { countDown, formatTime } from '../src/lib/clock'

// 與伺服器棋鐘測試相同的例子：基本 60 秒，讀秒 3 次、每次 30 秒。
const full = { mainMs: 60_000, periods: 3, periodLeftMs: 30_000 }

describe('countDown', () => {
  it.each([
    [59_999, { mainMs: 1, periods: 3, periodLeftMs: 30_000 }],
    [60_000, { mainMs: 0, periods: 3, periodLeftMs: 30_000 }],
    [89_999, { mainMs: 0, periods: 3, periodLeftMs: 1 }],
    [90_000, { mainMs: 0, periods: 2, periodLeftMs: 30_000 }],
    [119_000, { mainMs: 0, periods: 2, periodLeftMs: 1_000 }],
    [149_999, { mainMs: 0, periods: 1, periodLeftMs: 1 }],
    [150_000, { mainMs: 0, periods: 0, periodLeftMs: 0 }],
    [999_000, { mainMs: 0, periods: 0, periodLeftMs: 0 }],
  ])('經過 %i 毫秒', (elapsed, expected) => {
    expect(countDown(full, elapsed, 30_000)).toEqual(expected)
  })

  it('從讀秒用掉一部分的讀數繼續倒數', () => {
    const reading = { mainMs: 0, periods: 2, periodLeftMs: 5_000 }

    expect(countDown(reading, 6_000, 30_000)).toEqual({ mainMs: 0, periods: 1, periodLeftMs: 29_000 })
  })
})

describe('formatTime', () => {
  it.each([
    [600_000, '10:00'],
    [59_000, '0:59'],
    [1, '0:01'],
    [0, '0:00'],
    [3_600_000, '1:00:00'],
    [5_405_000, '1:30:05'],
  ])('%i 毫秒顯示為 %s', (ms, text) => {
    expect(formatTime(ms)).toBe(text)
  })
})
