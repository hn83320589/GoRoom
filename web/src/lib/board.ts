import type { Color, GameInfo, Move, Stone } from './types'

export interface Position {
  cells: Stone[]
  lastPoint: number | null
  captures: Record<Color, number>
}

export function opponent(color: Color): Color {
  return color === 'black' ? 'white' : 'black'
}

/**
 * 重建前 count 手之後的盤面。只套用伺服器回報的提子，
 * 規則只在伺服器實作一份，前端不重新判定。
 */
export function positionAt(
  info: Pick<GameInfo, 'boardSize' | 'handicapStones'>,
  moves: readonly Move[],
  count = moves.length,
): Position {
  const cells = new Array<Stone>(info.boardSize ** 2).fill('empty')
  for (const point of info.handicapStones) cells[point] = 'black'

  const captures: Record<Color, number> = { black: 0, white: 0 }
  let lastPoint: number | null = null
  for (const move of moves.slice(0, count)) {
    if (move.point !== null) cells[move.point] = move.color
    for (const point of move.captured) cells[point] = 'empty'
    captures[move.color] += move.captured.length
    lastPoint = move.point
  }
  return { cells, lastPoint, captures }
}

const COLUMNS = 'ABCDEFGHJKLMNOPQRSTUVWXYZ'

export function columnLabel(x: number): string {
  return COLUMNS[x] ?? ''
}

/** 棋盤座標，例如 D4。依慣例略過字母 I，列數由下往上。 */
export function pointLabel(point: number, size: number): string {
  return `${columnLabel(point % size)}${size - Math.floor(point / size)}`
}

/** 往指定方向移動一格，碰到邊緣時停在原處。 */
export function shiftPoint(point: number, size: number, dx: number, dy: number): number {
  const x = Math.min(size - 1, Math.max(0, (point % size) + dx))
  const y = Math.min(size - 1, Math.max(0, Math.floor(point / size) + dy))
  return y * size + x
}

export function starPoints(size: number): number[] {
  const edge = size >= 13 ? 3 : 2
  const middle = (size - 1) / 2
  const lines = size === 19 ? [edge, middle, size - 1 - edge] : [edge, size - 1 - edge]
  const points = lines.flatMap((y) => lines.map((x) => y * size + x))
  const center = middle * size + middle
  return points.includes(center) ? points : [...points, center]
}
