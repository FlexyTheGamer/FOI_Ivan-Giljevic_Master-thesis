import { useEffect, useRef, useState, type KeyboardEvent, type PointerEvent } from 'react'
import type { Attempt, Lineup, MapDetail, RadarPoint, Target } from './types'

interface Props {
  map: MapDetail
  targets: Target[]
  target: Target | null
  lineup: Lineup | null
  attempts: Attempt[]
  onTarget: (id: string | null) => void
  onLineup: (id: string) => void
}

interface View { x: number; y: number; size: number }

const minSize = 180

export function MapView({ map, targets, target, lineup, attempts, onTarget, onLineup }: Props) {
  const full = map.radar.size
  const [view, setView] = useState<View>({ x: 0, y: 0, size: full })
  const [pixels, setPixels] = useState(800)
  const svg = useRef<SVGSVGElement>(null)
  const suppressClick = useRef(false)
  const drag = useRef<{ x: number; y: number; view: View; moved: boolean } | null>(null)

  const clamp = (next: View): View => {
    const size = Math.min(full, Math.max(minSize, next.size))
    const limit = (value: number) => Math.min(full - size, Math.max(0, value))
    return { size, x: limit(next.x), y: limit(next.y) }
  }

  const zoom = (factor: number, centre?: RadarPoint) => setView((v) => {
    const c = centre ?? { x: v.x + v.size / 2, y: v.y + v.size / 2 }
    const size = Math.min(full, Math.max(minSize, v.size * factor))
    const k = size / v.size
    return clamp({ size, x: c.x - (c.x - v.x) * k, y: c.y - (c.y - v.y) * k })
  })

  useEffect(() => {
    const element = svg.current
    if (!element) return
    const observer = new ResizeObserver(() => setPixels(Math.max(1, Math.min(element.clientWidth, element.clientHeight))))
    observer.observe(element)
    return () => observer.disconnect()
  }, [])

  // React registers wheel listeners as passive, and those cannot stop the page from scrolling.
  useEffect(() => {
    const element = svg.current
    if (!element) return
    const onWheel = (event: WheelEvent) => {
      event.preventDefault()
      const matrix = element.getScreenCTM()
      if (matrix) zoom(event.deltaY > 0 ? 1.2 : 1 / 1.2, new DOMPoint(event.clientX, event.clientY).matrixTransform(matrix.inverse()))
    }
    element.addEventListener('wheel', onWheel, { passive: false })
    return () => element.removeEventListener('wheel', onWheel)
  })

  const onPointerDown = (event: PointerEvent) => {
    suppressClick.current = false
    drag.current = { x: event.clientX, y: event.clientY, view, moved: false }
  }
  const onPointerMove = (event: PointerEvent) => {
    const start = drag.current
    const scale = svg.current?.getScreenCTM()?.a
    if (!start || !scale) return
    const [dx, dy] = [event.clientX - start.x, event.clientY - start.y]
    if (!start.moved && Math.hypot(dx, dy) < 4) return
    start.moved = true
    svg.current?.setPointerCapture(event.pointerId)
    setView(clamp({ ...start.view, x: start.view.x - dx / scale, y: start.view.y - dy / scale }))
  }
  const onPointerUp = () => {
    // The click event follows, so it still has to see that this was a drag.
    const moved = drag.current?.moved
    drag.current = null
    if (moved) suppressClick.current = true
  }
  const click = (action: () => void) => () => {
    if (suppressClick.current) { suppressClick.current = false; return }
    action()
  }

  const unit = (0.8 * view.size) / pixels // keeps markers the same size on every screen and at every zoom
  const shown = target ? [target] : targets
  const latest = attempts[0]

  return (
    <>
      <svg ref={svg} className="radar" viewBox={`${view.x} ${view.y} ${view.size} ${view.size}`}
        onPointerDown={onPointerDown} onPointerMove={onPointerMove} onPointerUp={onPointerUp} onPointerCancel={onPointerUp}
        onClick={click(() => onTarget(null))}>
        <image href={map.radar.image} width={full} height={full} />

        {target?.lineups.map((l) => (
          <line key={l.id} className="flight" data-active={l.id === lineup?.id}
            x1={l.radar.x} y1={l.radar.y} x2={target.radar.x} y2={target.radar.y} strokeWidth={2 * unit} strokeDasharray={`${7 * unit} ${6 * unit}`} />
        ))}

        {target && lineup && (
          <circle className="tolerance" cx={target.radar.x} cy={target.radar.y} r={lineup.tolerance / map.radar.scale} strokeWidth={1.5 * unit} />
        )}

        {latest && (
          <polyline className="path" data-hit={latest.withinTolerance} points={latest.path.map((p) => `${p.x},${p.y}`).join(' ')} strokeWidth={2.5 * unit} />
        )}

        {shown.map((t) => (
          <Marker key={t.id} kind="target" at={t.radar} unit={unit} label={t.name} active={t.id === target?.id}
            description={`${t.name}, ${t.lineups.length} ${t.lineups.length === 1 ? 'lineup' : 'lineups'}`}
            onSelect={click(() => onTarget(t.id === target?.id ? null : t.id))} />
        ))}
        {target?.lineups.map((l) => (
          <Marker key={l.id} kind="stand" at={l.radar} unit={unit} label="Throw from here" active={l.id === lineup?.id}
            description={`Throw position of ${l.name}`} onSelect={click(() => onLineup(l.id))} />
        ))}

        {attempts.map((a, i) => (
          <circle key={a.id} className="landing" data-hit={a.withinTolerance} data-latest={i === 0}
            cx={a.landing.x} cy={a.landing.y} r={(i === 0 ? 6 : 4) * unit} strokeWidth={1.5 * unit} />
        ))}
      </svg>
      <div className="zoom">
        <button type="button" aria-label="Zoom in" onClick={() => zoom(1 / 1.4)}>+</button>
        <button type="button" aria-label="Zoom out" onClick={() => zoom(1.4)}>−</button>
      </div>
    </>
  )
}

interface MarkerProps {
  kind: 'target' | 'stand'
  at: RadarPoint
  unit: number
  label: string
  description: string
  active: boolean
  onSelect: () => void
}

function Marker({ kind, at, unit, label, description, active, onSelect }: MarkerProps) {
  const onKeyDown = (event: KeyboardEvent) => {
    if (event.key !== 'Enter' && event.key !== ' ') return
    event.preventDefault()
    onSelect()
  }
  return (
    <g className={`marker ${kind}`} data-active={active} role="button" tabIndex={0} aria-label={description} aria-pressed={active}
      transform={`translate(${at.x} ${at.y}) scale(${unit})`} onKeyDown={onKeyDown}
      onClick={(event) => { event.stopPropagation(); onSelect() }}>
      <circle className="hit-area" r={24} />
      {kind === 'target'
        ? <><circle className="ring" r={13} /><circle className="core" r={4.5} /></>
        : <path className="ring" d="M0 -13 L12 9 L-12 9 Z" />}
      <text y={kind === 'target' ? -21 : 28}>{label}</text>
    </g>
  )
}
