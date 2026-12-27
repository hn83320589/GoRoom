import { describe, expect, it } from 'vitest'
import { pointLabel, positionAt, shiftPoint, starPoints } from '../src/lib/board'
import { move } from './fixtures'

const info = { boardSize: 9, handicapStones: [] }

describe('positionAt', () => {
  it('依序放上棋子並記錄最後一手', () => {
    const { cells, lastPoint } = positionAt(info, [move(1, 40), move(2, 41)])

    expect(cells[40]).toBe('black')
    expect(cells[41]).toBe('white')
    expect(cells.filter((cell) => cell !== 'empty')).toHaveLength(2)
    expect(lastPoint).toBe(41)
  })

  it('移除伺服器回報的提子並累計提子數', () => {
    const moves = [move(1, 1), move(2, 0), move(3, 9, [0])]

    const { cells, captures } = positionAt(info, moves)

    expect(cells[0]).toBe('empty')
    expect(captures).toEqual({ black: 1, white: 0 })
  })

  it('只重播到指定手數', () => {
    const moves = [move(1, 1), move(2, 0), move(3, 9, [0])]

    const { cells, captures, lastPoint } = positionAt(info, moves, 2)

    expect(cells[0]).toBe('white')
    expect(cells[9]).toBe('empty')
    expect(captures.black).toBe(0)
    expect(lastPoint).toBe(0)
  })

  it('讓子在第一手之前就在盤上', () => {
    const { cells, lastPoint } = positionAt({ boardSize: 19, handicapStones: [60, 300] }, [])

    expect(cells[60]).toBe('black')
    expect(cells[300]).toBe('black')
    expect(lastPoint).toBeNull()
  })

  it('虛手不改變盤面，也沒有最後一手的位置', () => {
    const { cells, lastPoint } = positionAt(info, [move(1, 40), move(2, null)])

    expect(cells.filter((cell) => cell !== 'empty')).toEqual(['black'])
    expect(lastPoint).toBeNull()
  })
})

describe('棋盤座標', () => {
  it.each([
    [0, 9, 'A9'],
    [80, 9, 'J1'],
    [8 + 18 * 19, 19, 'J1'],
    [3 + 15 * 19, 19, 'D4'],
    [360, 19, 'T1'],
  ])('第 %i 點（%i 路）為 %s，略過字母 I', (point, size, label) => {
    expect(pointLabel(point, size)).toBe(label)
  })

  it('微調碰到邊緣時停在原處', () => {
    expect(shiftPoint(0, 9, -1, 0)).toBe(0)
    expect(shiftPoint(0, 9, 0, -1)).toBe(0)
    expect(shiftPoint(8, 9, 1, 0)).toBe(8)
    expect(shiftPoint(80, 9, 0, 1)).toBe(80)
    expect(shiftPoint(40, 9, 1, -1)).toBe(32)
  })

  it.each([
    [9, 5],
    [13, 5],
    [19, 9],
  ])('%i 路有 %i 個星位，且包含天元', (size, count) => {
    const points = starPoints(size)

    expect(new Set(points).size).toBe(count)
    expect(points).toContain((size * size - 1) / 2)
  })
})
