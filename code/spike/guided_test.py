"""Guided in-game check: teleports the player, measures the throw, then lets a bot replay the same input."""
import json, math, sys, time, urllib.request as u
from pathlib import Path

BASE, HERE = 'http://127.0.0.1:27600', Path(__file__).parent
LINEUPS = [l for l in json.loads((HERE / 'data/mirage-valve.json').read_text())['lineups'] if l['destination']]

def cmd(**k):
    return u.urlopen(u.Request(BASE + '/cmd', json.dumps(k).encode()), timeout=5).read()
def events(after=0):
    return [json.loads(x) for x in u.urlopen(f'{BASE}/events?after={after}', timeout=5).read().decode().split('\n') if x]
def wait(after, types, seconds, match=lambda e: True):
    end = time.time() + seconds
    while time.time() < end:
        for e in events(after):
            if e['type'] in types and match(e): return e
        time.sleep(.3)
def players():
    n = len(events()); cmd(cmd='state'); e = wait(n, ['state'], 5)
    return e['data']['players'] if e else []
def human():
    return next((p for p in players() if not p['bot'] and p['alive']), None)
def say(text):
    print('>', text, flush=True); cmd(cmd='chat', text='[UtilityLab] ' + text)

print('waiting for a living human player', flush=True)
end = time.time() + 40 * 60
while not (me := human()):
    if time.time() > end: sys.exit('nobody joined')
    time.sleep(3)
if not any(p['bot'] for p in players()): cmd(cmd='add_bot')
say('Connected. The test starts in 10 seconds.'); time.sleep(10)
bot = next(p['id'] for p in players() if p['bot'])
results = []

def trimmed(recording, flight_ticks):
    """Keeps one second before the pin is pulled until one second after the release.

    The recording ends at the landing, so clicks later than the flight time before its end are not the throw."""
    F = recording['frames']
    step = lambda f, pressed: any(x['button'] & 1 and x['pressed'] == pressed for x in f['subticks'])
    release = max((k for k, f in enumerate(F[:len(F) - flight_ticks]) if step(f, False)), default=None)
    if release is None: return None
    press = max((k for k in range(release + 1) if step(F[k], True)), default=0)
    start = max(0, press - 64)
    return dict(position=F[start]['position'], angles=[F[start]['pitch'], F[start]['yaw']], frames=F[start:release + 64])

for i, l in enumerate(LINEUPS, 1):
    who = dict(player=me['id'])
    kind = 'JUMP THROW (hold left click, jump, release in the air)' if l['jumpThrow'] else 'STANDING THROW (left click, do not jump)'
    for attempt in range(3):
        cmd(cmd='teleport', position=l['position'], angles=l['angles'][:2], **who); cmd(cmd='give', item='smoke', **who)
        time.sleep(.5)
        say(f"{i}/{len(LINEUPS)} {l['name']}: {kind}. You already aim correctly, do not move the mouse.")
        n = len(events()); cmd(cmd='record_start', **who)
        e = wait(n, ['throw.landed'], 120, lambda e: e['data']['player'] and not e['data']['player']['bot'])
        cmd(cmd='record_stop'); r = wait(n, ['record.stopped'], 5)
        if not e: say('No throw seen.'); break
        d = e['data']; dist = math.dist(d['landing'], l['destination'])
        jumped = not d['player']['onGround']
        turned = max(abs(a - b) for a, b in zip(d['player']['angles'], l['angles']))
        ok = jumped == l['jumpThrow'] and turned < 0.5
        say(f"Landed {dist:.0f} units from the target (allowed {l['threshold']:.0f}).")
        if ok or attempt == 2: break
        say('The view moved or the throw type was different. Once more, please.')
    if not e: continue
    row = dict(name=l['name'], jumpThrow=l['jumpThrow'], human=d, humanDistance=dist, turned=turned, asInstructed=ok)
    recording = trimmed(r['data']['recording'], d['ticks']) if r else None
    if recording:
        n = len(events()); cmd(cmd='give', player=bot, item='smoke'); time.sleep(1.2)
        cmd(cmd='load_recording', recording=recording); cmd(cmd='replay', player=bot)
        b = wait(n, ['throw.landed'], 25, lambda e: e['data']['player'] and e['data']['player']['bot'])
        if b:
            row.update(bot=b['data'], botDistance=math.dist(b['data']['landing'], l['destination']), botVsHuman=math.dist(b['data']['landing'], d['landing']))
            say(f"The bot repeated your input and landed {row['botVsHuman']:.1f} units from your throw.")
        else: say('The bot did not throw.')
    results.append(row)
    (HERE / 'data/guided-results.json').write_text(json.dumps(results, indent=1))
say('Done, thank you! You can leave the server.')
for r in results:
    print(r['name'], 'as instructed', r['asInstructed'], '| human', round(r['humanDistance'], 1), '| bot', round(r.get('botDistance', -1), 1),
          '| bot vs human', round(r.get('botVsHuman', -1), 1), '| turned', round(r['turned'], 2))
