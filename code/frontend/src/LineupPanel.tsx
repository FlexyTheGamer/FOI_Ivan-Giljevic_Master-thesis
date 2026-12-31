import { api } from './api'
import { grenadeNames, techniqueNames, type Attempt, type Lineup, type MapDetail, type PracticeStatus, type Target } from './types'

interface Props {
  map: MapDetail
  targets: Target[]
  target: Target | null
  lineup: Lineup | null
  attempts: Attempt[]
  status: PracticeStatus | null
  onTarget: (id: string | null) => void
  onLineup: (id: string) => void
  run: (command: () => Promise<void>) => void
}

const stepNames = { Position: 'Stand', Aim: 'Aim', Throw: 'Throw' }

export function LineupPanel({ map, targets, target, lineup, attempts, status, onTarget, onLineup, run }: Props) {
  if (!target) {
    return (
      <aside className="panel">
        <h2>Where should it land?</h2>
        <ul className="choices">
          {targets.map((t) => (
            <li key={t.id}>
              <button type="button" onClick={() => onTarget(t.id)}>
                <strong>{t.name}</strong>
                <span className="muted">{grenadeNames[t.grenade]}, {techniqueNames[t.lineups[0]!.technique].toLowerCase()}</span>
              </button>
            </li>
          ))}
        </ul>
      </aside>
    )
  }

  if (!lineup) {
    return (
      <aside className="panel">
        <button type="button" className="quiet back" onClick={() => onTarget(null)}>All targets</button>
        <h2>{target.name}: where do you throw from?</h2>
        <ul className="choices">
          {target.lineups.map((l) => (
            <li key={l.id}>
              <button type="button" onClick={() => onLineup(l.id)}>
                <strong>{l.name}</strong>
                <span className="muted">{techniqueNames[l.technique]}</span>
              </button>
            </li>
          ))}
        </ul>
      </aside>
    )
  }

  const server = status?.server
  const ready = server?.state === 'Running' && server.map === map.id && server.players > 0
  const hint = server?.state !== 'Running' || server.map !== map.id ? 'Start the server to practise this lineup.'
    : server.players === 0 ? 'Join the server in CS2 first.' : null

  return (
    <aside className="panel">
      <button type="button" className="quiet back" onClick={() => onTarget(null)}>All targets</button>
      <h2>{lineup.name}</h2>
      <p className="technique">{techniqueNames[lineup.technique]}</p>

      <dl className="steps">
        {lineup.steps.map((step) => (
          <div key={step.kind + step.text}>
            <dt>{stepNames[step.kind]}</dt>
            <dd>
              {step.text}
              {step.imageUrl && <img src={step.imageUrl} alt="" />}
            </dd>
          </div>
        ))}
      </dl>

      <div className="actions">
        <button type="button" className="primary" disabled={!ready} onClick={() => run(() => api.loadLineup(lineup.id))}>
          {status?.activeLineupId === lineup.id ? 'Teleport me again' : 'Teleport me'}
        </button>
        <button type="button" disabled={!ready} onClick={() => run(api.clearUtility)}>Clear utility</button>
      </div>
      {hint && <p className="muted">{hint}</p>}

      <Results attempts={attempts} lineup={lineup} />
      <p className="source muted">Lineup by {lineup.author}</p>
    </aside>
  )
}

function Results({ attempts, lineup }: { attempts: Attempt[]; lineup: Lineup }) {
  const [latest, ...earlier] = attempts
  if (!latest) return null
  return (
    <section className="results" aria-live="polite">
      <h3>Last throw</h3>
      <p className="distance" data-hit={latest.withinTolerance}>
        <strong>{Math.round(latest.distance)}</strong> units off target
      </p>
      <p className="muted">{explain(latest, lineup)}</p>
      {earlier.length > 0 && (
        <>
          <h3>Before that</h3>
          <ol className="earlier">
            {earlier.map((a) => <li key={a.id} data-hit={a.withinTolerance}>{Math.round(a.distance)}</li>)}
          </ol>
        </>
      )}
    </section>
  )
}

/** Names the most likely reason first: technique, then position, then aim. */
function explain(attempt: Attempt, lineup: Lineup): string {
  const allowed = `Up to ${lineup.tolerance} units counts as a hit.`
  if (attempt.withinTolerance) return `Hit. ${allowed}`
  if (!attempt.techniqueMatches) return `That was a ${techniqueNames[attempt.technique].toLowerCase()}, this lineup is a ${techniqueNames[lineup.technique].toLowerCase()}.`
  if (attempt.positionDifference > 8) return `You stood ${Math.round(attempt.positionDifference)} units away from the throw position.`
  // In the first test in the game, hits were at most 0.10° off and misses at least 0.18°.
  if (attempt.angleDifference > 0.15) return `Your aim was ${attempt.angleDifference.toFixed(2)}° off. Even that can make the grenade clip an edge on its way.`
  return `Your position and aim matched the lineup, so check how you released the grenade. ${allowed}`
}
