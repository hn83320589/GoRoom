import type { GameEvent, GameSnapshot, GameState, Move, Side } from '../src/lib/types'

export function side(overrides: Partial<Side> = {}): Side {
  return {
    clock: { mainMs: 60_000, periods: 3, periodLeftMs: 30_000 },
    captures: 0,
    connected: true,
    confirmed: false,
    ...overrides,
  }
}

export function gameState(overrides: Partial<GameState> = {}): GameState {
  return {
    phase: 'playing',
    toPlay: 'black',
    turnId: 0,
    marksVersion: 0,
    black: side(),
    white: side(),
    deadStones: [],
    score: null,
    result: null,
    ...overrides,
  }
}

export function move(number: number, point: number | null, captured: number[] = []): Move {
  return { number, color: number % 2 === 1 ? 'black' : 'white', point, captured }
}

export function snapshot(overrides: Partial<GameSnapshot> = {}): GameSnapshot {
  return {
    info: {
      id: 'game-1',
      black: { id: 1, name: '林文雄' },
      white: { id: 2, name: '陳美惠' },
      boardSize: 9,
      handicap: 0,
      komi: 7.5,
      time: { mainSeconds: 60, periods: 3, periodSeconds: 30 },
      handicapStones: [],
    },
    revision: 0,
    moves: [],
    state: gameState(),
    you: 'black',
    pendingUndoBy: 'empty',
    ...overrides,
  }
}

export function moveEvent(revision: number, played: Move, state: Partial<GameState> = {}): GameEvent {
  return {
    gameId: 'game-1',
    revision,
    moveCount: played.number,
    move: played,
    state: gameState({ toPlay: played.color === 'black' ? 'white' : 'black', turnId: revision, ...state }),
  }
}
