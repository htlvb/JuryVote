const number = new Intl.NumberFormat('de-AT', { maximumFractionDigits: 2 })
const dateTime = new Intl.DateTimeFormat('de-AT', { dateStyle: 'medium', timeStyle: 'short' })

export const fmt = (n: number | null | undefined) => (n == null ? '–' : number.format(n))
export const fmtPercent = (n: number) => `${number.format(n)} %`
export const fmtDate = (iso: string | null) => (iso ? dateTime.format(new Date(iso)) : '–')

/** "ABCDEFGH" → "ABCD-EFGH" for readability. */
export const fmtCode = (code: string) => (code.length === 8 ? `${code.slice(0, 4)}-${code.slice(4)}` : code)

export const range = (min: number, max: number) => Array.from({ length: max - min + 1 }, (_, i) => min + i)
