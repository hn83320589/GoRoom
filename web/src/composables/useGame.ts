import { computed, onScopeDispose, reactive, ref } from 'vue'
import { applyEvent } from '../lib/gameState'
import type { GameEvent, GameSnapshot, JoinResult, UndoNotice } from '../lib/types'
import { hub } from './hub'
import { session } from './session'

/** 訂閱一盤對局，並在重新連線或漏掉事件時重新取得完整狀態。 */
export function useGame(gameId: string) {
  const game = ref<GameSnapshot | null>(null)
  const error = ref<string | null>(null)
  const sending = ref(false)

  /** 收到目前時間讀數的時刻，用來在本機倒數。 */
  const receivedAt = ref(performance.now())
  let joining = false
  let joinAgain = false

  async function join(): Promise<void> {
    if (joining) {
      joinAgain = true
      return
    }
    joining = true
    try {
      do {
        joinAgain = false
        const joined = await hub.invoke<JoinResult>('JoinGame', gameId)
        if (joined.snapshot) {
          game.value = reactive(joined.snapshot)
          receivedAt.value = performance.now()
          noteEnded()
        } else {
          error.value = joined.result.message
        }
      } while (joinAgain)
    } catch {
      // 連線中斷；重新連上時 onConnected 會再次執行。
    } finally {
      joining = false
    }
  }

  function noteEnded(): void {
    if (game.value?.state.phase === 'finished') session.gameEnded(gameId)
  }

  function onEvent(event: GameEvent): void {
    if (event.gameId !== gameId) return
    if (joining || !game.value) {
      // 快照可能早於這個事件，取得後再確認一次。
      joinAgain = true
      return
    }
    switch (applyEvent(game.value, event)) {
      case 'applied':
        receivedAt.value = performance.now()
        noteEnded()
        break
      case 'gap':
        void join()
        break
    }
  }

  function onUndo(notice: UndoNotice): void {
    if (notice.gameId !== gameId) return
    // 與對局事件相同：途中的快照可能早於這個通知。
    if (joining) joinAgain = true
    if (!game.value) return
    game.value.pendingUndoBy = notice.pendingUndoBy
    if (notice.declined) session.notify('悔棋申請未獲同意')
  }

  const unsubscribe = [
    hub.on<GameEvent>('GameChanged', onEvent),
    hub.on<UndoNotice>('UndoChanged', onUndo),
    hub.onConnected(() => void join()),
  ]
  onScopeDispose(() => {
    for (const stop of unsubscribe) stop()
    hub.invoke('LeaveGame', gameId).catch(() => {
      // 連線已中斷時，伺服器會自行移除訂閱。
    })
  })

  async function send(method: string, ...args: unknown[]): Promise<boolean> {
    if (sending.value) return false
    sending.value = true
    try {
      return session.report(await hub.command(method, gameId, ...args))
    } catch {
      session.notify('操作失敗，請再試一次')
      return false
    } finally {
      sending.value = false
    }
  }

  return {
    game,
    error,
    sending,
    receivedAt,
    myTurn: computed(() => {
      const current = game.value
      return !!current && current.state.phase === 'playing' && current.state.toPlay === current.you
    }),
    play: (point: number) => send('Play', game.value!.state.turnId, point),
    pass: () => send('Pass', game.value!.state.turnId),
    resign: () => send('Resign'),
    requestUndo: () => send('RequestUndo'),
    respondUndo: (accept: boolean) => send('RespondUndo', accept),
    markDead: (point: number, dead: boolean) => send('MarkDead', point, dead),
    confirmScore: () => send('ConfirmScore', game.value!.state.marksVersion),
    resume: () => send('ResumePlay'),
  }
}
