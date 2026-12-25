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
  currentStageKind: StageKind | null
  /** Jurors or voters of the current stage. */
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

/** Public stage: e.g. "Favorit", 1 point, to up to 3 teams per voter. */
export interface VoteOption {
  id: number
  name: string
  points: number
  count: number
}

export interface VoteOptionInput {
  id: number | null
  name: string
  points: number
  count: number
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
  /** Public stage. */
  options: VoteOption[]
  publicResults: boolean
  voterCount: number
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
  /** Public stage: how often each option was given. */
  options: { optionId: number; count: number }[]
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
  /** Public stage: voters who gave at least one vote. */
  votersVoted: number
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
  kind: StageKind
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

// ---- Public voting ----------------------------------------------------------------------------

export interface VoterBallot {
  contestName: string
  stageName: string
  closesAt: string | null
  currentTeamId: number | null
  teams: Team[]
  options: VoteOption[]
  votes: { teamId: number; optionId: number }[]
}

export interface VoterResult {
  stageName: string
  /** false: private result ("thank you" screen). */
  visible: boolean
  ranking: { rank: number; title: string; subtitle: string; points: number }[]
}

// ---- Issuing ----------------------------------------------------------------------------------

export interface IssueStage {
  stageId: number
  stageName: string
  contestName: string
  closesAt: string | null
}

export interface IssueScreen {
  slots: { slot: number; code: string }[]
  /** Codes of this screen that have been redeemed. */
  issued: number
}
