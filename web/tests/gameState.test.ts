import { describe, expect, it } from 'vitest'
import { applyEvent } from '../src/lib/gameState'
import { gameState, move, moveEvent, snapshot } from './fixtures'

describe('applyEvent', () => {
  it('套用下一個版本的落子', () => {
    const game = snapshot()

    expect(applyEvent(game, moveEvent(1, move(1, 40)))).toBe('applied')

    expect(game.revision).toBe(1)
    expect(game.moves.map((played) => played.point)).toEqual([40])
    expect(game.state.toPlay).toBe('white')
  })

  it('同一事件送達兩次只套用一次', () => {
    const game = snapshot()
    const event = moveEvent(1, move(1, 40))
    applyEvent(game, event)

    expect(applyEvent(game, event)).toBe('ignored')
    expect(game.moves).toHaveLength(1)
  })

  it('版本不連續時不套用，並要求重新取得快照', () => {
    const game = snapshot()

    expect(applyEvent(game, moveEvent(2, move(2, 41)))).toBe('gap')

    expect(game.revision).toBe(0)
    expect(game.moves).toHaveLength(0)
  })

  it('悔棋後移除撤回的棋步', () => {
    const game = snapshot({ revision: 3, moves: [move(1, 40), move(2, 41), move(3, 42)] })

    const outcome = applyEvent(game, { gameId: 'game-1', revision: 4, moveCount: 1, move: null, state: gameState() })

    expect(outcome).toBe('applied')
    expect(game.moves.map((played) => played.number)).toEqual([1])
  })

  it('沒有棋步的狀態變化保留全部棋譜', () => {
    const game = snapshot({ revision: 2, moves: [move(1, null), move(2, null)] })

    applyEvent(game, {
      gameId: 'game-1',
      revision: 3,
      moveCount: 2,
      move: null,
      state: gameState({ phase: 'scoring', deadStones: [5] }),
    })

    expect(game.moves).toHaveLength(2)
    expect(game.state.deadStones).toEqual([5])
  })

  it('忽略其他對局的事件', () => {
    const game = snapshot()

    expect(applyEvent(game, { ...moveEvent(1, move(1, 40)), gameId: 'other' })).toBe('ignored')
  })
})
