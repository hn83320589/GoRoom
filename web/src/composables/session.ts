import { reactive, readonly } from 'vue'
import { api, ApiError } from '../lib/api'
import type { CommandResult, Invite, InviteClosed, InviteOptions, Player, Session } from '../lib/types'
import { hub } from './hub'

export interface PendingInvite extends Invite {
  /** 以本機時鐘表示的失效時刻，用來顯示倒數。 */
  expiresAt: number
}

const NOTICE_MS = 5000

const state = reactive({
  me: null as Player | null,
  activeGameId: null as string | null,
  invites: [] as PendingInvite[],
  notice: null as string | null,
})

let onGameStarted: (gameId: string) => void = () => {}
let noticeTimer: ReturnType<typeof setTimeout> | undefined

function setInvites(invites: Invite[]): void {
  const now = Date.now()
  state.invites = invites.map((invite) => ({ ...invite, expiresAt: now + invite.expiresInMs }))
}

function notify(message: string): void {
  state.notice = message
  clearTimeout(noticeTimer)
  noticeTimer = setTimeout(() => (state.notice = null), NOTICE_MS)
}

function describeClosed(closed: InviteClosed): string | null {
  const sentByMe = closed.from.id === state.me?.id
  switch (closed.reason) {
    case 'declined':
      return sentByMe ? `${closed.to.name}婉拒了約局` : null
    case 'expired':
      return sentByMe ? `${closed.to.name}沒有在 60 秒內回應` : `${closed.from.name}的約局已逾時`
    case 'cancelled':
      return sentByMe ? null : `${closed.from.name}的約局已取消`
    case 'accepted':
      return null
  }
}

hub.on<Invite[]>('InvitesChanged', setInvites)
hub.on<InviteClosed>('InviteClosed', (closed) => {
  const message = describeClosed(closed)
  if (message) notify(message)
})
hub.on<string>('GameStarted', (gameId) => {
  state.activeGameId = gameId
  onGameStarted(gameId)
})

async function refresh(): Promise<void> {
  try {
    const session = await hub.invoke<Session>('GetSession')
    state.activeGameId = session.activeGameId
    setInvites(session.invites)
  } catch {
    // 連線剛好又中斷；重新連上時會再執行一次。
  }
}

function begin(me: Player): void {
  state.me = me
  hub.start()
}

hub.onConnected(() => void refresh())

function report(result: CommandResult): boolean {
  if (!result.ok) notify(result.message ?? '操作失敗')
  return result.ok
}

async function invoke(method: string, ...args: unknown[]): Promise<boolean> {
  try {
    return report(await hub.invoke<CommandResult>(method, ...args))
  } catch {
    notify('目前沒有連線，請稍候再試')
    return false
  }
}

export const session = {
  state: readonly(state),
  notify,
  report,

  /** 確認登入狀態；已登入時建立連線。 */
  async restore(): Promise<boolean> {
    if (state.me) return true
    try {
      begin(await api.me())
      return true
    } catch (error) {
      if (error instanceof ApiError && error.status === 401) return false
      throw error
    }
  },

  async login(userName: string, password: string): Promise<void> {
    begin(await api.login(userName, password))
  },

  async logout(): Promise<void> {
    await hub.stop()
    state.me = null
    state.activeGameId = null
    state.invites = []
    await api.logout()
  },

  gameEnded(gameId: string): void {
    if (state.activeGameId === gameId) state.activeGameId = null
  },

  onGameStarted(handler: (gameId: string) => void): void {
    onGameStarted = handler
  },

  invite: (userId: number, options: InviteOptions) => invoke('SendInvite', userId, options),
  respondInvite: (inviteId: string, accept: boolean) => invoke('RespondInvite', inviteId, accept),
  cancelInvite: (inviteId: string) => invoke('CancelInvite', inviteId),
}
