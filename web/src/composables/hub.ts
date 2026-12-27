import { HttpTransportType, HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr'
import { ref } from 'vue'
import type { CommandResult } from '../lib/types'

export type HubStatus = 'offline' | 'connecting' | 'connected' | 'reconnecting'

const PROBE_TIMEOUT_MS = 3000

/** 重連間隔：前三次為 0、1、2 秒，之後每 3 秒，不放棄。 */
export function retryDelay(previousRetries: number): number {
  return Math.min(previousRetries * 1000, 3000)
}

/** 全站共用的一條即時連線。 */
class Hub {
  readonly status = ref<HubStatus>('offline')

  private connection: HubConnection | null = null
  private readonly handlers: [string, (...args: never[]) => void][] = []
  private readonly connectedListeners = new Set<() => void>()
  private waiting: (() => void)[] = []

  /** 註冊伺服器訊息；回傳取消註冊的函式。 */
  on<T>(event: string, handler: (message: T) => void): () => void {
    // 不可把處理函式的回傳值交給 SignalR，否則會被當成要回覆伺服器的結果。
    const receive = (message: T): void => {
      handler(message)
    }
    const entry: [string, (...args: never[]) => void] = [event, receive as (...args: never[]) => void]
    this.handlers.push(entry)
    this.connection?.on(event, receive)
    return () => {
      this.handlers.splice(this.handlers.indexOf(entry), 1)
      this.connection?.off(event, receive)
    }
  }

  /** 每次連上（包含重新連線）時執行，用來重新取得完整狀態。 */
  onConnected(listener: () => void): () => void {
    this.connectedListeners.add(listener)
    if (this.status.value === 'connected') listener()
    return () => this.connectedListeners.delete(listener)
  }

  start(): void {
    if (this.connection) return
    const connection = new HubConnectionBuilder()
      .withUrl('/hubs/go', { transport: HttpTransportType.WebSockets, skipNegotiation: true })
      .withAutomaticReconnect({ nextRetryDelayInMilliseconds: (retry) => retryDelay(retry.previousRetryCount) })
      .withServerTimeout(15_000)
      .withKeepAliveInterval(5_000)
      .configureLogging(LogLevel.Warning)
      .build()
    for (const [event, handler] of this.handlers) connection.on(event, handler)
    connection.onreconnecting(() => (this.status.value = 'reconnecting'))
    connection.onreconnected(() => this.announce())
    connection.onclose(() => {
      // 自動重連不會放棄，因此會到這裡只有主動停止，或回到前景時發現連線已失效。
      if (this.connection === connection) void this.connect(connection)
    })
    this.connection = connection
    void this.connect(connection)
    document.addEventListener('visibilitychange', this.probe)
  }

  async stop(): Promise<void> {
    const connection = this.connection
    this.connection = null
    this.status.value = 'offline'
    document.removeEventListener('visibilitychange', this.probe)
    await connection?.stop()
  }

  invoke<T>(method: string, ...args: unknown[]): Promise<T> {
    if (!this.connection) return Promise.reject(new Error('尚未連線'))
    return this.connection.invoke<T>(method, ...args)
  }

  /**
   * 送出對局操作。連線中斷時等到重新連上，再以相同的請求編號重送，
   * 伺服器會辨認重複的請求，因此不會執行兩次。
   */
  async command(method: string, gameId: string, ...args: unknown[]): Promise<CommandResult> {
    const requestId = crypto.randomUUID?.() ?? fallbackUuid()
    while (true) {
      await this.whenConnected()
      try {
        return await this.invoke<CommandResult>(method, gameId, requestId, ...args)
      } catch (error) {
        if (this.connection?.state === HubConnectionState.Connected) throw error
      }
    }
  }

  private whenConnected(): Promise<void> {
    if (this.connection?.state === HubConnectionState.Connected) return Promise.resolve()
    return new Promise((resolve) => this.waiting.push(resolve))
  }

  private async connect(connection: HubConnection): Promise<void> {
    this.status.value = 'connecting'
    for (let attempt = 0; this.connection === connection; attempt++) {
      try {
        await connection.start()
        this.announce()
        return
      } catch {
        await new Promise((resolve) => setTimeout(resolve, retryDelay(attempt + 1)))
      }
    }
  }

  private announce(): void {
    this.status.value = 'connected'
    for (const listener of this.connectedListeners) listener()
    const waiting = this.waiting
    this.waiting = []
    for (const resolve of waiting) resolve()
  }

  /**
   * 手機切到其他 App 時，系統會凍結網頁，回來後連線可能已失效但尚未察覺。
   * 回到前景時主動試探，沒有回應就立刻重連，不必等心跳逾時。
   */
  private readonly probe = async (): Promise<void> => {
    const connection = this.connection
    if (document.visibilityState !== 'visible' || connection?.state !== HubConnectionState.Connected) return
    const timeout = new Promise<never>((_, reject) => setTimeout(() => reject(new Error('timeout')), PROBE_TIMEOUT_MS))
    try {
      await Promise.race([connection.invoke('GetSession'), timeout])
    } catch {
      await connection.stop()
    }
  }
}

/** randomUUID 只在 HTTPS 與 localhost 提供，以區網網址測試手機時需要替代作法。 */
function fallbackUuid(): string {
  const bytes = crypto.getRandomValues(new Uint8Array(16))
  bytes[6] = (bytes[6]! & 0x0f) | 0x40
  bytes[8] = (bytes[8]! & 0x3f) | 0x80
  const hex = Array.from(bytes, (byte) => byte.toString(16).padStart(2, '0')).join('')
  return hex.replace(/^(.{8})(.{4})(.{4})(.{4})(.{12})$/, '$1-$2-$3-$4-$5')
}

export const hub = new Hub()
