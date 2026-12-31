import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { useEffect, useState } from 'react'
import type { Attempt, PracticeStatus } from './types'

/** Live state of the practice server. `connected` is false while the backend cannot be reached. */
export function usePractice() {
  const [status, setStatus] = useState<PracticeStatus | null>(null)
  const [connected, setConnected] = useState(false)
  const [lastAttempt, setLastAttempt] = useState<Attempt | null>(null)

  useEffect(() => {
    let disposed = false
    let retry: number | undefined
    const hub = new HubConnectionBuilder()
      .withUrl('/hubs/practice')
      .withAutomaticReconnect({ nextRetryDelayInMilliseconds: () => 2000 })
      .configureLogging(LogLevel.None)
      .build()

    hub.on('StatusChanged', setStatus)
    hub.on('AttemptRecorded', setLastAttempt)
    hub.onreconnecting(() => setConnected(false))
    hub.onreconnected(() => setConnected(true)) // The hub sends the current status on every connection.

    const start = async () => {
      try {
        await hub.start()
        if (!disposed) setConnected(true)
      } catch {
        if (!disposed) retry = window.setTimeout(start, 2000)
      }
    }
    void start()

    return () => {
      disposed = true
      window.clearTimeout(retry)
      void hub.stop()
    }
  }, [])

  return { status, connected, lastAttempt }
}
