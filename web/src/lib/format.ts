import type { ColorChoice, GameInfo, Result, Stone, TimeSettings } from './types'

export const colorName: Record<Stone, string> = { black: '黑', white: '白', empty: '' }

export const colorChoiceName: Record<ColorChoice, string> = { random: '猜先', black: '執黑', white: '執白' }

export function describeResult(result: Result): string {
  if (result.reason === 'void') return '無勝負'
  const winner = colorName[result.winner]
  switch (result.reason) {
    case 'score':
      return `${winner}勝 ${result.margin} 目`
    case 'resignation':
      return `${winner}中盤勝`
    case 'timeout':
      return `${winner}超時勝`
    case 'disconnect':
      return `${winner}勝，對方斷線`
  }
}

export function describeTime(time: TimeSettings): string {
  const minutes = time.mainSeconds / 60
  const main = Number.isInteger(minutes) ? `${minutes} 分鐘` : `${time.mainSeconds} 秒`
  return `${main}，之後 ${time.periods} 次 ${time.periodSeconds} 秒`
}

export function describeRules(info: Pick<GameInfo, 'boardSize' | 'handicap' | 'komi'>): string {
  const handicap = info.handicap > 0 ? `讓 ${info.handicap} 子，` : ''
  return `${info.boardSize} 路，${handicap}貼 ${info.komi} 目`
}

export function describeLead(blackLead: number): string {
  return blackLead > 0 ? `黑領先 ${blackLead} 目` : `白領先 ${-blackLead} 目`
}

export function formatDate(iso: string): string {
  return new Date(iso).toLocaleString('zh-TW', {
    month: 'numeric',
    day: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
    hour12: false,
  })
}
