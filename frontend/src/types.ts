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
export type StageStatus = 'planned' | 'open' | 'closed'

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
  rank: number
  total: number
  percent: number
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
  maxTotal: number
  slides: { rank: number; title: string; subtitle: string; total: number; percent: number }[]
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
