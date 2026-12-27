import { beforeEach, describe, expect, it, vi } from 'vitest'

const fake = vi.hoisted(() => {
  const connection = {
    state: 'Disconnected',
    handlers: new Map<string, (message: unknown) => unknown>(),
    reconnected: () => {},
    reconnecting: () => {},
    invoke: vi.fn(),
    start: vi.fn(),
    stop: vi.fn(),
    on(event: string, handler: (message: unknown) => unknown) {
      this.handlers.set(event, handler)
    },
    off(event: string) {
      this.handlers.delete(event)
    },
    onreconnecting(handler: () => void) {
      this.reconnecting = handler
    },
    onreconnected(handler: () => void) {
      this.reconnected = handler
    },
    onclose() {},
  }
  return connection
})

vi.mock('@microsoft/signalr', () => {
  class HubConnectionBuilder {
    withUrl = () => this
    withAutomaticReconnect = () => this
    withServerTimeout = () => this
    withKeepAliveInterval = () => this
    configureLogging = () => this
    build = () => fake
  }
  return {
    HubConnectionBuilder,
    HubConnectionState: { Connected: 'Connected', Reconnecting: 'Reconnecting' },
    HttpTransportType: { WebSockets: 1 },
    LogLevel: { Warning: 3 },
  }
})

const { hub, retryDelay } = await import('../src/composables/hub')

function drop(): void {
  fake.state = 'Reconnecting'
  fake.reconnecting()
}

function restore(): void {
  fake.state = 'Connected'
  fake.reconnected()
}

describe('hub', () => {
  beforeEach(async () => {
    await hub.stop()
    fake.handlers.clear()
    fake.invoke.mockReset()
    fake.start.mockReset().mockImplementation(async () => {
      fake.state = 'Connected'
    })
    hub.start()
    await vi.waitFor(() => expect(hub.status.value).toBe('connected'))
  })

  it('重連間隔最長 3 秒，且永遠不放棄', () => {
    expect([0, 1, 2, 3, 100].map(retryDelay)).toEqual([0, 1000, 2000, 3000, 3000])
  })

  it('送出途中斷線時，重連後以相同的請求編號重送', async () => {
    fake.invoke
      .mockImplementationOnce(async () => {
        drop()
        throw new Error('連線中斷')
      })
      .mockResolvedValueOnce({ ok: true, code: null, message: null })

    const pending = hub.command('Play', 'game-1', 3, 40)
    await vi.waitFor(() => expect(hub.status.value).toBe('reconnecting'))
    expect(fake.invoke).toHaveBeenCalledTimes(1)
    restore()

    expect((await pending).ok).toBe(true)
    const [first, second] = fake.invoke.mock.calls
    expect(second).toEqual(first)
    expect(first).toEqual(['Play', 'game-1', expect.stringMatching(/^[0-9a-f-]{36}$/), 3, 40])
  })

  it('不同操作使用不同的請求編號', async () => {
    fake.invoke.mockResolvedValue({ ok: true, code: null, message: null })

    await hub.command('Pass', 'game-1', 1)
    await hub.command('Pass', 'game-1', 2)

    expect(fake.invoke.mock.calls[0]![2]).not.toBe(fake.invoke.mock.calls[1]![2])
  })

  it('瀏覽器沒有 randomUUID 時（非 HTTPS 網址）仍產生有效的請求編號', async () => {
    vi.stubGlobal('crypto', { getRandomValues: crypto.getRandomValues.bind(crypto) })
    fake.invoke.mockResolvedValue({ ok: true, code: null, message: null })

    await hub.command('Pass', 'game-1', 1).finally(() => vi.unstubAllGlobals())

    expect(fake.invoke.mock.calls[0]![2]).toMatch(/^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/)
  })

  it('仍在線時的伺服器錯誤直接回報，不重送', async () => {
    fake.invoke.mockRejectedValue(new Error('伺服器錯誤'))

    await expect(hub.command('Pass', 'game-1', 1)).rejects.toThrow('伺服器錯誤')
    expect(fake.invoke).toHaveBeenCalledTimes(1)
  })

  it('每次重新連上都通知訂閱者', () => {
    const listener = vi.fn()
    const unsubscribe = hub.onConnected(listener)
    expect(listener).toHaveBeenCalledTimes(1)

    drop()
    restore()
    expect(listener).toHaveBeenCalledTimes(2)

    unsubscribe()
    drop()
    restore()
    expect(listener).toHaveBeenCalledTimes(2)
  })

  it('不把處理函式的回傳值交給 SignalR', () => {
    hub.on<string>('Ping', () => 'value')

    expect(fake.handlers.get('Ping')!('x')).toBeUndefined()
  })
})
