// 與 src/GoRoom.Contracts 對應的訊息型別。

export type Stone = 'empty' | 'black' | 'white'
export type Color = Exclude<Stone, 'empty'>
export type Phase = 'playing' | 'scoring' | 'finished'
export type EndReason = 'score' | 'resignation' | 'timeout' | 'disconnect' | 'void'
export type ColorChoice = 'random' | 'black' | 'white'

export interface Player {
  id: number
  name: string
}

export interface TimeSettings {
  mainSeconds: number
  periods: number
  periodSeconds: number
}

/** 一手棋；point 為 y * 路數 + x，null 代表虛手。 */
export interface Move {
  number: number
  color: Color
  point: number | null
  captured: number[]
}

export interface Clock {
  mainMs: number
  periods: number
  periodLeftMs: number
}

export interface Side {
  clock: Clock
  captures: number
  connected: boolean
  confirmed: boolean
}

export interface Result {
  winner: Stone
  reason: EndReason
  margin: number | null
  blackArea: number | null
  whiteArea: number | null
}

/** ownership 每點一個字元：X 黑、O 白、. 不計。 */
export interface Score {
  black: number
  white: number
  blackLead: number
  ownership: string
}

export interface GameInfo {
  id: string
  black: Player
  white: Player
  boardSize: number
  handicap: number
  komi: number
  time: TimeSettings
  handicapStones: number[]
}

export interface GameState {
  phase: Phase
  toPlay: Color
  turnId: number
  marksVersion: number
  black: Side
  white: Side
  deadStones: number[]
  score: Score | null
  result: Result | null
}

export interface GameSnapshot {
  info: GameInfo
  revision: number
  moves: Move[]
  state: GameState
  you: Stone
  pendingUndoBy: Stone
}

export interface GameEvent {
  gameId: string
  revision: number
  moveCount: number
  move: Move | null
  state: GameState
}

export interface UndoNotice {
  gameId: string
  pendingUndoBy: Stone
  declined: boolean
}

export interface CommandResult {
  ok: boolean
  code: string | null
  message: string | null
}

export interface JoinResult {
  result: CommandResult
  snapshot: GameSnapshot | null
}

export interface InviteOptions {
  boardSize: number
  handicap: number
  time: TimeSettings
  color: ColorChoice
}

export interface Invite {
  id: string
  from: Player
  to: Player
  options: InviteOptions
  expiresInMs: number
}

export interface InviteClosed {
  inviteId: string
  from: Player
  to: Player
  reason: 'accepted' | 'declined' | 'expired' | 'cancelled'
}

export interface LobbyMember {
  id: number
  name: string
  online: boolean
  gameId: string | null
}

export interface Lobby {
  members: LobbyMember[]
  games: GameInfo[]
}

export interface Session {
  me: Player
  activeGameId: string | null
  invites: Invite[]
}

export interface GameSummary {
  info: GameInfo
  result: Result
  moveCount: number
  startedAt: string
  endedAt: string
}

export interface GameSummaryPage {
  total: number
  items: GameSummary[]
}

export interface GameRecord {
  summary: GameSummary
  moves: Move[]
  score: Score | null
  deadStones: number[]
}
