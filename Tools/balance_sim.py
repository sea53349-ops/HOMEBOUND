# HOMEBOUND 진행 시뮬레이션 (대략): 현재 Balance/GameState 규칙을 옮겨 회차별 클리어 시간을 잰다
#   회차 배율(목표·비용 ExpeditionGoalMul/ExpeditionCostMul), Lv8부터 비용 성장 ×HighLevelCostGrowth,
#   Lv8을 넘은 정제·시추 성장 완화, 광물 변환(3:1, 위 광물 행성이 열린 뒤).
#   단계 광물은 목표를 채우면 그만 캔다. 채굴은 누르고만 있기, 이동 속도는 엔진 레벨로만 정해진다. 재해는 넣지 않았다.
#   오프라인 보상(게임을 끈 동안 시추 생산 50%, 최대 2시간)은 넣지 않았다: 숙련 플레이어가 쉬지 않고 이어 하는 시간이다.
# 강화 갈림길: 회차마다 '다음 기지/탐사선 강화'를 1·2·3번째 살 때 둘 중 하나를 고른다 (그 회차 동안 유지, 다음 회차에 초기화)
#   1 운반: A 화물 용량 ×1.5            / B 드론 재사용 대기 ×0.5
#   2 채굴: A 매장지 채굴량 ×1.3         / B 광역 채굴을 1·2회차에도 열고 범위 ×1.3
#   3 수익: A 기지 직접 제출 정제 ×1.6   / B 시추량 ×1.8, 드론 운반량 ×1.8
#   고르는 법은 세 글자 (예: "ABA"). 빈 문자열이면 갈림길 없음 (갈림길을 넣기 전 규칙)
# 쓰는 법: python balance_sim.py                  기본 구매 순서, 기본 갈림길
#          python balance_sim.py orders           구매 순서 4가지(채굴 팔 / 정제 / 기지 강화 / 시추 먼저)를 모두
#          python balance_sim.py forks            구매 순서 4가지 × 갈림길(없음 / AAA / BBB / 섞기)을 표로
#          python balance_sim.py '{"conv": 0}'    값을 바꿔서 (JSON). 예: '{"forks": "BBB"}', '{"goal_mul": [1, 140, 2000, 13600]}'
#          python balance_sim.py forks '{...}'    표 모드에도 JSON을 같이 줄 수 있다
# 강화 사이 간격: 최장 = 아무것도 사지 못한 가장 긴 시간, 중앙 = 구매 시점 사이 간격의 중앙값 (같은 순간에 산 것은 한 번으로 센다)
import math, sys, json, statistics

P = dict(
    goal_mul=[1, 140, 1700, 13600],   # Balance.ExpeditionGoalMul
    cost_mul=[1, 70, 1100, 8800],     # Balance.ExpeditionCostMul
    stage=[200, 1200, 3000, 600],     # Balance.Stages[].oreAmount
    hard=[1.0, 1.8, 2.8, 4.0],
    base_yield=lambda run: 3.0 * run,
    cargo_g=1.5, refine_g=1.45, collect_pl=0.25,
    cost_scale=0.65,
    high_from=8,        # Balance.HighLevelFrom
    high_cost=1.35,     # Balance.HighLevelCostGrowth
    refine_hi=1.15,     # Balance.RefineGrowthHigh
    drill_g=1.45,       # Balance.DrillGrowth
    drill_hi=1.2,       # Balance.DrillGrowthHigh
    conv=3,             # Balance.ConvertRatio (0 = 변환 없음)
    conv_from=1,        # Balance.ConvertFromRun
    runs=3,
    forks='ABA',        # 갈림길 기본 선택 (섞기)
    area_per=0.6,       # 광역 채굴이 있을 때 매장지 하나의 시간 배율 (대략)
    area_fork=0.85,     # 갈림길 2B(범위 ×1.3)로 시간 배율에 더 곱한다 (대략: 범위 넓이 ×1.69 중 일부만 시간에 효과)
    up={},              # 강화 표 덮어쓰기: {"Refine": [tierCost0, growth, runCostMul]} (runCostMul은 null 가능)
)
ORDERS = {
    '채굴 팔 먼저': ['Mining', 'Collect', 'Cargo', 'Refine', 'Drone', 'Engine', 'Evolve', 'Drill', 'Scanner', 'Deep', 'Signal'],
    '정제 먼저':    ['Refine', 'Evolve', 'Cargo', 'Signal', 'Mining', 'Collect', 'Drone', 'Drill', 'Engine', 'Scanner', 'Deep'],
    '기지 강화 먼저': ['Evolve', 'Drone', 'Signal', 'Cargo', 'Collect', 'Mining', 'Refine', 'Engine', 'Drill', 'Scanner', 'Deep'],
    '시추 먼저':    ['Drill', 'Refine', 'Evolve', 'Drone', 'Cargo', 'Mining', 'Collect', 'Signal', 'Engine', 'Scanner', 'Deep'],
}
FORK_POLICIES = {'없음': '', 'AAA': 'AAA', 'BBB': 'BBB', '섞기 ABA': 'ABA', '섞기 BAB': 'BAB'}
MODE = sys.argv[1] if len(sys.argv) > 1 and sys.argv[1] in ('orders', 'forks') else None
for a in sys.argv[1:]:
    if a not in ('orders', 'forks'): P.update(json.loads(a))

B, G, V, L = 0, 1, 2, 3
ORE_MUL = [1.0, 1.5, 2.0, 3.0]
ORE_HARD = [1.3, 1.5, 2.1, 2.8]
# name: (tierOre, tierCost0, growth, maxLevel, infinite, minExp, runCostMul)
UP = {
 'Engine':  ([B,B,G,G,V,V,L,L], 10, 1.3, 8, False, 0, None),
 'Scanner': ([B,B,G,G,V,V,L,L], 15, 1.3, 16, False, 0, None),
 'Deep':    ([G,G,G,V,V,V,L,L], 60, 1.3, 20, False, 0, None),
 'Signal':  ([G,G,G,V,V,V,L,L], 60, 1.3, 20, False, 3, None),
 'Mining':  ([B,B,G,G,V,V,L,L], 25, 1.5, 16, False, 0, [1, 1.5]),
 'Cargo':   ([B,B,G,G,V,V,L,L], 30, 1.5, 12, True, 0, None),
 'Refine':  ([G,G,V,V,V,L,L,L], 60, 1.55, 8, True, 0, None),
 'Drill':   ([G,G,V,V,L,L,L,L], 80, 1.45, 20, False, 0, None),
 'Evolve':  ([B,G,V,V,L,L,L,L], 100, 1.3, 12, False, 0, None),
 'Collect': ([B,B,G,G,V,V,L,L], 40, 1.55, 8, True, 0, None),
 'Drone':   ([V,L], 80, 1.3, 2, False, 0, None),
}
for k, v in P['up'].items():
    t = list(UP[k]); t[1] = v[0]; t[2] = v[1]
    if len(v) > 2: t[6] = v[2]
    UP[k] = tuple(t)
EVO_CAP = [4, 8, 12]

def run_cap(run): return 8 if run <= 1 else 16 if run == 2 else 20 + 4 * (run - 3)
def tier_ore(t, lv):
    if lv < 8: return t[min(lv, len(t) - 1)]
    if lv < 16: return ((lv - 8) // 2) % 4
    return (lv - 16) % 4

class S: pass

def fork(s, i): return s.fork[i]   # 'A' / 'B' / None (아직 안 골랐다)

def max_now(s, k):
    if k == 'Evolve': return EVO_CAP[min(s.run, 3) - 1]
    t, c0, g, mx, inf, me, rcm = UP[k]
    if k == 'Drone': return 2
    cap = run_cap(s.run)
    return cap if inf else min(mx, cap)

def is_open(s, k):
    if k == 'Signal' and fork(s, 1) == 'B': return True   # 갈림길 2B: 광역 채굴을 1·2회차에도 연다
    return UP[k][5] <= s.run

def cost_curve(g, lv):
    f = P['high_from']
    return g ** min(lv, f) * (g * P['high_cost']) ** max(0, lv - f)

def cost(s, k):
    t, c0, g, mx, inf, me, rcm = UP[k]
    lv = s.lv[k]
    ore = tier_ore(t, lv) if lv < 8 else 3
    cm = P['cost_mul'][min(s.run, len(P['cost_mul'])) - 1]
    c = c0 * ORE_MUL[ore] * cost_curve(g, lv) * P['cost_scale'] * cm
    if rcm: c *= rcm[min(s.run, len(rcm)) - 1]
    if s.run == 1 and (lv >= 8 or tier_ore(t, lv) >= 1): c *= 1.8
    return max(1, round(c)), tier_ore(t, lv)

def star_mul(s): return 1.03 ** s.star_total
def perk(s, i, per): return (1 + per) ** s.perks[i]
def reward(s, i, per): return (1 + per) ** s.rewards[i]
def milestone(lv): return 2 ** (lv // 10)

def yield_dep(s):
    f = 1.3 if fork(s, 1) == 'A' else 1.0
    return max(1, round(P['base_yield'](s.run) * (1 + s.lv['Mining']) * (1 + P['collect_pl'] * s.lv['Collect'])
                        * perk(s, 0, .25) * reward(s, 0, .15) * star_mul(s) * f))
def cargo_cap(s):
    lv = s.lv['Cargo']
    f = 1.5 if fork(s, 0) == 'A' else 1.0
    return round(30 * P['cargo_g'] ** lv * milestone(lv) * perk(s, 3, .2) * reward(s, 1, .25) * star_mul(s) * f)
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
    fk = 1.8 if fork(s, 2) == 'B' else 1.0
    return max(1, round(3 * P['drill_g'] ** min(lv - 1, f - 1) * P['drill_hi'] ** max(0, lv - f) * milestone(lv)
                        * perk(s, 2, .5) * reward(s, 3, .3) * star_mul(s) * exp * fk))
def drill_int(s): return max(4, 15 - 1.5 * (max(1, s.lv['Drill']) - 1))

PRIO = ORDERS['채굴 팔 먼저']
FORKS = P['forks']

def unlocked(s, p): return p == 0 or s.lv['Evolve'] >= p

def buyable(s, k):
    if not is_open(s, k) or s.lv[k] >= max_now(s, k): return False
    if k == 'Deep' and s.lv['Scanner'] < 4: return False
    if k == 'Signal' and s.lv['Scanner'] < 2: return False
    return True

def buy_all(s, t):
    bought = True
    while bought:
        bought = False
        for k in PRIO:
            if not buyable(s, k): continue
            c, o = cost(s, k)
            if s.wh[o] >= c:
                s.wh[o] -= c; s.lv[k] += 1; bought = True; s.buys += 1
                s.buy_t.append(t); s.buy_k.append(k); s.run_buys[k] = s.run_buys.get(k, 0) + 1
                if k == 'Evolve':
                    s.rewards[[0, 1, 0, 2, 0, 5][s.lv[k] % 6]] += 1
                    n = s.run_buys[k] - 1
                    if n < 3 and n < len(FORKS): s.fork[n] = FORKS[n]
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

def stage_goal(s, i): return round(P['stage'][i] * P['goal_mul'][min(s.run, 4) - 1])

def cur_stage(s):
    for i in range(4):
        if i == 0 and not s.bases[0]: return 0
        if i == 3:
            if not (all(s.bases) and s.mined[3] >= stage_goal(s, 3)): return 3
        elif s.mined[i] < stage_goal(s, i): return i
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
    s.fork = [None] * 3; s.run_buys = {}; s.buy_t = []; s.buy_k = []; s.done_t = None
    start_lv = dict(s.lv)
    could = {k for k in UP if s.lv[k] < max_now(s, k)}   # 회차 시작 때 아직 더 올릴 수 있던 강화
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
        if s.lv['Signal'] >= 1 and is_open(s, 'Signal'):   # 광역 채굴 (대략)
            per *= P['area_per'] * (P['area_fork'] if fork(s, 1) == 'B' else 1.0)
        dt = n * per
        amt = n * y
        s.mined[ore] += amt
        # 기지 건설
        if not s.bases[ore]: s.bases[ore] = True; amt -= 5
        # 제출: 드론(기다림) 또는 걸어서 기지에 직접. 시간당 얻는 양이 많은 쪽을 고른다 (갈림길 3A는 직접 제출, 3B는 드론이 유리)
        walk = 50.0 / speed(s) * 2 + 3
        g_walk = 1.6 if fork(s, 2) == 'A' else 1.0
        use_drone = False
        if s.lv['Drone'] >= 1:
            cd = (30 if s.lv['Drone'] == 1 else 10) * (0.5 if fork(s, 0) == 'B' else 1.0)
            wait = max(0, drone_ready - (t + dt)) + 1
            g_drone = 1.8 if fork(s, 2) == 'B' else 1.0
            use_drone = g_drone / (dt + wait) >= g_walk / (dt + walk)
        if use_drone:
            dt += wait; drone_ready = t + dt + cd; mul = g_drone
        else:
            dt += walk; mul = g_walk
        s.wh[ore] += round(amt * refine(s) * mul)
        # 시추
        if s.lv['Drill'] >= 1:
            k = dt / drill_int(s) * drill_amt(s)
            for p in range(4):
                if s.bases[p]: s.wh[p] += k
        t += dt
        buy_all(s, t)
        if s.done_t is None and not any(buyable(s, k) for k in UP): s.done_t = t   # 이번 회차에 더 살 강화가 없다
        for i in range(4):
            if i not in log and cur_stage(s) > i: log[i] = round(t / 60, 1)
    # 강화 사이 간격: 같은 순간에 몰아 산 것은 한 번으로 친다 (제출 한 번에 여러 개를 사는 일이 많다)
    #   이번 회차 강화를 다 산 뒤의 시간은 빼고 센다
    times = sorted(set([0.0] + s.buy_t + [t if s.done_t is None else s.done_t]))
    gaps = [b - a for a, b in zip(times, times[1:])]
    s.gap_max = max(gaps); s.gap_med = statistics.median(gaps) if gaps else 0
    s.never = sorted(k for k in could if s.lv[k] == start_lv[k] and is_open(s, k))
    return t, log

def new_game():
    s = S(); s.run = 1
    s.lv = {k: 0 for k in UP}; s.lv['Engine'] = 1; s.lv['Scanner'] = 1
    s.rewards = [0] * 7; s.perks = [0] * 4; s.star = 0; s.star_total = 0
    s.bases = [False] * 4; s.fork = [None] * 3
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

def play(prio, forks, verbose=True):
    global PRIO, FORKS
    PRIO = prio; FORKS = forks
    s = new_game()
    total = 0; rows = []
    for r in range(1, P['runs'] + 1):
        t, log = simulate_run(s)
        total += t
        rows.append((t / 60, s.buys, s.gap_max, s.gap_med, s.never))
        if verbose:
            print(f"  {r}회차: {t/60:5.1f}분  강화 {s.buys}번  간격 최장 {s.gap_max:4.0f}초 중앙 {s.gap_med:3.0f}초  갈림길={''.join(f or '-' for f in s.fork)}"
                  f"  단계 끝={log}")
            print(f"         레벨={ {k: v for k, v in s.lv.items() if v} }  1회 채굴량={yield_dep(s)} 화물={cargo_cap(s)} 정제x{refine(s):.1f}"
                  + (f"  안 산 강화={s.never}" if s.never else "")
                  + (f"  다 산 시각={s.done_t/60:.1f}분" if s.done_t is not None else ""))
            if P.get('trace'):   # '{"trace": 1}': 강화를 산 시각(분)과 이름
                print('         ' + ' '.join(f"{tt/60:.1f}:{k}" for tt, k in zip(s.buy_t, s.buy_k)))
        finish(s)
    if verbose: print(f"  합계 {total/60:.1f}분")
    return rows, total / 60

if MODE == 'orders':
    for name, prio in ORDERS.items():
        print(f"== 구매 순서: {name}  (갈림길 {FORKS or '없음'})")
        play(prio, FORKS)
elif MODE == 'forks':
    print("구매 순서      갈림길     | 1회차 분/강화/최장/중앙 | 2회차 분/강화/최장/중앙 | 3회차 분/강화/최장/중앙 | 합계 | 안 산 강화(회차)")
    for name, prio in ORDERS.items():
        for fname, fk in FORK_POLICIES.items():
            rows, tot = play(prio, fk, verbose=False)
            cells = ' | '.join(f"{m:4.1f} {b:2d} {gx:3.0f}s {gm:2.0f}s" for m, b, gx, gm, nv in rows)
            nev = '; '.join(f"{i+1}:{','.join(r[4])}" for i, r in enumerate(rows) if r[4])
            print(f"{name:10s} {fname:8s} | {cells} | {tot:4.1f} | {nev}")
else:
    play(P.get('prio', PRIO), FORKS)
