import { useEffect, useMemo, useState } from 'react'
import { api } from './api'
import { LineupPanel } from './LineupPanel'
import { MapView } from './MapView'
import { grenadeNames, type Attempt, type GrenadeType, type MapDetail } from './types'
import type { usePractice } from './usePractice'

interface Props {
  mapId: string
  practice: ReturnType<typeof usePractice>
  run: (command: () => Promise<void>) => void
}

export function MapPage({ mapId, practice, run }: Props) {
  const [map, setMap] = useState<MapDetail | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [grenade, setGrenade] = useState<GrenadeType | null>(null)
  const [targetId, setTargetId] = useState<string | null>(null)
  const [lineupId, setLineupId] = useState<string | null>(null)
  const [attempts, setAttempts] = useState<Attempt[]>([])
  const { connected, lastAttempt, status } = practice

  useEffect(() => {
    api.map(mapId).then((loaded) => { setMap(loaded); setError(null) }, (reason: Error) => setError(reason.message))
  }, [mapId, connected])

  useEffect(() => {
    setAttempts([])
    if (!lineupId) return
    let current = true
    api.attempts(lineupId).then((loaded) => { if (current) setAttempts(loaded) }, () => { /* The history is optional. */ })
    return () => { current = false }
  }, [lineupId])

  useEffect(() => {
    if (!lastAttempt || lastAttempt.lineupId !== lineupId) return
    setAttempts((known) => known.some((a) => a.id === lastAttempt.id) ? known : [lastAttempt, ...known].slice(0, 10))
  }, [lastAttempt, lineupId])

  const grenades = useMemo(() => [...new Set(map?.targets.map((t) => t.grenade))], [map])

  if (!map) return <main className="loading muted">{error ?? 'Loading the map'}</main>

  const targets = map.targets.filter((t) => !grenade || t.grenade === grenade)
  const target = targets.find((t) => t.id === targetId) ?? null
  const lineup = target?.lineups.find((l) => l.id === lineupId) ?? null

  const selectTarget = (id: string | null) => {
    setTargetId(id)
    // A single way to throw it needs no second click.
    const lineups = map.targets.find((t) => t.id === id)?.lineups
    setLineupId(lineups?.length === 1 ? lineups[0]!.id : null)
  }

  return (
    <main className="map-page">
      <section className="map-area" aria-label={`${map.name} radar`}>
        <MapView map={map} targets={targets} target={target} lineup={lineup} attempts={lineup ? attempts : []}
          onTarget={selectTarget} onLineup={setLineupId} />
        <div className="map-heading">
          <h1>{map.name}</h1>
          <div className="filters" role="group" aria-label="Grenade type">
            <button type="button" aria-pressed={!grenade} onClick={() => setGrenade(null)}>All</button>
            {grenades.map((g) => (
              <button key={g} type="button" aria-pressed={grenade === g} onClick={() => setGrenade(g)}>{grenadeNames[g]}</button>
            ))}
          </div>
        </div>
      </section>
      <LineupPanel map={map} targets={targets} target={target} lineup={lineup} attempts={attempts} status={status}
        onTarget={selectTarget} onLineup={setLineupId} run={run} />
    </main>
  )
}
