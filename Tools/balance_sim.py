# HOMEBOUND 진행 시뮬레이션 v2 (대략): 현재 Balance/GameState 규칙을 옮겨 회차별 클리어 시간을 잰다
#   예전 판은 Backup_Code/balance_sim_v1_2026-12-15.py
#
# 숙련 플레이어 기준이다. 실제 첫 플레이는 이 시간의 약 1.5배로 본다 (길 찾기·안내 읽기·실수·재해 적응).
#   1.5배는 아직 가정이다: 실제 한 판의 GameLog로 'calibrate' 모드를 돌려 실측 배율로 바꾼다 (아래 쓰는 법)
#   목표(사용자): 1회차 > 2회차 > 3회차, 세 회차 합계 숙련 38~50분 (실제 약 60~75분)
#
# 옮긴 규칙
#   - 비용: 1레벨 비용 × 광물 배율 × 성장률^Lv × 0.65 × 회차 비용 배율. Lv8부터 성장률 ×HighLevelCostGrowth,
#     HighLevelUntil 레벨부터(무한 모드 구간)는 다시 원래 성장률 (GameState.CostCurve)
#   - 비용 광물 (Balance.CostOreFor): 기지/탐사선 강화는 단계 번호로 파랑→노랑→보라 순환 (1·4·7 파랑, 2·5·8 노랑, 3·6·9 보라).
#     나머지는 Lv1~8 시작 광물부터 용암까지 계단, Lv9~16은 2레벨마다 파랑→노랑→보라→용암, Lv17부터 1레벨마다.
#     아직 못 가는 행성의 광물이면 열린 가장 높은 광물로 낸다 (clamp)
#   - 시추: 지금 서 있는 행성의 기지만 그 행성 광물을 쌓는다 (Drill.cs). 비행 중에는 쌓지 않는다
#   - 갈림길 (고르는 법 다섯 글자: 나르는·캐는·버는·스캔·재해 방식. 'C'는 2회차부터 세 번째 카드, 1회차에는 'A'로 친다)
#     뜨는 때: 회차의 기지/탐사선 강화 1번째 나르는·스캔, 2번째 캐는·재해, 3번째 버는 (GameState.ForkStep).
#     무한 모드는 세 장 중 두 장만 나오므로 고른 카드가 빠진 회차에는 다음 글자 카드를 고른다
#       나르는: A 큰 화물칸 ×1.5 / B 궤도 수송(떠날 때 자동 보관에도 정제) / C 자동 전송(가득 차면 일부를 정제 없이 창고로)
#       캐는:   A 깊은 채굴 ×1.3 / B 빠른 채굴 시간 ×0.7 / C 재생 채굴(재생 시간 ×0.5 → 주변 매장지가 덜 줄어든다)
#       버는:   A 현장 정제(직접 제출 ×1.7) / B 무인 기지(시추·드론 운반 ×1.45) / C 만선 정제(90% 넘게 채워 직접 제출하면 ×2)
#       스캔:   A 집중 스캔 / B 넓은 스캔 / C 메아리 스캔 (찾는 시간 배율만, 대략)
#       재해:   A 회피 반응 / B 방호막 / C 폭풍 채굴 (재해 기대 손실·채굴량만, 대략)
#   - 재해 (대략, Balance.Hazard.cs): 주기 = 간격 80초 × 회차 간격 배율(1/0.85/0.75) + 경고 10초 + 지속 20.5초 × 회차 지속 배율(1/1.1/1.2).
#     숙련자가 맞는 횟수 × 잃는 비율을 실은 화물에 기대값으로 뺀다(유성 10%·번개 5%·분출 20%, 재해 대응 갈림길별 배율).
#     맞는 횟수는 회차마다 × 지속/원 간격 배율 × 원 크기 배율 × (1 + 연쇄 확률 × 0.5), 겹침(확률 + 보장 횟수로 실제 빈도)은
#     원이 1.6배 드문 다른 재해 하나를 더한다. 눈보라는 걸음·채굴 ×0.6. 모든 재해에 재해 매장지 2곳 ×2(운석·서리·충전·분출), 3회차부터 희귀 매장지 1곳 ×3.
#     경고부터 끝까지 드론이 뜨지 못한다(기지에 숨어 기다리면 재사용이 그만큼 늘어 이득이 없어 숙련자는 그냥 캔다고 본다)
#   - 회차 보상 (Balance.Meta.cs): 기본은 연구 1레벨 거저. P['relics']=[1회차 끝, 2회차 끝]에 유물 번호를 주면 그 회차에 유물
#     0 선견(갈림길 한 번 먼저) 1 보급 상자(첫 기지 강화 비용) 2 확장 모듈(화물칸 +1Lv) 3 방호 부표(피해 3번 막음)
#     4 두 갈래(캐는 방식 두 장) 5 지름길 항로(1단계 면제·2단계 ×0.75) 6 데이터 코어(데이터 ×1.25) 7 과적 허가(화물 ×1.5, 손실 ×1.5)
#   - 이동·탐색: 매장지 하나마다 걸음 11m/속도 × 스캔 배율 × 고갈 배율(최근 재생 시간 동안 캔 수 / 주변 60곳),
#     행성 이동 12초(탐사선까지 걷기 + 비행 3.4초 + 착륙), 기지까지 왕복 50m×2
#   - 연구: 항성 데이터로 싼 것부터 (채굴·정제·시추·화물·정밀 착륙), 회차 보상으로 연구 1레벨 거저 (차례로)
#     정밀 착륙: 행성에 내리면 2곳/Lv이 바로 보여 처음 그만큼의 찾는 시간을 줄인다
#   - 채굴 (2026-12-15): 광물 하나 = 1.6초 ÷ (1.1^채굴 팔 × 2^도구 단계) × 광물 단단함 × 회차 단단함 (Balance.MinePower·OreHardness·RunHardness).
#     숙련자는 지금 단계 광물이 arm_react타(0.5초에 한 번)를 넘으면 구매 순서와 상관없이 채굴 팔부터 산다 (단단해진 뒤 생긴 반응)
#     엔진은 최대 Lv16·레벨당 +1m/s·비용 성장 1.14·1회차 최대 Lv16
#     예전 규칙으로 돌리기: '{"mine_rule":"old","hard":[1,1.8,2.8,4],"hard_free":null,"ore_hard":[1.3,1.5,2.1,2.8],"yield_run":null,
#       "arm_react":0,"eng_max":8,"eng_step":2,"eng_growth":1.3,"eng_cap_mul":1,"cost_mul":[1,30,160,450]}'
# 빠진 것: 오프라인 보상(꺼 둠), 광역 채굴의 정확한 범위(매장지 시간 ×area_per로 대략), 재해 대응 갈림길의 개별 효과
#
# 쓰는 법: python -I -X utf8 Tools/balance_sim.py                   기본 구매 순서·갈림길로 3회차
#          ... balance_sim.py forks                                  구매 순서 4가지 × 갈림길 5가지 표 (통과 기준 표시)
#          ... balance_sim.py slots                                  갈림길 칸별 비교 (다른 칸은 고정, 그 칸만 바꿔 합계 시간)
#          ... balance_sim.py free                                   무한 모드 4~12회차 (구매 순서 4가지)
#          ... balance_sim.py relics                                 유물 8종 vs 연구 +1 (20조합 평균, 회차·합계 시간 차이)
#          ... balance_sim.py calibrate [로그 경로] '{"idle_cap":120}' 실제 GameLog의 '강화 구매:' 시각으로 실측 배율 (경로를 빼면 기본 game_log.txt)
#          ... balance_sim.py '{"runs": 7}'                          값을 바꿔서 (JSON). 표 모드와 같이 줄 수 있다
# 강화 사이 간격: 최장 = 아무것도 사지 못한 가장 긴 시간, 중앙 = 구매 시점 사이 간격의 중앙값 (같은 순간에 산 것은 한 번으로 센다)
# 몰림 = 아무 60초 안에 산 강화 수의 최대. 4단계(용암) = 3단계 끝에서 4단계 끝까지 (누적 채굴량이라 3단계에 캔 용암도 센다)
# trace 2 + trace_run N: N회차의 나들이마다 광물·매장지 수·받은 양·산 것을 찍는다
import math, sys, json, statistics

P = dict(
    goal_mul=[1, 17, 200, 800],       # Balance.ExpeditionGoalMul (예전 1/14/200/800, 그 전 1/18/120/1000)
    catchup=1,                        # Balance.CatchUpCost: 앞 회차에 안 산 레벨은 그 회차 비용 배율로 (0 = 예전 규칙)
    final_run_mul=[1, 2, 2],          # Balance.FinalStageGoalRunMul (마지막 용암 단계만, 표를 넘은 회차는 1)
    cost_mul=[0.9, 30, 160, 450],     # Balance.ExpeditionCostMul (예전 1/30/160/450, 그 전 1/20/130/700)
    stage=[200, 1200, 1600, 1500],    # Balance.Stages[].oreAmount (예전 200/1200/3000/600)
    free_stage=[4, 1.3, 1, 1],        # Balance.FreeRunStageMul (무한 모드 단계별 목표 배율)
    hard=[1, 4, 16, 48],              # Balance.RunHardness (예전 1/1.8/2.8/4.0). 표를 넘은 회차는 hard_free배씩
    hard_free=1.46,                   # Balance.RunHardnessFreeGrowth (None = 예전 규칙: 회차마다 +1.2)
    ore_hard=[1.3, 1.8, 2.6, 3.6],    # Balance.OreHardness (파랑·노랑·보라·용암, 예전 1.3/1.5/2.1/2.8)
    mine_rule='tool',                 # 'old' 예전 채굴 시간 / 'tool' 새 규칙 (Balance.MinePower: 레벨마다 ×mine_g, 새 도구마다 ×mine_tool)
    mine_g=1.1, mine_tool=2.0,        # Balance.MineLevelGrowth, Balance.MineToolBoost
    arm_react=5,                      # 숙련자 반응: 지금 단계 광물 하나가 이 타격 수(0.5초마다 한 번)보다 많으면 채굴 팔을 맨 앞에 산다 (0 = 끔)
    eng_max=16, eng_step=1.0, eng_growth=1.14, eng_cap_mul=2,   # 엔진: 최대 레벨, 레벨당 m/s, 비용 성장률, 회차 최대 배율(Balance.RunLevelCapFor). 예전 8 / 2.0 / 1.3 / 1
    base_yield_per_run=3.0,           # Balance.BaseYield (회차마다 +3)
    yield_run=[3, 10, 14],                   # Balance.BaseYieldByRun 표 (None = 회차 × base_yield_per_run). 표를 넘으면 회차마다 +base_yield_per_run
    cargo_g=1.5, refine_g=1.45, collect_pl=0.25,
    cost_scale=0.65,
    run1_gold=1.8,      # Balance.Run1GoldPlusCostMul
    high_from=8,        # Balance.HighLevelFrom
    high_cost=1.1,      # Balance.HighLevelCostGrowth
    high_until=20,      # Balance.HighLevelUntil (이 레벨부터는 ×high_cost를 빼고 원래 성장률)
    refine_hi=1.15,     # Balance.RefineGrowthHigh
    drill_g=1.45,       # Balance.DrillGrowth
    drill_hi=1.2,       # Balance.DrillGrowthHigh
    drill_base=5,       # Balance.DrillBase
    drill_local=1,      # 1: 지금 행성 기지만 생산 (새 규칙) / 0: 기지 있는 모든 행성 (예전)
    ore_rule='cycle',   # 'cycle' 새 비용 광물 규칙 / 'table' 예전 tierOre 표
    clamp=1,            # 1: 못 가는 행성의 광물이면 열린 가장 높은 광물로
    conv=3,             # Balance.ConvertRatio (0 = 변환 없음)
    conv_from=1,        # Balance.ConvertFromRun
    runs=3,
    forks='ABABA',      # 갈림길 기본 선택 (다섯 글자): 나르는·캐는·버는·스캔·재해
    area_per=0.6,       # 광역 채굴이 있을 때 매장지 하나의 시간 배율 (대략)
    up={},              # 강화 표 덮어쓰기: {"Refine": [tierCost0, growth, runCostMul]}
    evo_cost=100,       # Balance.EvolveCosts[0]
    evo_cap=[3, 6, 9],  # Balance.EvolveCapByRun
    evo_free=3,         # Balance.EvolveFreeStep
    free_goal=5.2,      # Balance.FreeRunGoalGrowth
    free_goal_step=1.08, # Balance.FreeRunGoalStep: 무한 모드 k번째 회차의 목표 성장 = free_goal × step^(k-1) (항성 데이터가 회차마다 더 많이 쌓이는 만큼)
    free_cost=2.5,      # Balance.FreeRunCostGrowth
    mining_max=24,      # 채굴 팔 목표 레벨 (도구 다섯째 단계)
    mining_inf=1,       # 1: 채굴 팔도 무한 강화 (무한 모드에서 회차 최대 +4를 따른다)
    fork_cargo=1.5, fork_deep=1.3, fork_fast=0.7, fork_submit=1.7, fork_auto=1.45,   # Balance.Fork*
    fork_share=0.5,     # Balance.ForkAutoSendShare
    fork_auto_refine=0.5,   # Balance.ForkAutoSendRefine: 자동 전송분이 받는 정제 효과의 몫
    fork_full=2.0, fork_full_share=0.75,     # Balance.ForkFullSubmitMul, ForkFullShare (만선 정제)
    fork_storm=1.6, fork_storm_loss=1.5,     # Balance.ForkStormYieldMul, ForkStormLossMul (폭풍 채굴)
    fork_regrow=0.5,    # Balance.ForkRegrowMul
    auto_fills=2,       # 자동 전송: 한 번 나갈 때 가득 차서 보내는 횟수 (숙련자가 그만큼 더 캐고 돌아온다)
    scan_mul={'A': 0.93, 'B': 0.9, 'C': 0.9, None: 1.0},   # 스캔 갈림길의 찾는 시간 배율 (대략)
    hazards=1,          # 재해 기대 손실·보너스
    regrow=120.0,       # Balance.DepositRegrowSeconds
    hop=12.0,           # 행성 이동 (초)
    walk=11.0,          # 매장지 사이 걸음 (m)
    near=60.0,          # 기지 주변에서 걷기 좋은 매장지 수 (고갈 배율)
    trace=0,
    ore_off=0,
)
ORDERS = {
    '채굴 팔 먼저': ['Mining', 'Collect', 'Cargo', 'Refine', 'Drone', 'Engine', 'Evolve', 'Drill', 'Scanner', 'Deep', 'Signal'],
    '정제 먼저':    ['Refine', 'Evolve', 'Cargo', 'Signal', 'Mining', 'Collect', 'Drone', 'Drill', 'Engine', 'Scanner', 'Deep'],
    '기지 강화 먼저': ['Evolve', 'Drone', 'Signal', 'Cargo', 'Collect', 'Mining', 'Refine', 'Engine', 'Drill', 'Scanner', 'Deep'],
    '시추 먼저':    ['Drill', 'Refine', 'Evolve', 'Drone', 'Cargo', 'Mining', 'Collect', 'Signal', 'Engine', 'Scanner', 'Deep'],
}
FORK_POLICIES = {'AAAAA': 'AAAAA', 'BBBBB': 'BBBBB', 'CCCCC': 'CCCCC', '섞기 ABABA': 'ABABA', '섞기 BCABC': 'BCABC'}
MODES = ('orders', 'forks', 'slots', 'free', 'relics', 'calibrate')
MODE = next((a for a in sys.argv[1:] if a in MODES), None)
CAL_PATH = None
for a in sys.argv[1:]:
    if a in MODES: continue
    if MODE == 'calibrate' and CAL_PATH is None and not a.lstrip().startswith('{'): CAL_PATH = a; continue
    P.update(json.loads(a))

B, G, V, L = 0, 1, 2, 3
ORE_MUL = [1.0, 1.5, 2.0, 3.0]       # Balance.OreCostMul
ORE_HARD = P['ore_hard']
# name: (예전 tierOre, 시작 광물, tierCost0, growth, maxLevel, infinite, minExp, runCostMul)
UP = {
 'Engine':  ([B,B,G,G,V,V,L,L], B, 10, P['eng_growth'], P['eng_max'], False, 0, None),
 'Scanner': ([B,B,G,G,V,V,L,L], B, 15, 1.3, 16, False, 0, None),
 'Deep':    ([G,G,G,V,V,V,L,L], G, 60, 1.3, 20, False, 0, None),
 'Signal':  ([G,G,G,V,V,V,L,L], G, 60, 1.6, 20, False, 3, [1, 1, 9]),
 'Mining':  ([B,B,G,G,V,V,L,L], B, 20, 1.4, P['mining_max'], bool(P['mining_inf']), 0, None),
 'Cargo':   ([B,B,G,G,V,V,L,L], B, 30, 1.5, 12, True, 0, None),
 'Refine':  ([G,G,V,V,V,L,L,L], G, 120, 1.55, 8, True, 0, None),
 'Drill':   ([G,G,V,V,L,L,L,L], G, 80, 1.45, 20, False, 0, None),
 'Evolve':  ([B,G,V,V,L,L,L,L], B, P['evo_cost'], 1.3, 999, False, 0, [1, 1, 2]),
 'Collect': ([B,B,G,G,V,V,L,L], B, 40, 1.55, 8, True, 0, None),
 'Drone':   ([V,L], V, 80, 1.3, 2, False, 0, None),
}
for k, v in P['up'].items():
    t = list(UP[k]); t[2] = v[0]; t[3] = v[1]
    if len(v) > 2: t[7] = v[2]
    UP[k] = tuple(t)
def scale(tab, grow, run):   # GameState.ExpScale / CostExpScaleAt: 표를 넘으면 회차마다 grow배
    return tab[min(run, len(tab)) - 1] * grow ** max(0, run - len(tab))
def goal_scale(run):
    k = max(0, run - len(P['goal_mul']))
    return scale(P['goal_mul'], P['free_goal'], run) * P['free_goal_step'] ** (k * (k - 1) / 2)
def cost_scale(run): return scale(P['cost_mul'], P['free_cost'], run)
def evo_cap(run):
    t = P['evo_cap']
    return t[min(run, len(t)) - 1] + P['evo_free'] * max(0, run - len(t))
def run_cap(run): return 8 if run <= 1 else 16 if run == 2 else 20 + 4 * (run - 3)

def tier_ore_old(t, lv):
    if lv < 8: return t[min(lv, len(t) - 1)]
    if lv < 16: return ((lv - 8) // 2) % 4
    return (lv - 16) % 4

def cost_ore_raw(k, lv):   # Balance.CostOreFor (clamp 전)
    t, s, c0, g, mx, inf, me, rcm = UP[k]
    if P['ore_rule'] == 'table': return tier_ore_old(t, lv)
    if k == 'Evolve': return lv % 3
    if lv < 8:
        n = min(8, mx)
        return min(3, s + lv * (4 - s) // n)
    if lv < 16: return (lv - 8) // 2
    if P['ore_off'] == 1: return (lv - 16 + s) % 4                       # 시험: Lv17부터 시작 광물만큼 밀기
    if P['ore_off'] == 2: return (lv - 16 + ORE_OFF.get(k, 0)) % 4       # 시험: 강화마다 다른 자리에서 순환
    return (lv - 16) % 4

ORE_OFF = {'Mining': 0, 'Cargo': 1, 'Refine': 2, 'Collect': 3, 'Drill': 1, 'Deep': 2, 'Signal': 3, 'Scanner': 0, 'Engine': 0}

class S: pass

def top_ore(s): return max(p for p in range(4) if unlocked(s, p))
def cost_ore(s, k, lv=None):
    o = cost_ore_raw(k, s.lv[k] if lv is None else lv)
    return min(o, top_ore(s)) if P['clamp'] else o

def max_now(s, k):
    if k == 'Evolve': return evo_cap(s.run)
    t, st, c0, g, mx, inf, me, rcm = UP[k]
    if k == 'Drone': return 2
    cap = run_cap(s.run) * (P['eng_cap_mul'] if k == 'Engine' else 1)   # Balance.RunLevelCapFor
    return cap if inf else min(mx, cap)

def is_open(s, k): return UP[k][6] <= s.run

def cost_curve(g, lv):
    f, u = P['high_from'], max(P['high_from'], P['high_until'])
    return g ** min(lv, f) * (g * P['high_cost']) ** max(0, min(lv, u) - f) * g ** max(0, lv - u)

def cost_run(s, k, lv):   # Balance.CatchUpCost: 앞 회차 최대 레벨에 못 미친 레벨은 그 레벨이 속한 회차의 비용 배율로 산다 (따라잡기)
    if not P.get('catchup') or k in ('Evolve', 'Drone'): return s.run
    m = P['eng_cap_mul'] if k == 'Engine' else 1
    r = max(1, UP[k][6])   # 늦게 열리는 기술은 열린 회차부터 센다
    while r < s.run and lv >= run_cap(r) * m: r += 1
    return r
def cost(s, k):
    t, st, c0, g, mx, inf, me, rcm = UP[k]
    lv = s.lv[k]
    raw = cost_ore_raw(k, lv)
    o = cost_ore(s, k)
    mo = raw if P['ore_rule'] != 'table' else (raw if lv < 8 else 3)
    c = c0 * ORE_MUL[mo] * cost_curve(g, lv) * P['cost_scale'] * cost_scale(cost_run(s, k, lv))
    if rcm: c *= rcm[min(s.run, len(rcm)) - 1]
    if s.run == 1 and (raw >= 1 or (P['ore_rule'] == 'table' and lv >= 8)): c *= P['run1_gold']
    if o < raw: c *= max(1, P['conv']) ** (raw - o)   # 못 가는 행성의 광물 대신 아래 광물로: 변환 비율만큼 더 낸다 (Balance.ConvertRatio)
    return max(1, round(c)), o

def star_mul(s): return 1.03 ** s.star_total
def perk(s, i, per): return (1 + per) ** s.perks[i]
def milestone(lv): return 2 ** (lv // 10)

def fork(s, slot):   # 이번 회차에 고른 카드 ('A'/'B'/'C' 또는 None)
    return s.fork[slot]
def has_fork(s, slot, c):   # 이 카드 효과가 붙었는지 (유물 '두 갈래': 캐는 방식은 두 장, GameState.ForkIs)
    return s.fork[slot] == c or (slot == 1 and s.twin == c)

def base_yield(run):
    t = P['yield_run']
    if not t: return P['base_yield_per_run'] * run
    return t[run - 1] if run <= len(t) else t[-1] + P['base_yield_per_run'] * (run - len(t))
def yield_dep(s):
    f = P['fork_deep'] if has_fork(s, 1, 'A') else 1.0
    return max(1, round(base_yield(s.run) * (1 + s.lv['Mining']) * (1 + P['collect_pl'] * s.lv['Collect'])
                        * perk(s, 0, .25) * star_mul(s) * f))
def cargo_cap(s):
    lv = s.lv['Cargo']
    f = P['fork_cargo'] if has_fork(s, 0, 'A') else 1.0
    o = RELIC_OVERLOAD_CARGO if s.relic == 7 else 1.0   # 유물 '과적 허가'
    return round(30 * P['cargo_g'] ** lv * milestone(lv) * perk(s, 3, .2) * star_mul(s) * f * o)
def refine(s):
    lv = s.lv['Refine']; f = P['high_from']
    return P['refine_g'] ** min(lv, f) * P['refine_hi'] ** max(0, lv - f) * milestone(lv) * perk(s, 1, .25)
def hardness(run):   # Balance.RunHardnessAt
    h = P['hard']
    if run <= len(h): return h[run - 1]
    return h[-1] * P['hard_free'] ** (run - len(h)) if P['hard_free'] else h[-1] + 1.2 * (run - len(h))
TOOL_AT = [0, 6, 12, 18, 24]   # Balance.MiningTools minLevel
def mine_power(ml):   # Balance.MinePower: 채굴 팔 레벨마다 ×mine_g, 새 도구(Lv6·12·18·24)마다 ×mine_tool
    return P['mine_g'] ** ml * P['mine_tool'] ** (sum(1 for x in TOOL_AT if ml >= x) - 1)
def mine_base(s):   # GameState.MineTime (광물 단단함을 곱하기 전)
    ml = s.lv['Mining']
    if P['mine_rule'] == 'tool':
        t = 1.6 / mine_power(ml)
        if has_fork(s, 1, 'B'): t *= P['fork_fast']
        return t
    t = max(0.25, 1.6 - 0.17 * min(ml, 8)) * 0.93 ** max(0, ml - 8)
    if has_fork(s, 1, 'B'): t *= P['fork_fast']
    return max(0.03, t)
def mine_time(s, ore): return mine_base(s) * ORE_HARD[ore] * hardness(s.run)
def speed(s): return 6 + P['eng_step'] * min(s.lv['Engine'], P['eng_max'])
def drill_amt(s):
    lv = s.lv['Drill']; f = P['high_from']
    if lv < 1: return 0
    fk = P['fork_auto'] if has_fork(s, 2, 'B') else 1.0
    return max(1, round(P['drill_base'] * P['drill_g'] ** min(lv - 1, f - 1) * P['drill_hi'] ** max(0, lv - f) * milestone(lv)
                        * perk(s, 2, .5) * star_mul(s) * cost_scale(s.run) * fk))
def drill_int(s): return max(4, 15 - 1.5 * (max(1, s.lv['Drill']) - 1))

PRIO = ORDERS['채굴 팔 먼저']
FORKS = P['forks']

def unlocked(s, p): return p == 0 or s.lv['Evolve'] >= p

def buyable(s, k):
    if not is_open(s, k) or s.lv[k] >= max_now(s, k): return False
    if k == 'Deep' and s.lv['Scanner'] < 4: return False
    if k == 'Signal' and s.lv['Scanner'] < 2: return False
    return True

GAME_SLOT = [0, 1, 2, 4, 3]   # 시뮬 칸(나르는·캐는·버는·스캔·재해) → 게임 갈림길 번호 (Balance.ForkHaul … ForkScan)
def pick_fork(s, slot):
    c = FORKS[slot] if slot < len(FORKS) else None
    if c == 'C' and s.run < 2: c = 'A'   # 세 번째 카드는 2회차부터 (Balance.ForkThirdFromRun)
    if c and s.run > 3:   # 무한 모드: 세 장 중 두 장만 나온다. 빠지는 카드 = (회차 + 갈림길) % 3 + 1 (GameState.ForkOfferedAt)
        out = 'ABC'[(s.run + GAME_SLOT[slot]) % 3]
        if c == out: c = 'ABC'[('ABC'.index(c) + 1) % 3]
    s.fork[slot] = c
    if slot == 1 and s.relic == 4 and c:   # 유물 '두 갈래': 캐는 방식 한 장 더 (다음 글자, 1회차 규칙상 C는 2회차부터)
        c2 = 'ABC'[('ABC'.index(c) + 1) % (3 if s.run >= 2 else 2)]
        s.twin = c2 if c2 != c else None

FORK_STEP = {0: (0, 3), 1: (1, 4), 2: (2,)}
def prio_now(s):
    # 단단한 광물을 오래 두드리게 되면 숙련자는 구매 순서와 상관없이 채굴 팔부터 산다 (P['arm_react'])
    if P['arm_react'] and 'Mining' in PRIO:
        o = min(min(cur_stage(s), 3), top_ore(s))
        if mine_time(s, o) / 0.5 > P['arm_react']: return ['Mining'] + [k for k in PRIO if k != 'Mining']
    return PRIO
def buy_all(s, t):
    bought = True
    while bought:
        bought = False
        for k in prio_now(s):
            if not buyable(s, k): continue
            c, o = cost(s, k)
            if s.wh[o] >= c:
                s.wh[o] -= c; s.lv[k] += 1; bought = True; s.buys += 1
                s.buy_t.append(t); s.buy_k.append(k); s.run_buys[k] = s.run_buys.get(k, 0) + 1
                if k == 'Evolve':   # 회차 1번째 강화: 나르는·스캔, 2번째: 캐는·재해, 3번째: 버는 (GameState.ForkStep)
                    n = s.run_buys[k] - 1 + (1 if s.relic == 0 else 0)   # 유물 '선견': 한 번 먼저 (GameState.ForkStepShift)
                    for slot in FORK_STEP.get(n, ()): pick_fork(s, slot)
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

def stage_goal(s, i):
    m = P['free_stage'][i] if s.run > len(P['goal_mul']) else 1
    if s.relic == 5 and i < len(RELIC_SHORTCUT): m *= RELIC_SHORTCUT[i]   # 유물 '지름길 항로'
    if i == 3 and s.run <= len(P['final_run_mul']): m *= P['final_run_mul'][s.run - 1]   # 마지막(용암) 단계 회차 배율
    return round(P['stage'][i] * goal_scale(s.run) * m)

def cur_stage(s):
    for i in range(4):
        if i == 0 and not s.bases[0]: return 0
        if i == 3:
            if not (all(s.bases) and s.mined[3] >= stage_goal(s, 3)): return 3
        elif s.mined[i] < stage_goal(s, i): return i
    return 4

def blocked_ore(s):
    for k in PRIO:
        if not buyable(s, k): continue
        c, o = cost(s, k)
        if s.wh[o] < c and unlocked(s, o): return o
    return None

def choose_ore(s, trip):
    st = cur_stage(s)
    need_p = min(st, 3)
    if unlocked(s, need_p) and (trip % 2 == 1 or blocked_ore(s) is None): return need_p
    o = blocked_ore(s)
    return top_ore(s) if o is None else o

# 재해 (Balance.Hazard*): 행성(=광물 번호)별 숙련자 기대치. hits = 재해 한 번에 맞는 횟수, loss = 한 번에 잃는 비율
HZ = {0: (0.6, 0.10), 1: (0.0, 0.0), 2: (0.6, 0.05), 3: (0.4, 0.20)}
# 회차별 변주 (Balance.Hazard.cs, 칸: 1회차, 2회차, 3회차 이상)
HZ_GAP_MUL = [1.0, 0.85, 0.75]; HZ_DUR_MUL = [1.0, 1.1, 1.2]; HZ_INT_MUL = [1.0, 0.8, 0.7]; HZ_RAD_MUL = [1.0, 1.1, 1.2]
HZ_BONUS_N = 2; HZ_BONUS_MUL = 2.0   # 재해 매장지 (Balance.HazardBonusCount·HazardBonusYieldMul): 모든 재해에 2곳, 채굴량 ×2
HZ_OVERLAP = [0.0, 0.12, 0.3]; HZ_PITY = [0, 5, 3]; HZ_CHAIN = [0.0, 0.3, 0.3]; HZ_OVERLAP_INT = 1.6
def hz_run(run):
    # 한 회차의 재해 주기(초), 재해 한 번에 맞는 횟수 배율, 겹침으로 생기는 다른 재해의 기대 손실(재해 한 번당)
    i = min(max(run, 1), 3) - 1
    cyc = 80.0 * HZ_GAP_MUL[i] + 10.0 + 20.5 * HZ_DUR_MUL[i]        # 간격 60~100초 + 경고 10초 + 지속 20~25초
    c, k = HZ_OVERLAP[i], HZ_PITY[i]                                  # 겹침 확률 + 보장(k번 연달아 없으면 다음은 반드시)
    rate = 0.0 if c <= 0 else (c / (1 - (1 - c) ** (k + 1)) if k > 0 else c)
    # 원이 잦고(간격 배율) 크고(반지름) 오래가며(지속), 원이 터진 뒤 연쇄 원이 한 번 더 올 수 있다 (피하는 중이라 절반만 맞는다고 본다)
    hit_mul = HZ_DUR_MUL[i] / HZ_INT_MUL[i] * HZ_RAD_MUL[i] * (1 + HZ_CHAIN[i] * 0.5)
    over = rate / HZ_OVERLAP_INT * hit_mul * 0.5 * 0.1                 # 겹친 다른 재해: 원이 1.6배 드물고, 평균 피해 (0.5회 × 10%)
    return cyc, hit_mul, over, 10.0 + 20.5 * HZ_DUR_MUL[i]

def simulate_run(s, limit=4 * 3600):
    t = 0.0; trip = 0; drone_ready = 0.0; planet = 0; landed_fresh = True
    s.mined = [0] * 4; s.wh = [0] * 4; s.buys = 0
    s.fork = [None] * 5; s.run_buys = {}; s.buy_t = []; s.buy_k = []; s.done_t = None
    s.twin = None; s.aegis = RELIC_AEGIS_HITS
    if s.relic == 0:   # 선견: 나르는·스캔 방식은 출발하자마자
        for slot in FORK_STEP[0]: pick_fork(s, slot)
    if s.relic == 1 and s.lv['Evolve'] < max_now(s, 'Evolve'):   # 보급 상자: 첫 기지/탐사선 강화 비용만큼 창고에
        c, o = cost(s, 'Evolve'); s.wh[o] += c
    if s.relic == 2 and s.lv['Cargo'] < max_now(s, 'Cargo'): s.lv['Cargo'] += 1   # 확장 모듈 (레벨은 남는다)
    s.recent = [0.0] * 4   # 행성별 최근 재생 시간 안에 캔 매장지 수 (고갈)
    start_lv = dict(s.lv)
    could = {k for k in UP if s.lv[k] < max_now(s, k)}
    log = {}
    while t < limit:
        st = cur_stage(s)
        if st >= 4: break
        trip += 1
        ore = choose_ore(s, trip)
        if ore != planet:
            t += P['hop']; planet = ore; landed_fresh = True
        y = yield_dep(s); cap = cargo_cap(s)
        auto = has_fork(s, 0, 'C')
        load = cap * (1 + P['auto_fills'] * P['fork_share']) if auto else cap   # 자동 전송: 가득 찰 때마다 일부를 보내고 더 캔다
        n = max(1, math.ceil(load / y))
        # 숙련자는 실은 화물(정제 뒤)로 그 광물의 다음 강화를 살 수 있으면 돌아간다 (단계 광물을 캐러 온 길도 같다)
        #   '만선 정제'는 90% 넘게 채워 와야 ×2라 일찍 돌아가지 않는다
        full = has_fork(s, 2, 'C')
        want = min((cost(s, k)[0] for k in PRIO if buyable(s, k) and cost(s, k)[1] == ore), default=0) - s.wh[ore]
        if want > 0 and not full: n = max(1, min(n, math.ceil(want / max(1.0, y * refine(s)))))
        if full: n = max(1, min(n, math.ceil(cap * P['fork_full_share'] / y)))   # 기준만큼 차면 바로 돌아간다
        if ore == min(st, 3):
            n = max(1, min(n, math.ceil(max(1, stage_goal(s, st) - s.mined[ore]) / y)))
        # 찾고 걷는 시간: 스캔 갈림길, 고갈(재생 시간 동안 캔 수), 크리스탈 숨김(2회차부터), 정밀 착륙
        regrow = P['regrow'] * (P['fork_regrow'] if has_fork(s, 1, 'C') else 1.0)
        mt = mine_time(s, ore) * (P['area_per'] if s.lv['Signal'] >= 1 and is_open(s, 'Signal') else 1.0)
        walk_one = P['walk'] / speed(s) * P['scan_mul'].get(fork(s, 3), 1.0)
        if ore == 2 and s.run >= 2 and fork(s, 3) != 'A': walk_one *= 1.15
        rate = 1.0 / (mt + walk_one + 0.6)
        deplete = 1 + min(3.0, rate * regrow / P['near'])
        per = mt + walk_one * deplete + 0.6
        dt = n * per
        if landed_fresh:   # 정밀 착륙: 처음 2곳/Lv은 찾지 않고 바로 간다
            dt -= min(n, 2 * s.perks[4]) * walk_one * deplete * 0.7
            landed_fresh = False
        amt = n * y
        hz_cyc, hz_hit, hz_over, hz_len = hz_run(s.run)
        hz_n = dt / hz_cyc if P['hazards'] else 0.0
        if P['hazards']:
            hits, lossf = HZ[ore]
            hits *= hz_hit
            # 유물 '방호 부표': 이번 회차 처음 RelicAegisHits번의 피해를 막는다 / '과적 허가': 잃는 양 ×1.5
            exp_hits = hz_n * (hits + (hz_over / 0.1 if hz_over else 0))
            shield = 1.0
            if s.relic == 3 and s.aegis > 0 and exp_hits > 0:
                blk = min(s.aegis, exp_hits); s.aegis -= blk; shield = 1 - blk / exp_hits
            if s.relic == 7: shield *= RELIC_OVERLOAD_LOSS
            # 재해 대응 갈림길: A 회피 반응(경고가 길어 덜 맞고, 가장자리에서 피하면 +5%) / B 방호막(잃는 양 절반, 안전 구역 2배)
            #   / C 폭풍 채굴(재해 중 채굴량 ×1.6, 잃는 양 ×1.5). 재해는 on-field 시간의 약 20/110
            hf = {None: 1.0, 'A': 0.6, 'B': 0.45, 'C': P['fork_storm_loss']}[fork(s, 4)]
            amt *= max(0.5, 1 - hz_n * (hits * lossf + hz_over) * 0.5 * hf * shield)   # 실은 화물 평균 절반
            if has_fork(s, 4, 'A') and hits: amt *= 1 + hz_n * 0.05 * 0.5   # 아슬아슬하게 피해 얻는 화물 (재해마다 대략 반 번)
            if has_fork(s, 4, 'C'): amt *= 1 + (P['fork_storm'] - 1) * min(1.0, hz_n * 20 / max(1.0, dt))   # 재해 중 캔 몫만
            if ore == 1 and has_fork(s, 4, 'A'): dt -= hz_n * (hz_len - 10) * 0.4 * 0.25   # 눈보라 감속 절반
            if ore == 1: dt += hz_n * (hz_len - 10) * 0.4 * 0.5                        # 눈보라: 느린 걸음 (×0.6, 걷는 몫 절반)
            if ore == 1:   # 눈보라 채굴 속도 ×0.6 (Balance.BlizzardMineMul): 진행 시간 중 캐는 몫만큼 늘어난다. '회피 반응'은 감속 절반(×0.8)
                mslow = (1 / 0.8 - 1) if has_fork(s, 4, 'A') else (1 / 0.6 - 1)
                dt += hz_n * (hz_len - 10) * (mt / per) * mslow
            amt += hz_n * HZ_BONUS_N * (HZ_BONUS_MUL - 1) * y   # 재해 매장지 (모든 재해): 2곳 ×2, 숙련자는 다 캔다고 본다
            if s.run >= 3: amt += hz_n * 2 * y                               # 희귀 매장지 1곳 ×3
        s.mined[ore] += n * y
        if not s.bases[ore]: s.bases[ore] = True; amt -= 5
        # 내리는 법: 걸어서 제출 / 드론 / (다음에 다른 행성으로 가면) 떠나며 자동 보관
        rf = refine(s)
        raw_auto = 0.0
        if auto and amt > cap: raw_auto = amt - cap; amt = cap
        walk = 50.0 / speed(s) * 2 + 3
        g_walk = rf * (P['fork_submit'] if has_fork(s, 2, 'A') else 1.0)
        if full and amt >= cap * P['fork_full_share']: g_walk *= P['fork_full']   # 만선 정제 (GameState.Submit)
        opts = [(g_walk, walk, 'walk')]
        if s.lv['Drone'] >= 1:
            cd = 30 if s.lv['Drone'] == 1 else 10
            hz_block = hz_len * hz_n if P['hazards'] else 0   # 경고~끝까지 드론이 못 뜬다 (기지에 숨어 기다리면 재사용이 그만큼 늘어 이득이 없다: Balance.DroneShelterExtra)
            wait = max(0, drone_ready - (t + dt)) + 1 + hz_block
            opts.append((rf * (P['fork_auto'] if has_fork(s, 2, 'B') else 1.0), wait, 'drone'))
        if choose_ore(s, trip + 1) != ore:   # 다음에 다른 행성으로 가면 떠나며 자동 보관 (궤도 수송이면 정제)
            opts.append((rf if has_fork(s, 0, 'B') else 1.0, 0.0, 'bank'))
        g, w, how = max(opts, key=lambda o: o[0] / (dt + o[1]))
        if how == 'drone': drone_ready = t + dt + w + (30 if s.lv['Drone'] == 1 else 10)
        dt += w
        s.wh[ore] += round(amt * g) + round(raw_auto * (1 + (rf - 1) * P['fork_auto_refine']))   # 자동 전송분: 정제 효과의 일부
        # 시추: 지금 행성 기지만 (새 규칙) / 모든 기지 (예전)
        if s.lv['Drill'] >= 1:
            k = dt / drill_int(s) * drill_amt(s)
            for p in range(4):
                if s.bases[p] and (p == ore or not P['drill_local']): s.wh[p] += k
        t += dt
        nb = s.buys
        buy_all(s, t)
        if P.get('trace', 0) >= 2 and s.run == P.get('trace_run', 3):
            print(f"      t={t/60:5.2f} ore={ore} n={n:3d} {how:5s} +{round(amt * g):.3g} 단계={st} 산 것={s.buy_k[nb - s.buys:] if s.buys > nb else ''}")
        if s.done_t is None and not any(buyable(s, k) for k in UP): s.done_t = t
        for i in range(4):
            if i not in log and cur_stage(s) > i: log[i] = round(t / 60, 1)
    times = sorted(set([0.0] + s.buy_t + [t if s.done_t is None else s.done_t]))
    gaps = [b - a for a, b in zip(times, times[1:])]
    s.gap_max = max(gaps); s.gap_med = statistics.median(gaps) if gaps else 0
    s.never = sorted(k for k in could if s.lv[k] == start_lv[k] and is_open(s, k))
    s.log = log
    bt = sorted(s.buy_t)
    s.burst = max((sum(1 for y in bt if x <= y < x + 60) for x in bt), default=0)   # 아무 60초 안에 산 강화 수의 최대 (몰림)
    s.st4 = (log[3] - log[2]) if 2 in log and 3 in log else 0.0                    # 4단계(용암)만의 길이 (분)
    return t, log

# 회차 보상 유물 (Balance.Meta.cs): 0 선견, 1 보급 상자, 2 확장 모듈, 3 방호 부표, 4 두 갈래, 5 지름길 항로, 6 데이터 코어, 7 과적 허가
RELIC_NAMES = ['선견', '보급 상자', '확장 모듈', '방호 부표', '두 갈래', '지름길 항로', '데이터 코어', '과적 허가']
RELIC_AEGIS_HITS = 3; RELIC_SHORTCUT = [0, 0.75]; RELIC_DATA = 1.25; RELIC_OVERLOAD_CARGO = 1.5; RELIC_OVERLOAD_LOSS = 1.5

PERKS = [(2, 1.6, 0), (2, 1.6, 0), (3, 1.7, 0), (2, 1.6, 0), (3, 1.8, 5)]   # Balance.Perks (baseCost, growth, maxLevel)

def new_game():
    s = S(); s.run = 1
    s.lv = {k: 0 for k in UP}; s.lv['Engine'] = 1; s.lv['Scanner'] = 1
    s.perks = [0] * 5; s.star = 0; s.star_total = 0
    s.bases = [False] * 4; s.fork = [None] * 5; s.relic = None; s.twin = None
    return s

def finish(s):
    v = sum(s.mined[k] * (k + 1) for k in range(4))
    g = max(1, math.floor(5 * math.log10(1 + v)))
    if s.relic == 6: g = math.floor(g * RELIC_DATA)   # 데이터 코어 (GameState.StarDataGain)
    s.star += g; s.star_total += g
    s.gain = g
    # 회차 보상: 연구 1레벨 거저 (차례로 채굴·정제·시추·화물) 또는 유물 (P['relics'][끝낸 회차-1], None이면 연구)
    rl = P.get('relics') or []
    s.relic = rl[s.run - 1] if s.run - 1 < len(rl) else None
    if s.relic is None: s.perks[(s.run - 1) % 4] += 1
    while True:
        costs = [round(b * gr ** s.perks[i]) if not (mx and s.perks[i] >= mx) else 10 ** 18 for i, (b, gr, mx) in enumerate(PERKS)]
        i = min(range(5), key=lambda j: costs[j])
        if s.star < costs[i]: break
        s.star -= costs[i]; s.perks[i] += 1
    s.run += 1
    return g

def play(prio, forks, verbose=True, runs=None):
    global PRIO, FORKS
    PRIO = prio; FORKS = forks
    s = new_game()
    total = 0; rows = []
    for r in range(1, (runs or P['runs']) + 1):
        t, log = simulate_run(s)
        total += t
        rows.append((t / 60, s.buys, s.gap_max, s.gap_med, s.never, log, ''.join(f or '-' for f in s.fork), s.burst, s.st4))
        if verbose:
            print(f"  {r}회차: {t/60:5.1f}분  강화 {s.buys}번  간격 최장 {s.gap_max:4.0f}초 중앙 {s.gap_med:3.0f}초  60초 최다 {s.burst}번  갈림길={rows[-1][6]}"
                  f"  단계 끝={log}")
            print(f"         레벨={ {k: v for k, v in s.lv.items() if v} }  1회 채굴량={yield_dep(s)} 화물={cargo_cap(s)} 정제x{refine(s):.1f}"
                  + (f"  안 산 강화={s.never}" if s.never else "")
                  + (f"  다 산 시각={s.done_t/60:.1f}분" if s.done_t is not None else ""))
            if P.get('trace'):
                print('         ' + ' '.join(f"{tt/60:.1f}:{k}" for tt, k in zip(s.buy_t, s.buy_k)))
        finish(s)
    if verbose: print(f"  합계 {total/60:.1f}분")
    return rows, total / 60

# 표 모드는 이동·걸음 가정을 조금씩 흔든 JITTER번의 평균을 쓴다: 한 번만 돌리면 구매 시점 문턱 때문에 갈림길 하나로 ±20%씩 튀었다
JITTER = [(h, w) for h in (11.0, 12.0, 13.0) for w in (10.5, 11.5)]
def play_avg(prio, forks, runs=None):
    keep = (P['hop'], P['walk'])
    res = []
    for h, w in (JITTER if P.get('jitter', 1) else [keep]):
        P['hop'], P['walk'] = h, w
        res.append(play(prio, forks, verbose=False, runs=runs))
    P['hop'], P['walk'] = keep
    n = len(res); rows = []
    for r in range(len(res[0][0])):
        col = [x[0][r] for x in res]
        rows.append((sum(c[0] for c in col) / n, round(sum(c[1] for c in col) / n), sum(c[2] for c in col) / n,
                     sum(c[3] for c in col) / n, col[0][4], col[0][5], col[0][6],
                     sum(c[7] for c in col) / n, sum(c[8] for c in col) / n))
    return rows, sum(x[1] for x in res) / n

if MODE == 'orders':
    for name, prio in ORDERS.items():
        print(f"== 구매 순서: {name}  (갈림길 {FORKS})")
        play(prio, FORKS)
elif MODE == 'forks':
    print("구매 순서      갈림길     | 1회차 분/강화/최장/중앙 | 2회차 | 3회차 | 합계 | 판정")
    bad = 0; tots = []; extra = []
    for name, prio in ORDERS.items():
        for fname, fk in FORK_POLICIES.items():
            rows, tot = play_avg(prio, fk)
            tots.append(tot)
            cells = ' | '.join(f"{m:4.1f} {b:2d} {gx:3.0f}s {gm:2.0f}s" for m, b, gx, gm, *_ in rows)
            # 2026-12-16: 용암 단계 배율 뒤 '정제 먼저'의 3회차가 2회차보다 조금 길 수 있다 (Balance.FinalStageGoalRunMul)
            ok = rows[0][0] > rows[1][0] and rows[2][0] <= rows[1][0] + 2.5 and max(r[2] for r in rows) <= 180
            bad += not ok
            nev = '; '.join(f"{i+1}:{','.join(r[4])}" for i, r in enumerate(rows) if r[4])
            extra.append(rows)
            print(f"{name:10s} {fname:9s} | {cells} | {tot:4.1f} | 몰림 {rows[2][7]:3.0f} 용암 {rows[0][8]:3.1f}/{rows[1][8]:3.1f}/{rows[2][8]:3.1f}분 | {'통과' if ok else '실패'} {nev}")
    print(f"통과 {len(tots) - bad}/{len(tots)}  합계 {min(tots):.1f}~{max(tots):.1f}분 (중앙 {statistics.median(tots):.1f})")
    for i in range(3):
        col = [r[i] for r in extra]
        print(f"  {i+1}회차 {min(c[0] for c in col):.1f}~{max(c[0] for c in col):.1f}분  최장 공백 {max(c[2] for c in col):.0f}초"
              f"  60초 최다 구매 {max(c[7] for c in col):.0f}번  4단계(용암) {min(c[8] for c in col):.1f}~{max(c[8] for c in col):.1f}분")
    print(f"  38분 미만 {sum(t < 38 for t in tots)}가지")
elif MODE == 'slots':
    base = P['forks']
    names = ['나르는', '캐는', '버는', '스캔', '재해']
    for name, prio in ORDERS.items():
        cells = []
        for slot in range(5):
            res = {}
            for c in 'ABC':
                fk = base[:slot] + c + base[slot + 1:]
                res[c] = play_avg(prio, fk)[1]
            best = min(res.values())
            cells.append(names[slot] + ' ' + ' '.join(f"{c}{v:.1f}" for c, v in res.items())
                         + f" (차 {100 * (max(res.values()) / best - 1):.0f}%)")
        print(f"{name:10s} | " + ' | '.join(cells))
elif MODE == 'free':
    runs = max(P['runs'], 12)
    for name, prio in ORDERS.items():
        rows, tot = play_avg(prio, FORKS, runs=runs)
        print(f"== {name}")
        for i, r in enumerate(rows[3:], start=4):
            print(f"  {i:2d}회차 {r[0]:5.1f}분 강화 {r[1]:3d}번 최장 {r[2]:4.0f}초 중앙 {r[3]:3.0f}초 1단계 {r[5].get(0, '-')}분")
elif MODE == 'relics':
    # 회차 보상: 연구 1레벨(기본) 대신 유물 하나를 골랐을 때. 1회차 끝에 고르면 2회차에, 2회차 끝에 고르면 3회차에 붙는다.
    #   값 = 그 회차 시간과 세 회차 합계의 차이 (분, 음수 = 빨라짐), 20조합 평균. 항성 데이터 차이도 적는다
    def avg_all(relics):
        P['relics'] = relics
        out = []
        for name, prio in ORDERS.items():
            for fname, fk in FORK_POLICIES.items():
                rows, tot = play_avg(prio, fk)
                out.append(([r[0] for r in rows], tot))
        P['relics'] = None
        n = len(out)
        return [sum(o[0][i] for o in out) / n for i in range(3)], sum(o[1] for o in out) / n
    base_runs, base_tot = avg_all(None)
    print(f"기준(연구 +1): 회차 {base_runs[0]:.1f}/{base_runs[1]:.1f}/{base_runs[2]:.1f}분 합계 {base_tot:.1f}분")
    print("유물          | 1회차 끝에 고름: 2회차 차이 · 합계 차이 | 2회차 끝에 고름: 3회차 차이 · 합계 차이")
    for r, nm in enumerate(RELIC_NAMES):
        a_runs, a_tot = avg_all([r, None])
        b_runs, b_tot = avg_all([None, r])
        print(f"{nm:8s}      | {a_runs[1] - base_runs[1]:+5.2f}분 · {a_tot - base_tot:+5.2f}분 | {b_runs[2] - base_runs[2]:+5.2f}분 · {b_tot - base_tot:+5.2f}분")
elif MODE == 'calibrate':
    # 실제 플레이 로그(GameLog: %USERPROFILE%/AppData/LocalLow/DefaultCompany/HOMEBOUND/game_log.txt)로 '실제 ÷ 숙련 시뮬' 배율을 잰다.
    #   필요한 줄: "강화 구매: <강화 이름> Lv<새 레벨> (<회차>회차)" (GameManager.Hud.BuyUpgrade, state.Buy 성공 직후)
    #   쓰는 줄: "=== 게임 시작", "종료 (Application.quitting)", "다음 탐사 출발: N회차", "탐사 완료", "오프닝 컷신 끝/건너뜀", "갈림길 선택: … → 카드"
    #   게임을 끈 사이(종료 ~ 다음 게임 시작)는 빼고, 한 줄과 다음 줄 사이가 idle_cap초를 넘으면 그만큼만 센다(자리 비움)
    import re, datetime
    NAME2KEY = {'엔진': 'Engine', '스캐너': 'Scanner', '심층 스캐너': 'Deep', '광역 채굴': 'Signal', '채굴 팔': 'Mining', '화물칸': 'Cargo',
                '정제 장치': 'Refine', '시추 설비': 'Drill', '다음 기지/탐사선 강화': 'Evolve', '채집 증폭': 'Collect', '드론': 'Drone'}
    CARD = {'큰 화물칸': (0, 'A'), '궤도 수송': (0, 'B'), '자동 전송': (0, 'C'), '깊은 채굴': (1, 'A'), '빠른 채굴': (1, 'B'), '재생 채굴': (1, 'C'),
            '현장 정제': (2, 'A'), '무인 기지': (2, 'B'), '만선 정제': (2, 'C'), '집중 스캔': (3, 'A'), '넓은 스캔': (3, 'B'), '메아리 스캔': (3, 'C'),
            '회피 반응': (4, 'A'), '방호막': (4, 'B'), '폭풍 채굴': (4, 'C')}
    idle_cap = P.get('idle_cap', 120)
    path = CAL_PATH or __import__('os').path.expandvars(r'%USERPROFILE%/AppData/LocalLow/DefaultCompany/HOMEBOUND/game_log.txt')
    pat = re.compile(r'^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)  (.*)$')
    play_t = 0.0; last = None; run = 1; run_start = {}; buys = {}; forks_seen = {}; ended = {}
    for line in open(path, encoding='utf-8', errors='replace'):
        m = pat.match(line.rstrip('\n'))
        if not m: continue
        ts = datetime.datetime.strptime(m.group(1), '%Y-%m-%d %H:%M:%S'); text = m.group(2)
        if text.startswith('=== 게임 시작'): last = ts; continue
        if last is not None: play_t += min(idle_cap, max(0.0, (ts - last).total_seconds()))
        last = None if text.startswith('종료 (Application.quitting)') else ts
        if text.startswith('오프닝 컷신 끝') or text.startswith('오프닝 건너뜀'): run = 1; run_start[1] = play_t; buys[1] = []; ended.pop(1, None)
        mm = re.match(r'다음 탐사 출발: (\d+)회차', text)
        if mm: run = int(mm.group(1)); run_start[run] = play_t; buys[run] = []
        if text.startswith('탐사 완료'): ended[run] = play_t
        mm = re.match(r'강화 구매: (.+) Lv(\d+) \((\d+)회차\)', text)
        if mm and mm.group(1) in NAME2KEY:
            r = int(mm.group(3)); run_start.setdefault(r, play_t); buys.setdefault(r, []).append((play_t - run_start[r], NAME2KEY[mm.group(1)]))
        mm = re.match(r'갈림길 선택: .+ → (.+)$', text)
        if mm:
            for k, (slot, c) in CARD.items():
                if k in mm.group(1): forks_seen.setdefault(run, {})[slot] = c
    buys = {r: b for r, b in buys.items() if b}
    if not buys:
        print(f"'{path}'에 '강화 구매:' 줄이 없습니다. GameManager.Hud.BuyUpgrade에서 state.Buy 성공 직후에 이 줄을 남겨야 보정할 수 있습니다:")
        print('  GameLog.Write("강화 구매: " + Balance.Upgrades[idx].name + " Lv" + state.Data.levels[idx] + " (" + state.Data.expedition + "회차)");')
        sys.exit(0)
    # 실제 구매 순서에 가장 가까운 시뮬 구매 순서와 실제로 고른 갈림길로 돌린다
    fk = ''.join(forks_seen.get(1, {}).get(i, P['forks'][i]) for i in range(5))
    real_seq = [k for r in sorted(buys) for _, k in buys[r]]
    best = None
    for name, prio in ORDERS.items():
        s0 = new_game(); PRIO = prio; FORKS = fk
        seq = []
        for r in range(1, max(buys) + 1):
            simulate_run(s0); seq += list(s0.buy_k); finish(s0)
        same = sum(a == b for a, b in zip(seq, real_seq))
        if best is None or same > best[0]: best = (same, name, prio)
    _, oname, prio = best
    PRIO = prio; FORKS = fk
    s0 = new_game(); ratios = []
    print(f"로그: {path}\n가장 가까운 구매 순서: {oname}  갈림길 {fk}  (자리 비움 상한 {idle_cap}초)")
    print("회차 | 실제 분 | 시뮬 분 | 배율 | k번째 구매 시각 배율(중앙)")
    for r in range(1, max(buys) + 1):
        t, _ = simulate_run(s0)
        real = buys.get(r, [])
        real_len = (ended[r] - run_start[r]) if r in ended and r in run_start else (real[-1][0] if real else 0)
        sim_bt = list(s0.buy_t)
        per = [rt / st for (rt, _), st in zip(real, sim_bt) if st > 20 and rt > 0]
        med = statistics.median(per) if per else float('nan')
        if real_len > 0: ratios.append(real_len / max(1.0, t))
        print(f"  {r}  | {real_len / 60:6.1f} | {t / 60:6.1f} | {real_len / max(1.0, t):4.2f} | {med:4.2f} ({len(per)}번)" + ('' if r in ended else '  (끝나지 않은 회차: 마지막 구매까지)'))
        finish(s0)
    if ratios: print(f"실측 배율 (회차 시간 중앙): {statistics.median(ratios):.2f}  → balance_sim.py 머리말의 1.5배 가정을 이 값으로 바꾼다")
else:
    play(P.get('prio', PRIO), FORKS)
