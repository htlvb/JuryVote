const number = new Intl.NumberFormat('de-AT', { maximumFractionDigits: 2 })
const dateTime = new Intl.DateTimeFormat('de-AT', { dateStyle: 'medium', timeStyle: 'short' })

export const fmt = (n: number | null | undefined) => (n == null ? '–' : number.format(n))
export const fmtPercent = (n: number) => `${number.format(n)} %`
/** "Punkt" if the number reads as 1 (also 0,999 shown as "1"), otherwise "Punkte" (dative: "Punkten", "ab 2 Punkten"). */
export const pointsWord = (n: number | null | undefined, dative = false) =>
  fmt(n) === '1' ? 'Punkt' : dative ? 'Punkten' : 'Punkte'
/** E.g. "1 Punkt", "2,5 Punkte"; dative "ab 1 Punkt", "ab 3 Punkten". */
export const fmtPoints = (n: number | null | undefined, dative = false) => `${fmt(n)} ${pointsWord(n, dative)}`
export const fmtDate = (iso: string | null) => (iso ? dateTime.format(new Date(iso)) : '–')

export const range = (min: number, max: number) => Array.from({ length: max - min + 1 }, (_, i) => min + i)
