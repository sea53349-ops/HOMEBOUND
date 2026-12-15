using System;
using System.IO;
using UnityEngine;

// 메타 진행: 유물, 무한 모드 사다리, 도전 과제 보상 테스트. Tools/run_tests.ps1 → AutoPlayBuild.TestRules에서 부른다. 이 파일은 Meta 분야 담당만 고친다.
public static partial class AutoPlayBuild
{
    static bool TestsMeta()
    {
        bool ok = true;
        int evo = (int)Balance.Up.BaseEvolve;

        // ---- 유물 풀: 두 장, 서로 다름, 같은 입력이면 같은 카드, 직전에 나온 유물은 빠짐 ----
        {
            Func<int, bool> all = r => true;
            var a = GameState.RelicOfferAt(12345, 4, 0, all);
            var b = GameState.RelicOfferAt(12345, 4, 0, all);
            ok &= Check("유물 풀: " + Balance.RelicCount + "종, 이름 수가 맞음", Balance.RelicCount >= 6 && Balance.RelicNames.Length == Balance.RelicCount);
            ok &= Check("유물 제시: 두 장, 서로 다름, 같은 입력이면 같은 카드",
                a.Length == Balance.RelicOfferCount && a[0] != a[1] && b.Length == a.Length && a[0] == b[0] && a[1] == b[1]);
            int prev = (1 << a[0]) | (1 << a[1]);
            var c = GameState.RelicOfferAt(12345, 5, prev, all);
            ok &= Check("유물 제시: 직전 회차에 나온 유물은 빠짐", c.Length == 2 && (prev & (1 << c[0])) == 0 && (prev & (1 << c[1])) == 0);
            // 무한 모드 20회차 동안 이어서 뽑기: 연속 두 회차가 겹치지 않고, 모든 유물이 한 번 이상 나온다
            int seen = 0, mask = 0; bool noRepeat = true;
            for (int run = 4; run < 24; run++)
            {
                var o = GameState.RelicOfferAt(777, run, mask, all);
                int m = 0; foreach (int r in o) m |= 1 << r;
                noRepeat &= (m & mask) == 0;
                seen |= m; mask = m;
            }
            ok &= Check("유물 제시: 이어 뽑아도 연속 회차가 겹치지 않고 모든 유물이 나옴", noRepeat && seen == (1 << Balance.RelicCount) - 1);
            var only = GameState.RelicOfferAt(1, 4, 0, r => r == Balance.RelicAegis);
            ok &= Check("유물 제시: 효과 없는 유물은 빠짐 (후보가 하나면 한 장)", only.Length == 1 && only[0] == Balance.RelicAegis);
            ok &= Check("유물: 예전 세 유물 번호는 그대로 (세이브 호환)",
                Balance.RelicEarlyFork == 0 && Balance.RelicFreeEvolve == 1 && Balance.RelicCargo == 2 && Balance.RelicNames[0] == "선견" && Balance.RelicNames[2] == "확장 모듈");
        }

        // ---- 유물 하나 적용 → 저장·불러오기 → 남고, 다시 받을 수 없음. 옛 세이브(새 필드 없음)는 기본값 ----
        string prevDir = GameState.SaveDirOverride;
        int prevSlot = GameState.Slot;
        string dir = Path.Combine(Path.GetTempPath(), "hb_metatest_" + System.Diagnostics.Process.GetCurrentProcess().Id + "_" + DateTime.Now.Ticks);
        try
        {
            Directory.CreateDirectory(dir);
            GameState.SaveDirOverride = dir;
            GameState.Slot = 1;
            string path = GameState.SlotPath(1);

            var g = new GameState(); g.ResetData();
            g.Data.runSeconds = 300;
            g.CompleteExpedition();   // 회차 끝: 보상 카드 직전
            g.Data.runEndStep = 2;
            var offer = g.RelicOffer();
            ok &= Check("회차 보상: 유물 두 장 제시", offer.Length == 2 && offer[0] != offer[1] && g.Data.metaSeed != 0);
            g.ApplyRelic(offer[1]);
            g.MarkRelicOffer(offer);
            g.Data.runEndStep = 3;
            File.WriteAllText(path, JsonUtility.ToJson(g.Data));
            var gl = new GameState(); gl.LoadSlot(1);
            ok &= Check("유물: 저장·불러오기 뒤에도 고른 유물이 남음", gl.HasRelic(offer[1]) && gl.Data.relicPrevOffer == ((1 << offer[0]) | (1 << offer[1])));
            ok &= Check("유물: 불러온 뒤 다시 받을 수 없음 (제시 0장, 다른 유물 무시)", gl.RelicOffer().Length == 0);
            gl.ApplyRelic(offer[0]);
            ok &= Check("유물: 한 회차에 하나", gl.Data.relicRun == offer[1] + 1);
            gl.Data.runSeconds = 300;
            gl.CompleteExpedition();
            ok &= Check("유물: 회차가 바뀌면 비고, 직전 제시는 남아 다음 보상에서 빠짐", gl.Data.relicRun == 0 && gl.Data.relicUses == 0 && gl.Data.forkTwin == 0
                && Array.IndexOf(gl.RelicOffer(), offer[0]) < 0 && Array.IndexOf(gl.RelicOffer(), offer[1]) < 0);

            // 옛 세이브: 새 필드가 없는 JSON → 기본값, 시드만 정해짐
            var old = new GameState(); old.ResetData();
            old.Data.expedition = 3;
            string json = JsonUtility.ToJson(old.Data);
            foreach (var f in new[] { "relicPrevOffer", "relicUses", "forkTwin", "bestGain", "ladderDone", "runEndLadder", "runEndLadderGain", "metaSeed" })
                json = System.Text.RegularExpressions.Regex.Replace(json, "\"" + f + "\":[^,}]*,?", "");
            File.WriteAllText(path, json);
            var ol = new GameState(); ol.LoadSlot(1);
            ok &= Check("옛 세이브: 새 메타 필드는 기본값, 시드는 정해짐", ol.Data.expedition == 3 && ol.Data.ladderDone == 0 && ol.Data.relicPrevOffer == 0
                && ol.Data.forkTwin == 0 && ol.Data.metaSeed != 0 && ol.RelicOffer().Length == 2);
        }
        catch (Exception e)
        {
            ok &= Check("메타 저장 테스트 중 예외: " + e.Message, false);
        }
        finally
        {
            GameState.FlushSaves();
            GameState.SaveDirOverride = prevDir;
            GameState.Slot = prevSlot;
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }   // 이 테스트가 만든 임시 폴더만 지운다
        }

        // ---- 유물 효과 ----
        {
            // 두 갈래: 캐는 방식에서 두 장
            var t = new GameState(); t.ResetData();
            t.Data.expedition = 2;
            t.Data.runStartLevels = (int[])t.Data.levels.Clone();
            t.ApplyRelic(Balance.RelicTwinPath);
            t.Data.levels[evo] += 2;
            t.ChooseFork(Balance.ForkHaul, 1); t.ChooseFork(Balance.ForkScan, 1);
            bool dueDig = t.ForkDue == Balance.ForkDig;
            t.ChooseFork(Balance.ForkDig, 1);
            var second = t.ForkOffered(Balance.ForkDig);
            ok &= Check("유물 두 갈래: 첫 장 뒤에 캐는 방식이 다시, 첫 장은 빠짐", dueDig && t.ForkDue == Balance.ForkDig && second.Length == 2 && Array.IndexOf(second, 1) < 0);
            t.ChooseFork(Balance.ForkDig, 1);
            ok &= Check("유물 두 갈래: 고른 첫 장은 다시 못 고름", t.Data.forkTwin == 0 && t.Fork(Balance.ForkDig) == 1);
            t.ChooseFork(Balance.ForkDig, 3);
            ok &= Check("유물 두 갈래: 두 효과가 함께, 다음은 재해 대응", t.ForkIs(Balance.ForkDig, 1) && t.ForkIs(Balance.ForkDig, 3) && !t.ForkIs(Balance.ForkDig, 2)
                && t.ForkDue == Balance.ForkHazard);
            var nt = new GameState(); nt.ResetData(); nt.Data.expedition = 2; nt.Data.runStartLevels = (int[])nt.Data.levels.Clone();
            nt.Data.levels[evo] += 2; nt.ChooseFork(Balance.ForkHaul, 1); nt.ChooseFork(Balance.ForkScan, 1); nt.ChooseFork(Balance.ForkDig, 1);
            ok &= Check("두 갈래 없으면 캐는 방식은 한 장", nt.ForkDue == Balance.ForkHazard);

            // 방호 부표: 화물 손실 N번 막기, 빈 화물은 횟수를 쓰지 않음
            var s = new GameState(); s.ResetData();
            s.ApplyRelic(Balance.RelicAegis);
            s.LoseCargo(0.5);
            bool emptyFree = s.Data.relicUses == 0;
            s.AddCargo(0, 20);
            bool blocked = true;
            for (int i = 0; i < Balance.RelicAegisHits; i++) blocked &= s.LoseCargo(0.5) == 0 && s.LastLossShielded;
            double lost = s.LoseCargo(0.5);
            ok &= Check("유물 방호 부표: " + Balance.RelicAegisHits + "번 막고 그 뒤에는 잃음", emptyFree && blocked && lost > 0 && !s.LastLossShielded);

            // 지름길 항로·데이터 코어·과적 허가
            var n0 = new GameState(); n0.ResetData(); n0.Data.expedition = 2;
            double g1 = n0.StageGoal(1), cap = n0.CargoCap;
            n0.Data.mined[3] = 5000; n0.Data.mined[2] = 20000;
            double data = n0.StarDataGain;
            var sc = new GameState(); sc.ResetData(); sc.Data.expedition = 2; sc.Data.baseBuilt[0] = true; sc.ApplyRelic(Balance.RelicShortcut);
            ok &= Check("유물 지름길 항로: 1단계 면제, 2단계 목표 줄어듦", sc.StageGoal(0) == 0 && sc.StageDone(0) && sc.StageGoal(1) < g1 && sc.StageGoal(1) > 0);
            var dc = new GameState(); dc.ResetData(); dc.Data.expedition = 2; dc.ApplyRelic(Balance.RelicDataCore);
            dc.Data.mined[3] = 5000; dc.Data.mined[2] = 20000;
            ok &= Check("유물 데이터 코어: 받는 항성 데이터 ×" + Balance.RelicDataMul, dc.StarDataGain == Math.Floor(data * Balance.RelicDataMul) && dc.StarDataGain > data);
            var ov = new GameState(); ov.ResetData(); ov.Data.expedition = 2; ov.ApplyRelic(Balance.RelicOverload);
            ov.AddCargo(0, 100);
            double ovLost = ov.LoseCargo(0.1);
            ok &= Check("유물 과적 허가: 화물 한도는 늘고 재해 손실도 늘어남", ov.CargoCap > cap * 1.4 && ovLost >= 15);
        }

        // ---- 무한 모드 목표 사다리: 이루면 한 번만 보상 ----
        {
            var w = new GameState(); w.ResetData();
            w.Data.finalSeen = true;
            w.Data.expedition = Balance.FinalExpedition + 1;
            w.Data.bestGain = 40;
            w.Data.runSeconds = 500;
            double before = w.Data.starData;
            double gain = w.CompleteExpedition();
            double reward = GameState.EndlessGoalReward(w.Data, 0);
            ok &= Check("무한 목표: 첫 무한 탐사를 끝내면 첫 목표 보상", (w.Data.ladderDone & 1) != 0 && w.Data.runEndLadder == 1
                && Math.Abs(w.Data.starData - (before + gain + reward)) < 1e-6 && reward >= 20);
            double before2 = w.Data.starData;
            w.Data.runSeconds = 500;
            double gain2 = w.CompleteExpedition();
            ok &= Check("무한 목표: 같은 목표는 다시 주지 않음", w.Data.runEndLadder == 0 && Math.Abs(w.Data.starData - (before2 + gain2)) < 1e-6);
            w.Data.starDataTotal = 650;
            w.Data.runSeconds = 500;
            w.CompleteExpedition();
            ok &= Check("무한 목표: 누적 데이터 목표 둘과 세 번째 항해를 한 번에", (w.Data.runEndLadder & (1 << 1)) != 0 && (w.Data.runEndLadder & (1 << 2)) != 0
                && (w.Data.runEndLadder & (1 << 5)) != 0 && (w.Data.runEndLadder & (1 << 3)) == 0 && GameState.NextEndlessGoal(w.Data) == 3);
            var pre = new GameState(); pre.ResetData(); pre.Data.runSeconds = 500; pre.CompleteExpedition();
            ok &= Check("무한 목표: 엔딩 전 회차에는 없음", pre.Data.ladderDone == 0 && pre.Data.runEndLadder == 0);
        }

        // ---- 도전 과제 보상: 회차 이득에 비례, 옛 AchIds 1번은 보상 없음 ----
        {
            var all = new bool[15];
            for (int i = 0; i < all.Length; i++) all[i] = true;
            int pay = GameState.AchievementPayMask(0, all);
            ok &= Check("도전 과제: 옛 '갈림길' 자리(1번)는 달성돼 있어도 보상 없음", (pay & (1 << 1)) == 0 && (pay & 1) != 0 && (pay & (1 << 14)) != 0);
            ok &= Check("도전 과제: 받은 과제는 다시 안 줌", GameState.AchievementPayMask(pay, all) == 0);
            var d = new SaveData { bestGain = 50 };
            var d0 = new SaveData();
            ok &= Check("도전 과제 보상: 최고 데이터의 " + (Balance.AchievementGainShare * 100) + "% (최소 " + Balance.AchievementStarDataMin + ")",
                GameState.AchievementRewardOf(d) == Math.Round(50 * Balance.AchievementGainShare) && GameState.AchievementRewardOf(d0) == Balance.AchievementStarDataMin);
        }

        // ---- 하모니 호 잔해: 스캔 전 조사 불가 → 스캔 → 조사하면 조각 하나 → 저장·불러오기, 옛 세이브 (HarmonyLogs.cs) ----
        {
            Func<SaveData, int, bool> catchSig = (sd, p) => (bool)NarrCall(null, "CatchHarmonySignalOf", sd, p);
            Func<SaveData, int, int> investigate = (sd, p) => (int)NarrCall(null, "InvestigateHarmonyOf", sd, p);
            Func<SaveData, int, bool> caught = (sd, p) => (bool)NarrCall(null, "HarmonySignalCaughtOf", sd, p);
            Func<SaveData, bool> known = sd => (bool)NarrCall(null, "HarmonyNameKnownOf", sd);

            var r1 = new GameState(); r1.ResetData();
            ok &= Check("하모니 잔해: 첫 탐사에는 신호가 없음 (스캔해도 못 잡고 조사도 못 함)", !catchSig(r1.Data, 0) && investigate(r1.Data, 0) < 0 && r1.Data.harmonyLogs == 0);

            var h = new GameState(); h.ResetData();
            h.Data.expedition = 2;
            ok &= Check("하모니 잔해: 스캔 전에는 조사 불가, 이름은 ???", investigate(h.Data, 1) < 0 && h.Data.harmonyLogs == 0 && !known(h.Data));
            bool c1 = catchSig(h.Data, 1), c2 = catchSig(h.Data, 1);
            ok &= Check("하모니 잔해: 스캔으로 신호를 한 번만 잡음", c1 && !c2 && caught(h.Data, 1) && !caught(h.Data, 0));
            int idx = investigate(h.Data, 1);
            int bits = 0; for (int i = 0; i < 8; i++) if ((h.Data.harmonyLogs & (1 << i)) != 0) bits++;
            ok &= Check("하모니 잔해: 스캔 뒤 조사하면 조각 1개 (첫 조각), 이름이 밝혀짐", idx == 0 && bits == 1 && known(h.Data) && (h.Data.harmonyRunMask & (1 << 1)) != 0);
            ok &= Check("하모니 잔해: 같은 회차에 같은 잔해는 다시 조사·스캔 불가", investigate(h.Data, 1) < 0 && !catchSig(h.Data, 1) && !caught(h.Data, 1));
            ok &= Check("하모니 잔해: 다른 행성 잔해는 다음 조각", catchSig(h.Data, 3) && investigate(h.Data, 3) == 1);

            string prevDir2 = GameState.SaveDirOverride;
            int prevSlot2 = GameState.Slot;
            string dir2 = Path.Combine(Path.GetTempPath(), "hb_harmonytest_" + System.Diagnostics.Process.GetCurrentProcess().Id + "_" + DateTime.Now.Ticks);
            try
            {
                Directory.CreateDirectory(dir2);
                GameState.SaveDirOverride = dir2;
                GameState.Slot = 1;
                string path = GameState.SlotPath(1);
                catchSig(h.Data, 0);   // 신호만 잡고 조사하지 않은 채 저장
                File.WriteAllText(path, JsonUtility.ToJson(h.Data));
                var hl = new GameState(); hl.LoadSlot(1);
                ok &= Check("하모니 잔해: 저장·불러오기 뒤에도 잡은 신호·조사 여부·조각이 남음",
                    caught(hl.Data, 0) && !caught(hl.Data, 1) && hl.Data.harmonyLogs == 0b11 && investigate(hl.Data, 0) == 2 && investigate(hl.Data, 1) < 0);

                // 옛 세이브: 새 필드(harmonySignalMask)가 없고, 예전 방식으로 조각 두 개를 받았다 (행성 0·2) → 조각·이름 유지, 그 행성은 다시 조사 불가
                var old = new GameState(); old.ResetData();
                old.Data.expedition = 2;
                old.Data.harmonyLogs = 0b11;
                old.Data.harmonyRunMask = 0b101;
                string json = System.Text.RegularExpressions.Regex.Replace(JsonUtility.ToJson(old.Data), "\"harmonySignalMask\":[^,}]*,?", "");
                File.WriteAllText(path, json);
                var ol = new GameState(); ol.LoadSlot(1);
                ok &= Check("하모니 잔해 옛 세이브: 받은 조각·이름 유지, 조사한 행성은 신호 없음, 남은 행성은 스캔부터",
                    ol.Data.harmonyLogs == 0b11 && known(ol.Data) && ol.Data.harmonySignalMask == 0 && !catchSig(ol.Data, 2)
                    && investigate(ol.Data, 1) < 0 && catchSig(ol.Data, 1) && investigate(ol.Data, 1) == 2);

                // 회차가 바뀌면 잡은 신호·조사 여부는 비고 조각은 남는다 → 같은 잔해에서 다음 조각
                ol.Data.runSeconds = 300;
                ol.CompleteExpedition();
                ok &= Check("하모니 잔해: 다음 탐사에는 같은 잔해에서 다음 조각", ol.Data.harmonySignalMask == 0 && ol.Data.harmonyRunMask == 0
                    && ol.Data.harmonyLogs == 0b111 && catchSig(ol.Data, 1) && investigate(ol.Data, 1) == 3);
            }
            catch (Exception e)
            {
                ok &= Check("하모니 잔해 저장 테스트 중 예외: " + e.Message, false);
            }
            finally
            {
                GameState.FlushSaves();
                GameState.SaveDirOverride = prevDir2;
                GameState.Slot = prevSlot2;
                try { if (Directory.Exists(dir2)) Directory.Delete(dir2, true); } catch { }   // 이 테스트가 만든 임시 폴더만 지운다
            }
        }
        return ok;
    }
}
