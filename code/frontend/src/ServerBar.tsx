import { useEffect, useState } from 'react'
import { api } from './api'
import type { ServerStatus } from './types'

interface Props {
  mapId: string | null
  status: ServerStatus | null
  connected: boolean
  run: (command: () => Promise<void>) => void
}

const labels = {
  AgentOffline: 'Agent not running',
  Stopped: 'Server stopped',
  Starting: 'Server starting',
  Running: 'Server running',
  Failed: 'Server did not start',
}

export function ServerBar({ mapId, status, connected, run }: Props) {
  if (!connected || !status) {
    return <div className="server"><span className="state" data-state="Offline">Connecting to UtilityLab</span></div>
  }

  const { state } = status
  const otherMap = state === 'Running' && mapId !== null && status.map !== mapId
  const facts = [
    status.map,
    status.gameVersion && !status.simulated && `CS2 ${status.gameVersion}`,
    status.pluginVersion && !status.simulated && `plugin ${status.pluginVersion}`,
    status.simulated && 'simulator, no game',
    state === 'Running' && (status.players === 1 ? '1 player' : `${status.players} players`),
  ].filter(Boolean)

  return (
    <div className="server">
      <div>
        <span className="state" data-state={state} role="status">{labels[state]}</span>
        {facts.length > 0 && <span className="facts">{facts.join(', ')}</span>}
        {state === 'AgentOffline' && <span className="facts">Start the UtilityLab agent on this computer</span>}
        {status.message && <span className="facts">{status.message}</span>}
      </div>
      {mapId && (state === 'Stopped' || state === 'Failed' || otherMap) && (
        <button type="button" className="primary" onClick={() => run(() => api.startServer(mapId))}>
          {otherMap ? 'Switch to this map' : 'Start server'}
        </button>
      )}
      {state === 'Running' && status.connectAddress && !status.simulated && <Join address={status.connectAddress} joined={status.players > 0} />}
      {(state === 'Running' || state === 'Starting') && (
        <button type="button" onClick={() => run(api.stopServer)}>Stop server</button>
      )}
    </div>
  )
}

function Join({ address, joined }: { address: string; joined: boolean }) {
  const [copied, setCopied] = useState(false)
  const [tried, setTried] = useState(false)
  const command = `connect ${address}`

  useEffect(() => {
    if (!copied) return
    const timer = window.setTimeout(() => setCopied(false), 2000)
    return () => window.clearTimeout(timer)
  }, [copied])

  return (
    <>
      {!joined && tried && <span className="facts">If CS2 stops at the main menu, join again.</span>}
      {!joined && <a className="button primary" href={`steam://connect/${address}`} onClick={() => setTried(true)}>{tried ? 'Join again' : 'Join in CS2'}</a>}
      <button type="button" title={`Paste "${command}" into the CS2 console`}
        onClick={() => void navigator.clipboard.writeText(command).then(() => setCopied(true))}>
        {copied ? 'Copied' : 'Copy console command'}
      </button>
    </>
  )
}
