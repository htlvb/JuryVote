import { computed, inject, provide, ref, watch, type InjectionKey, type Ref } from 'vue'
import { useRouter } from 'vue-router'
import { api, canRetry, errorMessage } from '../../../api'
import { fmt, fmtPoints } from '../../../format'
import type { Results } from '../../../types'

/**
 * Where an action's outcome is shown: its error with the retry (if trying again can help), or its notice. `busy` is
 * true while an action runs, until the results are reloaded: its save buttons stay disabled until then.
 */
export interface Messages {
  error: Ref<string>
  retry: Ref<(() => Promise<boolean>) | null>
  notice: Ref<string>
  busy: Ref<boolean>
}

export const newMessages = (): Messages => ({ error: ref(''), retry: ref(null), notice: ref(''), busy: ref(false) })

/**
 * State of the stage page, shared by the page, the kind components (JuryStage, PublicStage) and their sections:
 * the results (polled), messages, and the actions every kind has.
 */
export function createStageContext(id: Ref<string>) {
  const router = useRouter()
  const results = ref<Results | null>(null)
  /** The page's messages, below the header; `error` is also a failed first load. */
  const page = newMessages()
  const { error, notice } = page
  const base = computed(() => `/api/admin/stages/${id.value}`)
  const stage = computed(() => results.value?.stage)

  /**
   * Loads the results. Only a failed first load is shown as the page's error; a failed refresh is shown by the poll
   * timer next to its countdown (callers that refresh catch the error), so the page doesn't shift.
   */
  async function load() {
    const first = !results.value
    try {
      results.value = await api.get<Results>(`${base.value}/results`)
      if (first) error.value = ''
    } catch (e) {
      if (first) error.value = errorMessage(e)
      throw e
    }
  }

  /**
   * Runs an admin action, shows its outcome and reloads. True if the action succeeded; then `onSuccess` runs, also
   * after a successful retry. The outcome goes to `messages` (a section's own, see useSectionMessages), by default to
   * the page's below the header. A failure stays shown while it is retried.
   */
  async function run(
    action: () => Promise<unknown>,
    success: string,
    messages: Messages = page,
    onSuccess?: () => void,
  ): Promise<boolean> {
    messages.notice.value = ''
    messages.busy.value = true
    try {
      try {
        await action()
      } catch (e) {
        messages.error.value = errorMessage(e)
        messages.retry.value = canRetry(e) ? () => run(action, success, messages, onSuccess) : null
        return false
      }
      messages.error.value = ''
      messages.retry.value = null
      messages.notice.value = success
      await load().catch(() => {})
      onSuccess?.()
      return true
    } finally {
      messages.busy.value = false
    }
  }

  async function closeStage() {
    const s = stage.value
    if (!s) return
    const message = s.isLast
      ? 'Diese Phase abschließen und den Wettbewerb beenden? Niemand kann mehr bewerten oder abstimmen, und der Wettbewerb wird archiviert. Das lässt sich nicht rückgängig machen.'
      : 'Diese Phase abschließen? Bewerten und Abstimmen enden, und die nächste Phase beginnt jetzt mit den Teams, die weiterkommen. Das lässt sich nicht rückgängig machen.'
    if (!confirm(message)) return
    await close()
  }

  /** Closes the stage (a retry doesn't ask again), then continues with the stage that just opened. */
  async function close(): Promise<boolean> {
    const s = stage.value
    if (!s) return false
    notice.value = ''
    try {
      await api.post(`${base.value}/close`)
    } catch (e) {
      error.value = errorMessage(e)
      page.retry.value = canRetry(e) ? close : null
      return false
    }
    error.value = ''
    page.retry.value = null
    try {
      if (s.isLast) await load()
      else {
        const contest = await api.get<{ stages: { id: number; position: number }[] }>(`/api/admin/contests/${s.contestId}`)
        const next = contest.stages.find((x) => x.position === s.position + 1)
        if (next) await router.push(`/admin/stages/${next.id}`)
        else await load()
      }
    } catch {
      // Closed, but the page couldn't follow: reload this one (it shows the stage as closed), or let the poll do it.
      await load().catch(() => {})
    }
    return true
  }

  /** The contest's current stage (open or running): takes jury members or voters, can be closed. */
  const isCurrent = computed(() => stage.value?.status === 'open' || stage.value?.status === 'running')
  /**
   * Someone has joined (running: a juror or voter) or the stage is over: there are scores or votes, a ranking and a
   * team pitching. Before that (planned, open) the page shows only what is set up.
   */
  const scoring = computed(() => stage.value?.status === 'running' || stage.value?.status === 'closed')
  /** Settings, criteria and vote options can be prepared before the stage opens and adjusted while it runs. */
  const editable = computed(() => !!stage.value && stage.value.status !== 'closed')
  /** Criteria, score ranges and vote options are fixed once someone scores or votes. */
  const structureEditable = computed(() => editable.value && !stage.value?.structureLocked)
  /** Counts earlier stages into its ranking. */
  const isCombined = computed(() => {
    const s = stage.value
    return !!s && s.weights.some((w) => w.stageId !== s.id && w.weight > 0)
  })
  /** An earlier stage's name, or "Diese Phase" ("diese Phase" within a sentence). */
  const stageName = (stageId: number, inSentence = false) => {
    const s = stage.value
    if (!s) return ''
    if (stageId === s.id) return inSentence ? 'diese Phase' : 'Diese Phase'
    return s.earlierStages.find((e) => e.id === stageId)?.name ?? ''
  }
  const ruleText = computed(() => {
    const a = stage.value?.advancement
    if (!a) return ''
    return {
      all: 'alle Teams',
      top: `die besten ${a.value}`,
      minPoints: `mindestens ${fmtPoints(a.value)}`,
      minPercent: `mindestens ${fmt(a.value)} %`,
    }[a.rule]
  })

  /** Downloads rows as CSV for German spreadsheets: semicolon-separated, UTF-8 with BOM. */
  function downloadCsv(rows: unknown[][]) {
    const s = stage.value
    if (!s) return
    const quote = (v: unknown) => `"${String(v ?? '').replace(/"/g, '""')}"`
    const csv = rows.map((row) => row.map(quote).join(';')).join('\r\n')
    const link = document.createElement('a')
    link.href = URL.createObjectURL(new Blob(['﻿' + csv], { type: 'text/csv;charset=utf-8' }))
    const fileName = s.stageCount > 1 ? `${s.contestName} ${s.name}` : s.contestName
    link.download = `${fileName.replace(/[^\p{L}\p{N}_-]+/gu, '_')}_Ergebnisse.csv`
    link.click()
    URL.revokeObjectURL(link.href)
  }

  return {
    results,
    stage,
    error,
    retry: page.retry,
    notice,
    base,
    load,
    run,
    closeStage,
    isCurrent,
    scoring,
    editable,
    structureEditable,
    isCombined,
    stageName,
    ruleText,
    downloadCsv,
  }
}

export type StageContext = ReturnType<typeof createStageContext>

const key: InjectionKey<StageContext> = Symbol('stage')

export function provideStage(ctx: StageContext) {
  provide(key, ctx)
}

/** The stage page's context, inside the page's components. */
export function useStage() {
  const ctx = inject(key)
  if (!ctx) throw new Error('useStage() outside the stage page')
  return ctx
}

/**
 * Messages of one section: its actions show their outcome inside the section, where the admin clicked, not below the
 * page header (which may be scrolled out of view).
 */
export function useSectionMessages() {
  const ctx = useStage()
  const messages = newMessages()
  return {
    ...messages,
    run: (action: () => Promise<unknown>, success: string, onSuccess?: () => void) => ctx.run(action, success, messages, onSuccess),
  }
}

/** A number for CSV cells: decimal comma, empty if missing. */
export const csvNumber = (n: number | null | undefined, digits: number) =>
  n == null ? '' : n.toFixed(digits).replace('.', ',')

/** Moves an item of an editor list up or down. */
export function move<T>(list: T[], index: number, offset: number) {
  const target = index + offset
  if (target < 0 || target >= list.length) return
  const [item] = list.splice(index, 1)
  list.splice(target, 0, item)
}

/**
 * An editable copy of part of the stage. Polling refreshes it only while the admin hasn't changed it, so it never
 * overwrites what they are typing; after a save, call sync(true) to follow the server.
 */
export function useEditorCopy<T>(ctx: StageContext, of: (s: NonNullable<StageContext['stage']['value']>) => T) {
  const copy = ref(of(ctx.stage.value!)) as Ref<T>
  const dirty = computed(() => !!ctx.stage.value && JSON.stringify(copy.value) !== JSON.stringify(of(ctx.stage.value)))
  let lastServer = JSON.stringify(copy.value)
  // Polling: take the server's version unless the admin has changed the copy since the last one taken.
  const sync = (force = false) => {
    const s = ctx.stage.value
    if (!s) return
    const server = of(s)
    if (force || JSON.stringify(copy.value) === lastServer) copy.value = server
    lastServer = JSON.stringify(server)
  }
  watch(ctx.stage, () => sync())
  return { copy, dirty, sync }
}
