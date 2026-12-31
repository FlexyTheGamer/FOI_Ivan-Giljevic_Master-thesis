// Mirrors the DTOs of UtilityLab.Api.
export type GrenadeType = 'Smoke' | 'Flash' | 'HighExplosive' | 'Molotov'
export type ThrowTechnique = 'Standing' | 'JumpThrow' | 'CrouchThrow' | 'RunThrow'
export type StepKind = 'Position' | 'Aim' | 'Throw'
export type ServerState = 'AgentOffline' | 'Stopped' | 'Starting' | 'Running' | 'Failed'

export interface RadarPoint { x: number; y: number }

export interface MapSummary { id: string; name: string; radarImage: string; lineupCount: number }

export interface Step { kind: StepKind; text: string; imageUrl: string | null }

export interface Lineup {
  id: string
  name: string
  side: 'Any' | 'Terrorist' | 'CounterTerrorist'
  technique: ThrowTechnique
  tolerance: number
  author: string
  radar: RadarPoint
  steps: Step[]
}

export interface Target { id: string; name: string; grenade: GrenadeType; radar: RadarPoint; lineups: Lineup[] }

export interface MapDetail {
  id: string
  name: string
  version: string
  radar: { image: string; size: number; originX: number; originY: number; scale: number }
  targets: Target[]
}

export interface ServerStatus {
  state: ServerState
  map: string | null
  players: number
  connectAddress: string | null
  gameVersion: string | null
  pluginVersion: string | null
  simulated: boolean
  message: string | null
}

export interface PracticeStatus { server: ServerStatus; activeLineupId: string | null }

export interface Attempt {
  id: string
  lineupId: string
  thrownAt: string
  distance: number
  withinTolerance: boolean
  angleDifference: number
  positionDifference: number
  technique: ThrowTechnique
  techniqueMatches: boolean
  landing: RadarPoint
  path: RadarPoint[]
}

export const techniqueNames: Record<ThrowTechnique, string> = {
  Standing: 'Standing throw',
  JumpThrow: 'Jump throw',
  CrouchThrow: 'Crouched throw',
  RunThrow: 'Running throw',
}

export const grenadeNames: Record<GrenadeType, string> = {
  Smoke: 'Smoke',
  Flash: 'Flash',
  HighExplosive: 'HE',
  Molotov: 'Molotov',
}
