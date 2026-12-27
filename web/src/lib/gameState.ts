import type { GameEvent, GameSnapshot } from './types'

export type ApplyOutcome = 'applied' | 'ignored' | 'gap'

/**
 * 把伺服器事件套用到目前狀態。
 * 版本已包含在快照內的事件略過；版本不連續代表漏了事件，呼叫端必須重新取得快照。
 */
export function applyEvent(game: GameSnapshot, event: GameEvent): ApplyOutcome {
  if (event.gameId !== game.info.id || event.revision <= game.revision) return 'ignored'
  if (event.revision !== game.revision + 1) return 'gap'

  const kept = event.move ? event.moveCount - 1 : event.moveCount
  game.moves = event.move ? [...game.moves.slice(0, kept), event.move] : game.moves.slice(0, kept)
  game.state = event.state
  game.revision = event.revision
  return 'applied'
}
