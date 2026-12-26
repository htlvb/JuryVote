import { ref } from 'vue'
import { canRetry, errorMessage } from './api'

/**
 * The failed request of a page or section, for an ErrorBar: its message and, where trying again can help, the retry.
 * A load can always be retried; an action only after a connection or server error (rejected input stays rejected).
 */
export function useFailure() {
  const message = ref('')
  const retry = ref<(() => Promise<boolean>) | null>(null)

  function clear() {
    message.value = ''
    retry.value = null
  }

  /**
   * Runs `request`, true if it succeeded. A failure stays shown until the next success or clear(): also while it is
   * retried, so the page doesn't jump.
   */
  async function attempt(request: () => Promise<unknown>, kind: 'load' | 'action' = 'action'): Promise<boolean> {
    try {
      await request()
      clear()
      return true
    } catch (e) {
      message.value = errorMessage(e)
      retry.value = kind === 'load' || canRetry(e) ? () => attempt(request, kind) : null
      return false
    }
  }

  return { message, retry, clear, attempt }
}
