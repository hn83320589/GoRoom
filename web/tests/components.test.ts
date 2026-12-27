import { mount } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import ClockPanel from '../src/components/ClockPanel.vue'
import GoBoard from '../src/components/GoBoard.vue'
import InviteForm from '../src/components/InviteForm.vue'
import type { InviteOptions, Stone } from '../src/lib/types'
import { side } from './fixtures'

function cells(size: number, stones: Record<number, Stone> = {}): Stone[] {
  return Array.from({ length: size * size }, (_, point) => stones[point] ?? 'empty')
}

describe('GoBoard', () => {
  it.each([9, 13, 19])('%i 路畫出正確的線數與可點選的交叉點', (size) => {
    const board = mount(GoBoard, { props: { size, cells: cells(size), interactive: true } })

    expect(board.findAll('.grid line')).toHaveLength(size * 2)
    expect(board.findAll('[data-hit]')).toHaveLength(size * size)
  })

  it('點選交叉點時送出該點', async () => {
    const board = mount(GoBoard, { props: { size: 9, cells: cells(9), interactive: true } })

    await board.get('[data-hit="40"]').trigger('click')

    expect(board.emitted('pick')).toEqual([[40]])
  })

  it('不可操作時沒有可點選的區域', () => {
    const board = mount(GoBoard, { props: { size: 9, cells: cells(9) } })

    expect(board.findAll('[data-hit]')).toHaveLength(0)
    expect(board.attributes('tabindex')).toBeUndefined()
  })

  it('可用鍵盤移動並選取', async () => {
    const board = mount(GoBoard, { props: { size: 9, cells: cells(9), interactive: true } })

    for (const key of ['ArrowRight', 'ArrowRight', 'ArrowUp', 'Enter']) await board.trigger('keydown', { key })

    // 第一次按方向鍵出現在天元（40），接著右移、上移。
    expect(board.emitted('pick')).toEqual([[32]])
  })

  it('死子以淡化顯示，並標出雙方的地', () => {
    const ownership = `X${'.'.repeat(79)}O`
    const board = mount(GoBoard, {
      props: { size: 9, cells: cells(9, { 0: 'white', 1: 'black' }), deadStones: [0], ownership },
    })

    expect(board.get('[data-point="0"]').classes()).toContain('dead')
    expect(board.get('[data-point="1"]').classes()).not.toContain('dead')
    expect(board.findAll('.territory.black')).toHaveLength(1)
    expect(board.findAll('.territory.white')).toHaveLength(1)
  })
})

describe('ClockPanel', () => {
  const base = {
    color: 'black' as const,
    name: '林文雄',
    side: side(),
    phase: 'playing' as const,
    running: true,
    elapsedMs: 0,
    periodSeconds: 30,
    isMe: true,
  }

  it('輪到的一方才倒數', () => {
    const running = mount(ClockPanel, { props: { ...base, elapsedMs: 10_000 } })
    const waiting = mount(ClockPanel, { props: { ...base, elapsedMs: 10_000, running: false } })

    expect(running.get('.digits').text()).toBe('0:50')
    expect(waiting.get('.digits').text()).toBe('1:00')
  })

  it('進入讀秒後顯示剩餘次數，最後十秒提醒', async () => {
    const clock = mount(ClockPanel, { props: { ...base, elapsedMs: 100_000 } })
    expect(clock.text()).toContain('讀秒，剩 2 次')
    expect(clock.classes()).not.toContain('low')

    await clock.setProps({ elapsedMs: 119_000 })

    expect(clock.get('.digits').text()).toBe('0:01')
    expect(clock.classes()).toContain('low')
  })

  it('顯示斷線與點目確認狀態', async () => {
    const clock = mount(ClockPanel, { props: { ...base, side: side({ connected: false }) } })
    expect(clock.get('.status').text()).toBe('斷線中')

    await clock.setProps({ phase: 'scoring', running: false, side: side({ confirmed: true }) })

    expect(clock.get('.status').text()).toBe('已確認計分')
  })
})

describe('InviteForm', () => {
  const open = () => mount(InviteForm, { props: { opponentName: '陳美惠' } })

  async function submitted(form: ReturnType<typeof open>): Promise<InviteOptions> {
    await form.get('form').trigger('submit')
    return form.emitted<[InviteOptions]>('submit')![0]![0]
  }

  it('預設為 9 路、猜先、10 分鐘加 3 次 30 秒', async () => {
    expect(await submitted(open())).toEqual({
      boardSize: 9,
      handicap: 0,
      color: 'random',
      time: { mainSeconds: 600, periods: 3, periodSeconds: 30 },
    })
  })

  it('只有 19 路可以讓子', async () => {
    const form = open()
    expect(form.find('select[name="handicap"]').exists()).toBe(false)

    await form.get('input[name="board"][value="19"]').trigger('change')

    const options = form.findAll('select[name="handicap"] option').map((option) => option.attributes('value'))
    expect(options).toEqual(['0', '2', '3', '4', '5', '6', '7', '8', '9'])
  })

  it('讓子局不能猜先，自動改為指定顏色', async () => {
    const form = open()
    await form.get('input[name="board"][value="19"]').trigger('change')
    await form.get('select[name="handicap"]').setValue('4')

    expect(form.find('input[name="color"][value="random"]').exists()).toBe(false)
    expect(await submitted(form)).toMatchObject({ boardSize: 19, handicap: 4, color: 'black' })
  })

  it('改回小棋盤時取消讓子', async () => {
    const form = open()
    await form.get('input[name="board"][value="19"]').trigger('change')
    await form.get('select[name="handicap"]').setValue('9')
    await form.get('input[name="board"][value="13"]').trigger('change')

    expect(await submitted(form)).toMatchObject({ boardSize: 13, handicap: 0 })
  })
})
