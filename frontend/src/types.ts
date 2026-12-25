export interface Team {
  id: number
  title: string
  subtitle: string
}

export interface Criterion {
  id: number
  name: string
  description: string
  weight: number
  minScore: number
  maxScore: number
}

export interface Juror {
  id: number
  name: string
  createdAt: string
}

export interface ContestSummary {
  id: number
  name: string
  createdAt: string
  endedAt: string | null
  isOpen: boolean
  teamCount: number
  stageCount: number
  /** The open stage, or the last one once the contest has ended. */
  currentStageId: number | null
  currentStageName: string | null
  /** Jurors of the current stage. */
  jurorCount: number
}

export type StageKind = 'jury' | 'public'
/** planned → open (current, no jury yet) → running (jury joined) → closed */
export type StageStatus = 'planned' | 'open' | 'running' | 'closed'

export interface Advancement {
  rule: 'all' | 'top' | 'minPoints' | 'minPercent'
  value: number | null
}

export interface StageOverview {
  id: number
  position: number
  name: string
  kind: StageKind
  status: StageStatus
  openedAt: string | null
  closedAt: string | null
  closesAt: string | null
  advancement: Advancement
  teamCount: number
  jurorCount: number
}

export interface Contest {
  id: number
  name: string
  createdAt: string
  endedAt: string | null
  isOpen: boolean
  teamsLocked: boolean
  teams: Team[]
  stages: StageOverview[]
}

export interface StageRef {
  id: number
  position: number
  name: string
}

export interface Stage {
  id: number
  contestId: number
  contestName: string
  contestIsOpen: boolean
  position: number
  stageCount: number
  isLast: boolean
  name: string
  kind: StageKind
  status: StageStatus
  openedAt: string | null
  closedAt: string | null
  closesAt: string | null
  advancement: Advancement
  currentTeamId: number | null
  /** Teams, the set of criteria and score ranges can't change any more. */
  structureLocked: boolean
  teams: Team[]
  criteria: Criterion[]
  jurors: Juror[]
  /** Effective weights in % (at least the stage itself), in stage order. */
  weights: { stageId: number; weight: number }[]
  earlierStages: StageRef[]
  previousStage: StageRef | null
  nextStage: StageRef | null
  /** Teams of the previous stage: the ones an opened later stage can be given. */
  previousTeams: Team[]
}

/** An open jury stage that devices can be paired with. */
export interface PairingTarget {
  stageId: number
  stageName: string
  contestId: number
  contestName: string
}

export interface Vote {
  jurorId: number
  teamId: number
  criterionId: number
  score: number
}

export interface TeamScore {
  teamId: number
  title: string
  subtitle: string
  /** Rank in the stage's ranking (combined with earlier stages if weights are set). */
  rank: number
  /** This stage's points and % of the maximum. */
  total: number
  percent: number
  /** Ranking value in %; differs from percent only if earlier stages count. */
  rankingPercent: number
  parts: { stageId: number; percent: number }[]
  /** null for the last stage. Open stage: would advance if it closed now. Closed: advanced. */
  advances: boolean | null
  /** Only advances because of a tie at the cut-off. */
  tied: boolean
  jurorsVoted: number
  jurorsComplete: number
  criteria: { criterionId: number; average: number | null; voteCount: number }[]
}

export interface Cell {
  jurorId: number
  teamId: number
  weightedSum: number
  scored: number
  missing: number
}

export interface Results {
  stage: Stage
  maxTotal: number
  missingVotes: number
  ranking: TeamScore[]
  cells: Cell[]
  votes: Vote[]
}

export interface Ballot {
  contestName: string
  stageName: string
  stageCount: number
  jurorName: string
  currentTeamId: number | null
  teams: Team[]
  criteria: Criterion[]
  votes: { teamId: number; criterionId: number; score: number }[]
}

export interface Presentation {
  contestId: number
  contestName: string
  stageId: number
  stageName: string
  stageCount: number
  isLast: boolean
  /** Earlier stages count: percent is the combined ranking value. */
  isCombined: boolean
  maxTotal: number
  slides: { rank: number; title: string; subtitle: string; total: number; percent: number; advances: boolean }[]
}

export type PairingStatus = { status: 'none' } | { status: 'paired' } | { status: 'pending'; code: string }

export interface TeamInput {
  id: number | null
  title: string
  subtitle: string
}

export interface CriterionInput {
  id: number | null
  name: string
  description: string
  weight: number
  minScore: number
  maxScore: number
}
