import type { CommandResult, GameRecord, GameSummaryPage, Player } from './types'

export class ApiError extends Error {
  constructor(
    readonly status: number,
    message: string,
  ) {
    super(message)
  }
}

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  let response: Response
  try {
    response = await fetch(path, init)
  } catch {
    throw new ApiError(0, '連不上伺服器，請檢查網路後再試一次')
  }
  if (!response.ok) {
    const body = (await response.json().catch(() => null)) as CommandResult | null
    throw new ApiError(response.status, body?.message ?? `伺服器回應錯誤（${response.status}）`)
  }
  const text = await response.text()
  return (text ? JSON.parse(text) : undefined) as T
}

export const api = {
  me: () => request<Player>('/api/auth/me'),
  login: (userName: string, password: string) =>
    request<Player>('/api/auth/login', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ userName, password }),
    }),
  logout: () => request<void>('/api/auth/logout', { method: 'POST' }),
  games: (skip: number, take: number) => request<GameSummaryPage>(`/api/games?skip=${skip}&take=${take}`),
  game: (id: string) => request<GameRecord>(`/api/games/${id}`),
  sgfUrl: (id: string) => `/api/games/${id}/sgf`,
}
