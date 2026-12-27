import { effectScope, type EffectScope } from 'vue'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { GameSnapshot, JoinResult } from '../src/lib/types'
import { gameState, move, moveEvent, snapshot } from './fixtures'

const fake = vi.hoisted(() => ({
  handlers: new Map<string, (message: unknown) => void>(),
  connected: new Set<() => void>(),
  invoke: vi.fn(),
  command: vi.fn(),
}))

vi.mock('../src/composables/hub', () => ({
  hub: {
    on(event: string, handler: (message: unknown) => void) {
      fake.handlers.set(event, handler)
      return () => fake.handlers.delete(event)
    },
    onConnected(listener: () => void) {
      fake.connected.add(listener)
      return () => fake.connected.delete(listener)
    },
    invoke: fake.invoke,
    command: fake.command,
  },
}))

const { useGame } = await import('../src/composables/useGame')
const { session } = await import('../src/composables/session')

const ok = { ok: true, code: null, message: null }
const joined = (value: GameSnapshot): JoinResult => ({ result: ok, snapshot: value })

function answerJoin(...snapshots: GameSnapshot[]): void {
  const queue = [...snapshots]
  fake.invoke.mockImplementation(async (method: string) => {
    if (method === 'JoinGame') return joined(structuredClone(queue.length > 1 ? queue.shift()! : queue[0]!))
    return { me: { id: 1, name: '林文雄' }, activeGameId: null, invites: [] }
  })
}

const joinCount = () => fake.invoke.mock.calls.filter(([method]) => method === 'JoinGame').length
const connect = () => fake.connected.forEach((listener) => listener())
const receive = (event: string, message: unknown) => fake.handlers.get(event)!(message)

describe('useGame', () => {
  let scope: EffectScope
  let current: ReturnType<typeof useGame>

  async function open(...snapshots: GameSnapshot[]): Promise<void> {
    answerJoin(...snapshots)
    connect()
    await vi.waitFor(() => expect(current.game.value).not.toBeNull())
  }

  beforeEach(() => {
    fake.invoke.mockReset()
    fake.command.mockReset().mockResolvedValue(ok)
    scope = effectScope()
    current = scope.run(() => useGame('game-1'))!
  })

  afterEach(() => scope.stop())

  it('連上後取得快照，之後逐手套用', async () => {
    await open(snapshot())

    receive('GameChanged', moveEvent(1, move(1, 40)))

    expect(current.game.value!.moves).toHaveLength(1)
    expect(current.myTurn.value).toBe(false)
    expect(joinCount()).toBe(1)
  })

  it('漏掉事件時重新取得完整狀態', async () => {
    const latest = snapshot({ revision: 2, moves: [move(1, 40), move(2, 41)] })
    await open(snapshot(), latest)

    receive('GameChanged', moveEvent(2, move(2, 41)))

    await vi.waitFor(() => expect(current.game.value!.moves).toHaveLength(2))
    expect(joinCount()).toBe(2)
  })

  it('重新連線後取得斷線期間的棋步', async () => {
    await open(snapshot(), snapshot({ revision: 1, moves: [move(1, 40)] }))

    connect()

    await vi.waitFor(() => expect(current.game.value!.revision).toBe(1))
  })

  it.each([
    ['落子', 'GameChanged', moveEvent(1, move(1, 40)), snapshot({ revision: 1, moves: [move(1, 40)] })],
    [
      '悔棋申請',
      'UndoChanged',
      { gameId: 'game-1', pendingUndoBy: 'white', declined: false },
      snapshot({ pendingUndoBy: 'white' }),
    ],
  ])('取得快照途中收到%s時，再確認一次', async (_, event, message, latest) => {
    let release: (value: JoinResult) => void = () => {}
    await open(snapshot())
    fake.invoke.mockReset()
    fake.invoke
      .mockImplementationOnce(() => new Promise<JoinResult>((resolve) => (release = resolve)))
      .mockResolvedValue(joined(latest))
    for (const listener of [...fake.connected].slice(-1)) listener()

    receive(event, message)
    release(joined(snapshot()))

    await vi.waitFor(() => expect(joinCount()).toBe(2))
    await vi.waitFor(() => {
      expect(current.game.value!.revision).toBe(latest.revision)
      expect(current.game.value!.pendingUndoBy).toBe(latest.pendingUndoBy)
    })
  })

  it('落子帶上目前的回合編號，避免送出過期的操作', async () => {
    await open(snapshot({ state: gameState({ turnId: 7 }) }))

    await current.play(40)

    expect(fake.command).toHaveBeenCalledWith('Play', 'game-1', 7, 40)
  })

  it('前一個操作尚未完成時不重複送出', async () => {
    await open(snapshot())
    let finish: (value: typeof ok) => void = () => {}
    fake.command.mockImplementation(() => new Promise((resolve) => (finish = resolve)))

    const first = current.play(40)
    expect(await current.play(40)).toBe(false)
    finish(ok)

    expect(await first).toBe(true)
    expect(fake.command).toHaveBeenCalledTimes(1)
  })

  it('伺服器拒絕時顯示原因', async () => {
    await open(snapshot())
    fake.command.mockResolvedValue({ ok: false, code: 'Suicide', message: '這是禁入點' })

    expect(await current.play(40)).toBe(false)
    expect(session.state.notice).toBe('這是禁入點')
  })

  it('離開畫面時取消訂閱', async () => {
    await open(snapshot())

    scope.stop()

    expect(fake.invoke).toHaveBeenLastCalledWith('LeaveGame', 'game-1')
    expect(fake.handlers.has('GameChanged')).toBe(false)
  })
})
