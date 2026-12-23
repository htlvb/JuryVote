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
  jurorCount: number
}

export interface Contest {
  id: number
  name: string
  createdAt: string
  endedAt: string | null
  isOpen: boolean
  currentTeamId: number | null
  structureLocked: boolean
  teams: Team[]
  criteria: Criterion[]
  jurors: Juror[]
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
  contest: Contest
  maxTotal: number
  missingVotes: number
  ranking: TeamScore[]
  cells: Cell[]
  votes: Vote[]
}

export interface Ballot {
  contestName: string
  jurorName: string
  currentTeamId: number | null
  teams: Team[]
  criteria: Criterion[]
  votes: { teamId: number; criterionId: number; score: number }[]
}

export interface Presentation {
  contestName: string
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
