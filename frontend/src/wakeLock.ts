import { onBeforeUnmount, onMounted } from 'vue'

/**
 * Keeps the screen on while at least one component that called useWakeLock() is mounted (e.g. every shown QR code, the jury ballot),
 * using the Screen Wake Lock API where available (it needs HTTPS or localhost). The browser drops the lock when the
 * page is hidden; it is taken again when the page becomes visible.
 */
let holders = 0
let sentinel: WakeLockSentinel | null = null
let requesting: Promise<void> | null = null

function acquire() {
  if (sentinel || requesting || holders === 0 || document.visibilityState !== 'visible') return
  if (!('wakeLock' in navigator)) return
  requesting = navigator.wakeLock
    .request('screen')
    .then((s) => {
      sentinel = s
      s.addEventListener('release', () => {
        if (sentinel === s) sentinel = null
      })
      // The last holder left while the request was running.
      if (holders === 0) release()
    })
    .catch(() => {
      /* not allowed (e.g. battery saver) */
    })
    .finally(() => {
      requesting = null
    })
}

function release() {
  const s = sentinel
  sentinel = null
  void s?.release().catch(() => {})
}

document.addEventListener('visibilitychange', acquire)

export function useWakeLock() {
  onMounted(() => {
    holders++
    acquire()
  })
  onBeforeUnmount(() => {
    holders--
    if (holders === 0) release()
  })
}
