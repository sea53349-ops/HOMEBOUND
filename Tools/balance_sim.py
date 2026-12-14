# HOMEBOUND 진행 시뮬레이션 (대략): 현재 Balance/GameState 규칙을 옮겨 회차별 클리어 시간을 잰다
# 2026-12-14 경제 재설계 반영: 회차 배율(목표 ×20/×400, 비용 ×15/×400), Lv8부터 비용 성장 ×1.35,
#   Lv8을 넘은 정제(×1.15)·시추(×1.2) 성장 완화, 늦은 기술(광역 채굴) 가산 없앰, 광물 변환(3:1, 위 광물 행성이 열린 뒤).
#   단계 광물은 목표를 채우면 그만 캔다 (예전에는 화물칸을 늘 가득 채워 큰 화물칸에서 시간이 실제보다 짧게 나왔다).
#   2026-12-15: 화물 무게(실을수록 느려짐)와 채굴 타이밍 고리를 게임에서 빼서 여기서도 뺐다
#   (채굴은 다시 누르고만 있기, 이동 속도는 엔진 레벨로만 정해진다). 재해는 넣지 않았다.
# 쓰는 법: python balance_sim.py                  기본 구매 순서
#          python balance_sim.py orders           구매 순서 4가지(채굴 팔 / 정제 / 기지 강화 / 시추 먼저)를 모두
#          python balance_sim.py '{"conv": 0}'    값을 바꿔서 (JSON)
import math, sys, json

P = dict(
    goal_mul=[1, 20, 400, 3200],
    cost_mul=[1, 15, 400, 3200],
    hard=[1.0, 1.8, 2.8, 4.0],
    base_yield=lambda run: 3.0 * run,
    cargo_g=1.5, refine_g=1.45, collect_pl=0.25,
    cost_scale=0.65,
    high_from=8,        # Balance.HighLevelFrom
    high_cost=1.35,     # Balance.HighLevelCostGrowth
    refine_hi=1.15,     # Balance.RefineGrowthHigh
    drill_hi=1.2,       # Balance.DrillGrowthHigh
    conv=3,             # Balance.ConvertRatio (0 = 변환 없음)
    conv_from=1,        # Balance.ConvertFromRun
    runs=3,
)
ORDERS = {
    '채굴 팔 먼저': ['Mining', 'Collect', 'Cargo', 'Refine', 'Drone', 'Engine', 'Evolve', 'Drill', 'Scanner', 'Deep', 'Signal'],
    '정제 먼저':    ['Refine', 'Evolve', 'Cargo', 'Signal', 'Mining', 'Collect', 'Drone', 'Drill', 'Engine', 'Scanner', 'Deep'],
    '기지 강화 먼저': ['Evolve', 'Drone', 'Signal', 'Cargo', 'Collect', 'Mining', 'Refine', 'Engine', 'Drill', 'Scanner', 'Deep'],
    '시추 먼저':    ['Drill', 'Refine', 'Evolve', 'Drone', 'Cargo', 'Mining', 'Collect', 'Signal', 'Engine', 'Scanner', 'Deep'],
}
MODE_ORDERS = len(sys.argv) > 1 and sys.argv[1] == 'orders'
if len(sys.argv) > 1 and not MODE_ORDERS: P.update(json.loads(sys.argv[1]))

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

def cost_curve(g, lv):
    f = P['high_from']
    return g ** min(lv, f) * (g * P['high_cost']) ** max(0, lv - f)

def cost(s, k):
    t, c0, g, mx, inf, me, rcm = UP[k]
    lv = s.lv[k]
    ore = tier_ore(t, lv) if lv < 8 else 3
    cm = P['cost_mul'][min(s.run, len(P['cost_mul'])) - 1]
    c = c0 * ORE_MUL[ore] * cost_curve(g, lv) * P['cost_scale'] * cm
    if k == 'Mining' and 'mining_rcm' in P: rcm = P['mining_rcm']   # 채굴 팔 회차별 비용 배율 (Balance.Upgrades runCostMul)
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
    lv = s.lv['Refine']; f = P['high_from']
    return P['refine_g'] ** min(lv, f) * P['refine_hi'] ** max(0, lv - f) * milestone(lv) * perk(s, 1, .25) * reward(s, 2, .15)
def mine_time(s, ore):
    ml = s.lv['Mining']
    t = max(0.25, 1.6 - 0.17 * min(ml, 8)) * 0.93 ** max(0, ml - 8) * 0.9 ** s.rewards[5]
    t = max(0.03, t)
    run = s.run
    h = P['hard'][run - 1] if run <= len(P['hard']) else P['hard'][-1] + 1.2 * (run - len(P['hard']))
    return t * ORE_HARD[ore] * h
def speed(s): return 6 + 2 * min(s.lv['Engine'], 8)
def drill_amt(s):
    lv = s.lv['Drill']; f = P['high_from']
    if lv < 1: return 0
    exp = P['goal_mul'][min(s.run, 4) - 1]
    return max(1, round(3 * 1.45 ** min(lv - 1, f - 1) * P['drill_hi'] ** max(0, lv - f) * milestone(lv)
                        * perk(s, 2, .5) * reward(s, 3, .3) * star_mul(s) * exp))
def drill_int(s): return max(4, 15 - 1.5 * (max(1, s.lv['Drill']) - 1))

PRIO = ORDERS['채굴 팔 먼저']

def unlocked(s, p): return p == 0 or s.lv['Evolve'] >= p

def buyable(s, k):
    if not is_open(s, k) or s.lv[k] >= max_now(s, k): return False
    if k == 'Deep' and s.lv['Scanner'] < 4: return False
    if k == 'Signal' and s.lv['Scanner'] < 2: return False
    return True

def buy_all(s):
    bought = True
    while bought:
        bought = False
        for k in PRIO:
            if not buyable(s, k): continue
            c, o = cost(s, k)
            if s.wh[o] >= c:
                s.wh[o] -= c; s.lv[k] += 1; bought = True; s.buys += 1
                if k == 'Evolve':
                    s.rewards[[0, 1, 0, 2, 0, 5][s.lv[k] % 6]] += 1
        if not bought and convert(s): bought = True

def convert(s):
    # 광물 변환 (GameState.Convert): 막힌 강화가 위 광물을 원하면, 아래 광물에서 다른 강화가 쓸 몫을 남기고 모자란 만큼 바꾼다
    r = P['conv']
    if r <= 0 or s.run < P['conv_from']: return False
    need = {}
    for k in PRIO:
        if not buyable(s, k): continue
        c, o = cost(s, k)
        need.setdefault(o, []).append(c)
    did = False
    for o in (3, 2, 1):
        if o not in need or not unlocked(s, o): continue
        want = min(need[o]) - s.wh[o]
        if want <= 0: continue
        src = o - 1
        spare = s.wh[src] - max(need.get(src, [0]))
        if spare < r * want: continue
        s.wh[src] -= r * want; s.wh[o] += want; did = True
    return did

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
        if not buyable(s, k): continue
        c, o = cost(s, k)
        if s.wh[o] < c and unlocked(s, o): return o
    return None

def simulate_run(s, limit=4 * 3600):
    t = 0.0; trip = 0; drone_ready = 0.0; planet = 0
    s.mined = [0] * 4; s.wh = [0] * 4; s.buys = 0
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
        if ore == need_p:   # 단계 광물은 목표를 채우면 거기서 멈춘다
            n = max(1, min(n, math.ceil(max(1, stage_goal(s, st) - s.mined[ore]) / y)))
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

def play(prio):
    global PRIO
    PRIO = prio
    s = new_game()
    total = 0
    for r in range(1, P['runs'] + 1):
        t, log = simulate_run(s)
        total += t
        print(f"  {r}회차: {t/60:5.1f}분  강화 {s.buys}번  단계 끝={log}  레벨={ {k: v for k, v in s.lv.items() if v} }  1회 채굴량={yield_dep(s)} 화물={cargo_cap(s)} 정제x{refine(s):.1f}")
        finish(s)
    print(f"  합계 {total/60:.1f}분")

if MODE_ORDERS:
    for name, prio in ORDERS.items():
        print(f"== 구매 순서: {name}")
        play(prio)
else:
    play(P.get('prio', PRIO))
