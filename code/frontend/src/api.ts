import type { Attempt, MapDetail, MapSummary } from './types'

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  let response: Response
  try {
    response = await fetch(`/api${path}`, init)
  } catch {
    throw new Error('UtilityLab cannot be reached. Check that the backend is running.')
  }
  if (!response.ok) {
    const problem = (await response.json().catch(() => null)) as { detail?: string } | null
    throw new Error(problem?.detail ?? `The request failed (${response.status}). Check that the backend is running.`)
  }
  const text = await response.text()
  return (text ? JSON.parse(text) : undefined) as T
}

const post = (path: string, body?: unknown) =>
  request<void>(path, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: body === undefined ? null : JSON.stringify(body),
  })

export const api = {
  maps: () => request<MapSummary[]>('/maps'),
  map: (id: string) => request<MapDetail>(`/maps/${encodeURIComponent(id)}`),
  attempts: (lineupId: string) => request<Attempt[]>(`/lineups/${lineupId}/attempts`),
  startServer: (mapId: string) => post('/practice/server/start', { mapId }),
  stopServer: () => post('/practice/server/stop'),
  loadLineup: (id: string) => post(`/practice/lineups/${id}`),
  clearUtility: () => post('/practice/clear'),
}
