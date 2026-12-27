import { describe, expect, it } from 'vitest'
import { describeLead, describeResult, describeRules, describeTime } from '../src/lib/format'
import type { Result } from '../src/lib/types'

function result(overrides: Partial<Result>): Result {
  return { winner: 'black', reason: 'score', margin: null, blackArea: null, whiteArea: null, ...overrides }
}

describe('顯示文字', () => {
  it.each([
    [result({ winner: 'white', reason: 'score', margin: 2.5 }), '白勝 2.5 目'],
    [result({ reason: 'resignation' }), '黑中盤勝'],
    [result({ reason: 'timeout' }), '黑超時勝'],
    [result({ winner: 'white', reason: 'disconnect' }), '白勝，對方斷線'],
    [result({ winner: 'empty', reason: 'void' }), '無勝負'],
  ])('對局結果 %#', (value, text) => {
    expect(describeResult(value)).toBe(text)
  })

  it('時限不足一分鐘時以秒顯示', () => {
    expect(describeTime({ mainSeconds: 600, periods: 3, periodSeconds: 30 })).toBe('10 分鐘，之後 3 次 30 秒')
    expect(describeTime({ mainSeconds: 90, periods: 1, periodSeconds: 10 })).toBe('90 秒，之後 1 次 10 秒')
  })

  it('讓子局列出讓子數', () => {
    expect(describeRules({ boardSize: 9, handicap: 0, komi: 7.5 })).toBe('9 路，貼 7.5 目')
    expect(describeRules({ boardSize: 19, handicap: 4, komi: 0.5 })).toBe('19 路，讓 4 子，貼 0.5 目')
  })

  it('領先目數永遠為正值', () => {
    expect(describeLead(14.5)).toBe('黑領先 14.5 目')
    expect(describeLead(-2.5)).toBe('白領先 2.5 目')
  })
})
