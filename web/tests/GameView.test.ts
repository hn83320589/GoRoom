import { flushPromises, mount, RouterLinkStub } from '@vue/test-utils'
import { computed, ref } from 'vue'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import type { GameSnapshot } from '../src/lib/types'
import { gameState, move, side, snapshot } from './fixtures'

const game = ref<GameSnapshot | null>(null)
const actions = {
  play: vi.fn(async () => true),
  pass: vi.fn(async () => true),
  resign: vi.fn(async () => true),
  requestUndo: vi.fn(async () => true),
  respondUndo: vi.fn(async () => true),
  markDead: vi.fn(async () => true),
  confirmScore: vi.fn(async () => true),
  resume: vi.fn(async () => true),
}

vi.mock('../src/composables/useGame', () => ({
  useGame: () => ({
    game,
    error: ref(null),
    sending: ref(false),
    receivedAt: ref(performance.now()),
    myTurn: computed(() => game.value!.state.phase === 'playing' && game.value!.state.toPlay === game.value!.you),
    ...actions,
  }),
}))

const { default: GameView } = await import('../src/views/GameView.vue')

function open(value: GameSnapshot, confirmMove = false) {
  localStorage.setItem('goroom.confirmMove', confirmMove ? '1' : '0')
  game.value = value
  return mount(GameView, { props: { id: 'game-1' }, global: { stubs: { RouterLink: RouterLinkStub } } })
}

type View = ReturnType<typeof open>
const buttons = (view: View) => view.findAll('button').map((button) => button.text())
const click = (view: View, text: string) => view.findAll('button').find((button) => button.text().includes(text))!.trigger('click')

describe('GameView', () => {
  beforeEach(() => vi.clearAllMocks())

  it('未開啟確認時，點一下就落子', async () => {
    const view = open(snapshot())

    await view.get('[data-hit="40"]').trigger('click')

    expect(actions.play).toHaveBeenCalledWith(40)
  })

  it('開啟確認時先預覽，可微調，確認後才送出', async () => {
    const view = open(snapshot(), true)

    await view.get('[data-hit="40"]').trigger('click')
    expect(actions.play).not.toHaveBeenCalled()
    await view.get('[aria-label="左移"]').trigger('click')
    await click(view, '確認落子 D5')

    expect(actions.play).toHaveBeenCalledWith(39)
  })

  it('輪到對手時不能點選棋盤', () => {
    const view = open(snapshot({ state: gameState({ toPlay: 'white' }) }))

    expect(view.find('[data-hit]').exists()).toBe(false)
    expect(view.get('h1').text()).toBe('等對手下')
  })

  it('觀戰者沒有任何操作按鈕', () => {
    const view = open(snapshot({ you: 'empty', moves: [move(1, 40)], state: gameState({ toPlay: 'white' }) }))

    expect(buttons(view)).toEqual([])
    expect(view.find('[data-hit]').exists()).toBe(false)
    expect(view.text()).toContain('觀戰中')
  })

  it('只有被申請的一方看到悔棋回應按鈕', () => {
    expect(buttons(open(snapshot({ pendingUndoBy: 'white' })))).toContain('同意悔棋')
    expect(buttons(open(snapshot({ pendingUndoBy: 'black' })))).not.toContain('同意悔棋')
  })

  it('認輸前要再確認一次', async () => {
    const view = open(snapshot())

    await click(view, '認輸')
    expect(actions.resign).not.toHaveBeenCalled()
    await view.get('dialog .danger').trigger('click')
    await flushPromises()

    expect(actions.resign).toHaveBeenCalledTimes(1)
  })

  it('點目時點棋子標記死子，點空點沒有作用', async () => {
    const view = open(snapshot({ moves: [move(1, 40)], state: gameState({ phase: 'scoring' }) }))

    await view.get('[data-hit="0"]').trigger('click')
    expect(actions.markDead).not.toHaveBeenCalled()
    await view.get('[data-hit="40"]').trigger('click')

    expect(actions.markDead).toHaveBeenCalledWith(40, true)
    expect(actions.play).not.toHaveBeenCalled()
  })

  it('點已標記的死子會改回活子', async () => {
    const view = open(snapshot({ moves: [move(1, 40)], state: gameState({ phase: 'scoring', deadStones: [40] }) }))

    await view.get('[data-hit="40"]').trigger('click')

    expect(actions.markDead).toHaveBeenCalledWith(40, false)
  })

  it('對手斷線時提示判負規則', () => {
    const view = open(snapshot({ state: gameState({ white: side({ connected: false }) }) }))

    expect(view.text()).toContain('連續斷線滿 3 分鐘判負')
  })

  it('終局後顯示結果，不能再操作', () => {
    const result = { winner: 'white' as const, reason: 'timeout' as const, margin: null, blackArea: null, whiteArea: null }
    const view = open(snapshot({ state: gameState({ phase: 'finished', result }) }))

    expect(view.get('h1').text()).toBe('白超時勝')
    expect(view.find('[data-hit]').exists()).toBe(false)
    expect(buttons(view)).toEqual([])
  })
})
