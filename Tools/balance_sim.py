# HOMEBOUND 진행 시뮬레이션 (대략): 현재 Balance/GameState 규칙을 옮겨 회차별 클리어 시간을 잰다
import math, sys, json

P = dict(
    goal_mul=[1, 12, 40, 320],
    cost_mul=[1, 60, 800, 16000],
    hard=[1.0, 1.8, 2.8, 4.0],
    base_yield=lambda run: 3.0 * run,
    cargo_g=1.5, refine_g=1.45, collect_pl=0.25,
    cost_scale=0.65,
)
if len(sys.argv) > 1: P.update(json.loads(sys.argv[1]))

B, G, V, L = 0, 1, 2, 3
ORE_MUL = [1.0, 1.5, 2.0, 3.0]
ORE_HARD = [1.3, 1.5, 2.1, 2.8]
STAGE = [(0, 200), (1, 1200), (2, 3000), (3, 600)]
# name: (tierOre, tierCost0, growth, maxLevel, infinite, minExp, runCostMul)
UP = {
 'Engine':  ([B,B,G,G,V,V,L,L], 10, 1.3, 8, False, 0, None),
 'Scanner': ([B,B,G,G,V,V,L,L], 15, 1.3, 16, False, 0, None),
 'Deep':    ([G,G,G,V,V,V,L,L], 60, 1.3, 20, False, 0, None),
 'Signal':  ([G,G,G,V,V,V,L,L], 60, 1.3, 20, False, 3, None),
 'Mining':  ([B,B,G,G,V,V,L,L], 25, 1.5, 16, False, 0, [1, 3]),
 'Cargo':   ([B,B,G,G,V,V,L,L], 30, 1.5, 12, True, 0, None),
 'Refine':  ([G,G,V,V,V,L,L,L], 60, 1.55, 8, True, 0, None),
 'Drill':   ([G,G,V,V,L,L,L,L], 80, 1.45, 20, False, 0, None),
 'Evolve':  ([B,G,V,V,L,L,L,L], 100, 1.3, 12, False, 0, None),
 'Collect': ([B,B,G,G,V,V,L,L], 40, 1.55, 8, True, 0, None),
 'Drone':   ([V,L], 80, 1.3, 2, False, 0, None),
}
EVO_CAP = [4, 8, 12]

def run_cap(run): return 8 if run <= 1 else 16 if run == 2 else 20 + 4 * (run - 3)
def tier_ore(t, lv):
    if lv < 8: return t[min(lv, len(t) - 1)]
    if lv < 16: return ((lv - 8) // 2) % 4
    return (lv - 16) % 4

class S: pass

def max_now(s, k):
    if k == 'Evolve': return EVO_CAP[min(s.run, 3) - 1]
    t, c0, g, mx, inf, me, rcm = UP[k]
    if k == 'Drone': return 2
    cap = run_cap(s.run)
    return cap if inf else min(mx, cap)

def is_open(s, k): return UP[k][5] <= s.run

def cost(s, k):
    t, c0, g, mx, inf, me, rcm = UP[k]
    lv = s.lv[k]
    late = run_cap(me - 1) if me > 1 else 0
    lc = lv + late
    ore = tier_ore(t, lc) if lc < 8 else 3
    cm = P['cost_mul'][min(s.run, len(P['cost_mul'])) - 1]
    c = c0 * ORE_MUL[ore] * g ** lc * P['cost_scale'] * cm
    if rcm: c *= rcm[min(s.run, len(rcm)) - 1]
    if s.run == 1 and (lv >= 8 or tier_ore(t, lv) >= 1): c *= 1.8
    return max(1, round(c)), tier_ore(t, lv)

def star_mul(s): return 1.03 ** s.star_total
def perk(s, i, per): return (1 + per) ** s.perks[i]
def reward(s, i, per): return (1 + per) ** s.rewards[i]
def milestone(lv): return 2 ** (lv // 10)

def yield_dep(s):
    return max(1, round(P['base_yield'](s.run) * (1 + s.lv['Mining']) * (1 + P['collect_pl'] * s.lv['Collect'])
                        * perk(s, 0, .25) * reward(s, 0, .15) * star_mul(s)))
def cargo_cap(s):
    lv = s.lv['Cargo']
    return round(30 * P['cargo_g'] ** lv * milestone(lv) * perk(s, 3, .2) * reward(s, 1, .25) * star_mul(s))
def refine(s):
    lv = s.lv['Refine']
    return P['refine_g'] ** lv * milestone(lv) * perk(s, 1, .25) * reward(s, 2, .15)
def mine_time(s, ore):
    ml = s.lv['Mining']
    t = max(0.25, 1.6 - 0.17 * min(ml, 8)) * 0.93 ** max(0, ml - 8) * 0.9 ** s.rewards[5]
    t = max(0.03, t)
    run = s.run
    h = P['hard'][run - 1] if run <= len(P['hard']) else P['hard'][-1] + 1.2 * (run - len(P['hard']))
    return t * ORE_HARD[ore] * h
def speed(s): return 6 + 2 * min(s.lv['Engine'], 8)
def drill_amt(s):
    lv = s.lv['Drill']
    if lv < 1: return 0
    exp = P['goal_mul'][min(s.run, 4) - 1]
    return max(1, round(3 * 1.45 ** (lv - 1) * milestone(lv) * perk(s, 2, .5) * reward(s, 3, .3) * star_mul(s) * exp))
def drill_int(s): return max(4, 15 - 1.5 * (max(1, s.lv['Drill']) - 1))

PRIO = ['Mining', 'Collect', 'Cargo', 'Refine', 'Drone', 'Engine', 'Evolve', 'Drill', 'Scanner', 'Deep', 'Signal']

def unlocked(s, p): return p == 0 or s.lv['Evolve'] >= p

def buy_all(s):
    bought = True
    while bought:
        bought = False
        for k in PRIO:
            if not is_open(s, k) or s.lv[k] >= max_now(s, k): continue
            if k == 'Deep' and s.lv['Scanner'] < 4: continue
            if k == 'Signal' and s.lv['Scanner'] < 2: continue
            c, o = cost(s, k)
            if s.wh[o] >= c:
                s.wh[o] -= c; s.lv[k] += 1; bought = True
                if k == 'Evolve':
                    s.rewards[[0, 1, 0, 2, 0, 5][s.lv[k] % 6]] += 1

def stage_goal(s, i): return round(STAGE[i][1] * P['goal_mul'][min(s.run, 4) - 1])

def cur_stage(s):
    for i, (o, a) in enumerate(STAGE):
        if i == 0 and not s.bases[0]: return 0
        if i == 3:
            if not (all(s.bases) and s.mined[3] >= stage_goal(s, 3)): return 3
        elif s.mined[o] < stage_goal(s, i): return i
    return 4

def blocked_ore(s):
    # 가장 먼저 사고 싶은데 모자란 강화의 광물
    for k in PRIO:
        if not is_open(s, k) or s.lv[k] >= max_now(s, k): continue
        c, o = cost(s, k)
        if s.wh[o] < c and unlocked(s, o): return o
    return None

def simulate_run(s, limit=4 * 3600):
    t = 0.0; trip = 0; drone_ready = 0.0; planet = 0
    s.mined = [0] * 4; s.wh = [0] * 4
    log = {}
    while t < limit:
        st = cur_stage(s)
        if st >= 4: break
        # 다음 행성이 잠겨 있으면 강화 광물부터
        need_p = min(st, 3)
        trip += 1
        if unlocked(s, need_p) and (trip % 2 == 1 or blocked_ore(s) is None):
            ore = need_p
        else:
            ore = blocked_ore(s)
            if ore is None: ore = max(p for p in range(4) if unlocked(s, p))
        if ore != planet: t += 12; planet = ore   # 행성 이동
        y = yield_dep(s); cap = cargo_cap(s)
        n = max(1, math.ceil(cap / y))
        per = mine_time(s, ore) + 11.0 / speed(s) + 0.6
        if s.lv['Signal'] >= 1: per *= 0.6   # 광역 채굴 (대략)
        dt = n * per
        amt = n * y
        s.mined[ore] += amt
        # 기지 건설
        if not s.bases[ore]: s.bases[ore] = True; amt -= 5
        # 제출: 드론이면 기다림만, 아니면 걸어서
        if s.lv['Drone'] >= 1:
            cd = 30 if s.lv['Drone'] == 1 else 10
            wait = max(0, drone_ready - (t + dt)); dt += wait + 1; drone_ready = t + dt + cd
        else:
            dt += 50.0 / speed(s) * 2 + 3
        s.wh[ore] += round(amt * refine(s))
        # 시추
        if s.lv['Drill'] >= 1:
            k = dt / drill_int(s) * drill_amt(s)
            for p in range(4):
                if s.bases[p]: s.wh[p] += k
        t += dt
        buy_all(s)
        for i in range(4):
            if i not in log and cur_stage(s) > i: log[i] = round(t / 60, 1)
    return t, log

def new_game():
    s = S(); s.run = 1
    s.lv = {k: 0 for k in UP}; s.lv['Engine'] = 1; s.lv['Scanner'] = 1
    s.rewards = [0] * 7; s.perks = [0] * 4; s.star = 0; s.star_total = 0
    s.bases = [False] * 4
    return s

def finish(s):
    v = sum(s.mined[k] * (k + 1) for k in range(4))
    g = max(1, math.floor(5 * math.log10(1 + v)))
    s.star += g; s.star_total += g
    # 연구: 싼 것부터
    while True:
        costs = [round(b * gr ** s.perks[i]) for i, (b, gr) in enumerate([(2, 1.6), (2, 1.6), (3, 1.7), (2, 1.6)])]
        i = min(range(4), key=lambda j: costs[j])
        if s.star < costs[i]: break
        s.star -= costs[i]; s.perks[i] += 1
    s.run += 1
    return g

s = new_game()
total = 0
for r in range(1, 4):
    t, log = simulate_run(s)
    total += t
    print(f"{r}회차: {t/60:5.1f}분  단계 끝={log}  레벨={ {k: v for k, v in s.lv.items() if v} }  1회 채굴량={yield_dep(s)} 화물={cargo_cap(s)} 정제x{refine(s):.1f}")
    g = finish(s)
print(f"합계 {total/60:.1f}분")
