import { useCallback, useEffect, useState } from 'react'
import { api } from './api'
import { MapPage } from './MapPage'
import { ServerBar } from './ServerBar'
import type { MapSummary } from './types'
import { usePractice } from './usePractice'

const mapFromHash = () => /^#\/maps\/([a-z0-9_]+)$/.exec(window.location.hash)?.[1] ?? null

export function App() {
  const practice = usePractice()
  const [mapId, setMapId] = useState(mapFromHash)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    const onChange = () => setMapId(mapFromHash())
    window.addEventListener('hashchange', onChange)
    return () => window.removeEventListener('hashchange', onChange)
  }, [])

  /** Runs a command and shows its error, if any. */
  const run = useCallback((command: () => Promise<void>) => {
    setError(null)
    command().catch((reason: Error) => setError(reason.message))
  }, [])

  return (
    <div className="app">
      <header className="topbar">
        <a className="brand" href="#/">UtilityLab</a>
        <ServerBar mapId={mapId} status={practice.status?.server ?? null} connected={practice.connected} run={run} />
      </header>
      {error && (
        <div className="error" role="alert">
          <span>{error}</span>
          <button type="button" className="quiet" onClick={() => setError(null)}>Dismiss</button>
        </div>
      )}
      {mapId
        ? <MapPage key={mapId} mapId={mapId} practice={practice} run={run} />
        : <MapPicker connected={practice.connected} />}
    </div>
  )
}

function MapPicker({ connected }: { connected: boolean }) {
  const [maps, setMaps] = useState<MapSummary[] | null>(null)
  const [error, setError] = useState<string | null>(null)

  // Loads again once the backend is back.
  useEffect(() => {
    api.maps().then((loaded) => { setMaps(loaded); setError(null) }, (reason: Error) => setError(reason.message))
  }, [connected])

  return (
    <main className="picker">
      <h1>Pick a map</h1>
      {error && !maps && <p className="muted">{error}</p>}
      <ul>
        {maps?.map((map) => (
          <li key={map.id}>
            <a href={`#/maps/${map.id}`}>
              <img src={map.radarImage} alt="" />
              <strong>{map.name}</strong>
              <span className="muted">{map.lineupCount} lineups</span>
            </a>
          </li>
        ))}
      </ul>
    </main>
  )
}
