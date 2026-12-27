import { onScopeDispose, ref } from 'vue'

/** 定期更新的目前時刻，供倒數顯示使用。 */
export function useNow(read: () => number, intervalMs: number) {
  const now = ref(read())
  const timer = setInterval(() => (now.value = read()), intervalMs)
  onScopeDispose(() => clearInterval(timer))
  return now
}
