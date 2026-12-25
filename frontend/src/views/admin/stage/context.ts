import { computed, inject, provide, ref, watch, type InjectionKey, type Ref } from 'vue'
import { useRouter } from 'vue-router'
import { api, errorMessage } from '../../../api'
import { fmt } from '../../../format'
import type { Results } from '../../../types'

/** Where an action's outcome is shown. */
export interface Messages {
  error: Ref<string>
  notice: Ref<string>
}

/**
 * State of the stage page, shared by the page, the kind components (JuryStage, PublicStage) and their sections:
 * the results (polled), messages, and the actions every kind has.
 */
export function createStageContext(id: Ref<string>) {
  const router = useRouter()
  const results = ref<Results | null>(null)
  const error = ref('')
  const notice = ref('')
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
   * Runs an admin action, shows its outcome and reloads. True if the action succeeded. The outcome goes to `messages`
   * (a section's own, see useSectionMessages), by default to the page's below the header.
   */
  async function run(action: () => Promise<unknown>, success: string, messages: Messages = { error, notice }) {
    messages.error.value = ''
    messages.notice.value = ''
    try {
      await action()
    } catch (e) {
      messages.error.value = errorMessage(e)
      return false
    }
    messages.notice.value = success
    await load().catch(() => {})
    return true
  }

  async function closeStage() {
    const s = stage.value
    if (!s) return
    const message = s.isLast
      ? 'Diese Phase abschließen und den Wettbewerb beenden? Niemand kann mehr bewerten oder abstimmen, und der Wettbewerb wird archiviert. Das lässt sich nicht rückgängig machen.'
      : 'Diese Phase abschließen? Bewerten und Abstimmen enden, und die nächste Phase beginnt jetzt mit den Teams, die weiterkommen. Das lässt sich nicht rückgängig machen.'
    if (!confirm(message)) return
    error.value = ''
    try {
      await api.post(`${base.value}/close`)
      if (s.isLast) await load()
      else {
        // Continue with the stage that just opened.
        const contest = await api.get<{ stages: { id: number; position: number }[] }>(`/api/admin/contests/${s.contestId}`)
        const next = contest.stages.find((x) => x.position === s.position + 1)
        if (next) await router.push(`/admin/stages/${next.id}`)
        else await load()
      }
    } catch (e) {
      error.value = errorMessage(e)
    }
  }

  /** The contest's current stage (open or running): takes jury members or voters, can be closed. */
  const isCurrent = computed(() => stage.value?.status === 'open' || stage.value?.status === 'running')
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
      minPoints: `mindestens ${fmt(a.value)} Punkte`,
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
    notice,
    base,
    load,
    run,
    closeStage,
    isCurrent,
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
  const messages: Messages = { error: ref(''), notice: ref('') }
  return {
    ...messages,
    run: (action: () => Promise<unknown>, success: string) => ctx.run(action, success, messages),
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
