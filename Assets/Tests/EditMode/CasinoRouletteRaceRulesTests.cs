using System.Collections.Generic;
using System.Linq;
using GhostHunter.Gameplay.Casino;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GhostHunter.Tests.EditMode
{
    /// <summary>
    /// 룰렛(유럽식 싱글 제로)·경마 순수 규칙, 레이아웃 히트 테스트, 레이스 곡선, 절차 텍스처, 설정 에셋, InGameLobby 배치를 검증한다.
    /// </summary>
    public sealed class CasinoRouletteRaceRulesTests
    {
        // ───────────────────────── 룰렛 ─────────────────────────

        [Test]
        public void 룰렛_휠은_0부터_36까지_한번씩이고_레드_블랙이_18개씩이다()
        {
            Assert.AreEqual(37, RouletteRules.WheelOrder.Length);
            CollectionAssert.AreEquivalent(Enumerable.Range(0, 37), RouletteRules.WheelOrder);
            Assert.AreEqual(18, Enumerable.Range(1, 36).Count(n => RouletteRules.ColorOf(n) == RouletteColor.Red));
            Assert.AreEqual(18, Enumerable.Range(1, 36).Count(n => RouletteRules.ColorOf(n) == RouletteColor.Black));
            Assert.AreEqual(RouletteColor.Green, RouletteRules.ColorOf(0));
            Assert.AreEqual(RouletteColor.Red, RouletteRules.ColorOf(32), "0 옆 32 는 레드");
            Assert.AreEqual(RouletteColor.Black, RouletteRules.ColorOf(26), "0 옆 26 은 블랙");
            for (int n = 0; n < 37; n++)
                Assert.AreEqual(n, RouletteRules.WheelOrder[RouletteRules.WheelIndexOf(n)]);
        }

        [Test]
        public void 룰렛_157개_베팅_위치는_모두_표준_배당이고_기대_환수율이_정확히_36_37이다()
        {
            Assert.AreEqual(157, RouletteRules.SpotCount);
            var kinds = new Dictionary<RouletteBetKind, int>();
            for (int i = 0; i < RouletteRules.SpotCount; i++)
            {
                Assert.IsTrue(RouletteRules.TryGetSpot(i, out RouletteSpot s));
                Assert.AreEqual(i, s.Index);
                int expectedRatio = s.NumberCount switch
                {
                    1 => 35, 2 => 17, 3 => 11, 4 => 8, 6 => 5, 12 => 2, 18 => 1, _ => -1,
                };
                Assert.AreEqual(expectedRatio, s.PayoutRatio, s.Label);

                // 37칸 모두에 $1 을 건 총 반환 = 36 → 기대 환수율 36/37.
                int totalReturn = 0;
                for (int n = 0; n < 37; n++)
                    totalReturn += RouletteRules.TotalReturn(s, 1, n);
                Assert.AreEqual(36, totalReturn, s.Label);
                kinds[s.Kind] = kinds.TryGetValue(s.Kind, out int c) ? c + 1 : 1;
            }
            Assert.AreEqual(37, kinds[RouletteBetKind.Straight]);
            Assert.AreEqual(60, kinds[RouletteBetKind.Split]);
            Assert.AreEqual(12, kinds[RouletteBetKind.Street]);
            Assert.AreEqual(2, kinds[RouletteBetKind.Trio]);
            Assert.AreEqual(22, kinds[RouletteBetKind.Corner]);
            Assert.AreEqual(1, kinds[RouletteBetKind.FirstFour]);
            Assert.AreEqual(11, kinds[RouletteBetKind.SixLine]);
            Assert.AreEqual(3, kinds[RouletteBetKind.Column]);
            Assert.AreEqual(3, kinds[RouletteBetKind.Dozen]);
        }

        [Test]
        public void 룰렛_레이아웃_클릭_위치가_올바른_베팅으로_판정된다()
        {
            ulong Mask(params int[] ns) => ns.Aggregate(0UL, (m, n) => m | (1UL << n));
            ulong HitMask(float u, float v)
            {
                int idx = RouletteRules.HitTest(u, v);
                Assert.GreaterOrEqual(idx, 0, $"({u}, {v}) 는 베팅 위치여야 한다");
                RouletteRules.TryGetSpot(idx, out RouletteSpot s);
                return s.Mask;
            }

            for (int n = 1; n <= 36; n++)
            {
                RouletteRules.TryGetNumberCell(n, out int c, out int r);
                Assert.AreEqual(Mask(n), HitMask(c + 0.5f, r + 0.5f), $"{n} 셀 중앙 = 스트레이트");
                Assert.AreEqual(RouletteRules.StraightSpotOf(n), RouletteRules.HitTest(c + 0.5f, r + 0.5f));
            }
            Assert.AreEqual(Mask(0), HitMask(-0.5f, 1.5f), "0번 칸");
            Assert.AreEqual(Mask(17, 20), HitMask(6.0f, 1.5f), "17·20 세로 경계 = 스플릿");
            Assert.AreEqual(Mask(17, 18), HitMask(5.5f, 1.0f), "17·18 가로 경계 = 스플릿");
            Assert.AreEqual(Mask(17, 18, 20, 21), HitMask(6.0f, 1.0f), "교차점 = 코너");
            Assert.AreEqual(Mask(16, 17, 18), HitMask(5.5f, 2.95f), "플레이어쪽 아래 경계 = 스트리트");
            Assert.AreEqual(Mask(16, 17, 18, 19, 20, 21), HitMask(6.0f, 2.95f), "스트리트 경계 교차점 = 식스 라인");
            Assert.AreEqual(Mask(0, 1, 2, 3), HitMask(0.03f, 2.95f), "0·1 아래 교차점 = 퍼스트 포");
            Assert.AreEqual(Mask(0, 1, 2), HitMask(0.03f, 2.0f), "0 과 1·2 경계 = 트리오");
            Assert.AreEqual(Mask(0, 2, 3), HitMask(0.03f, 1.0f), "0 과 2·3 경계 = 트리오");
            Assert.AreEqual(Mask(0, 3), HitMask(0.03f, 0.5f), "0·3 경계 = 스플릿");
            Assert.AreEqual(Mask(Enumerable.Range(1, 12).Select(i => i * 3).ToArray()), HitMask(12.5f, 0.5f), "2:1 컬럼(3·6…36)");
            Assert.AreEqual(Mask(Enumerable.Range(13, 12).ToArray()), HitMask(5f, 3.4f), "2번째 더즌");
            RouletteRules.TryGetSpot(RouletteRules.HitTest(5f, 4.2f), out RouletteSpot red);
            Assert.AreEqual(RouletteBetKind.Red, red.Kind);
            RouletteRules.TryGetSpot(RouletteRules.HitTest(11f, 4.2f), out RouletteSpot high);
            Assert.AreEqual(RouletteBetKind.High, high.Kind);

            Assert.AreEqual(-1, RouletteRules.HitTest(-0.5f, 3.5f), "0번 아래 빈 펠트");
            Assert.AreEqual(-1, RouletteRules.HitTest(13.5f, 1f), "레이아웃 밖");
            Assert.AreEqual(-1, RouletteRules.HitTest(4f, 5f), "레이아웃 밖");
        }

        [Test]
        public void 룰렛_테이블_좌표계는_레이아웃_셀과_칩_위치가_서로_역변환된다()
        {
            for (int i = 0; i < RouletteRules.SpotCount; i++)
            {
                RouletteRules.TryGetSpot(i, out RouletteSpot s);
                Vector3 local = CasinoRouletteTable.LayoutToLocal(s.ChipPoint.x, s.ChipPoint.y, CasinoRouletteTable.FeltY);
                Assert.That(local.x, Is.InRange(CasinoRouletteTable.FeltMinX, CasinoRouletteTable.FeltMaxX), s.Label);
                Assert.That(local.z, Is.InRange(CasinoRouletteTable.FeltMinZ, CasinoRouletteTable.FeltMaxZ), s.Label);
                float wheelDist = Vector2.Distance(new Vector2(local.x, local.z), new Vector2(CasinoRouletteTable.WheelCenterX, 0f));
                Assert.Greater(wheelDist, CasinoRouletteTable.WheelHoleRadius + 0.05f, $"{s.Label} 칩이 휠과 겹치지 않는다");
            }
        }

        // ───────────────────────── 경마 ─────────────────────────

        [Test]
        public void 경마_출전표는_확률합_1과_하우스마진을_뺀_공정_배당을_만든다()
        {
            var runners = new HorseRunner[HorseRaceRules.RunnerCount];
            var rng = new System.Random(77);
            const float margin = 0.05f;
            for (int trial = 0; trial < 200; trial++)
            {
                HorseRaceRules.BuildCard(runners, rng, margin);
                float sum = runners.Sum(r => r.WinProbability);
                Assert.AreEqual(1f, sum, 1e-4f);
                Assert.AreEqual(HorseRaceRules.RunnerCount, runners.Select(r => r.NameIndex).Distinct().Count(), "말 이름은 겹치지 않는다");
                Assert.AreEqual(HorseRaceRules.RunnerCount, runners.Select(r => r.CoatIndex).Distinct().Count(), "털색은 겹치지 않는다");

                float placeSum = 0f;
                for (int g = 0; g < runners.Length; g++)
                {
                    HorseRunner r = runners[g];
                    Assert.GreaterOrEqual(r.WinOdds10, HorseRaceRules.MinOdds10);
                    float winRtp = r.WinProbability * r.WinOdds10 / 10f;
                    Assert.LessOrEqual(winRtp, 1f - margin + 0.0005f, "단승 기대 환수율은 하우스 마진을 넘지 않는다");
                    Assert.Greater(winRtp, 0.80f, "단승 기대 환수율이 지나치게 낮지 않다");
                    float pPlace = HorseRaceRules.PlaceProbability(runners, g);
                    placeSum += pPlace;
                    Assert.LessOrEqual(pPlace * r.PlaceOdds10 / 10f, 1f - margin + 0.0005f + (r.PlaceOdds10 <= HorseRaceRules.MinOdds10 - 1 ? 0.06f : 0f));
                }
                Assert.AreEqual(2f, placeSum, 1e-3f, "연승(2착 이내) 확률 합은 2");

                float exactaSum = 0f;
                for (int a = 0; a < runners.Length; a++)
                {
                    for (int b = 0; b < runners.Length; b++)
                        exactaSum += HorseRaceRules.ExactaProbability(runners, a, b);
                }
                Assert.AreEqual(1f, exactaSum, 1e-3f, "쌍승 확률 합은 1");
            }
        }

        [Test]
        public void 경마_착순_추첨은_순열이고_우승_빈도가_확률을_따른다()
        {
            var runners = new HorseRunner[HorseRaceRules.RunnerCount];
            float[] probs = { 0.40f, 0.20f, 0.15f, 0.12f, 0.08f, 0.05f };
            for (int i = 0; i < runners.Length; i++)
                runners[i].WinProbability = probs[i];
            var rng = new System.Random(2024);
            var order = new int[HorseRaceRules.RunnerCount];
            var wins = new int[HorseRaceRules.RunnerCount];
            const int trials = 30000;
            for (int t = 0; t < trials; t++)
            {
                HorseRaceRules.DrawFinishOrder(runners, rng, order);
                CollectionAssert.AreEquivalent(Enumerable.Range(0, 6), order);
                wins[order[0]]++;
            }
            for (int g = 0; g < runners.Length; g++)
                Assert.AreEqual(probs[g], wins[g] / (float)trials, 0.012f, $"{g + 1}번 우승 빈도");
        }

        [Test]
        public void 경마_마권_정산은_단승_연승_쌍승을_정확히_판정한다()
        {
            int[] order = { 2, 4, 0, 1, 3, 5 };
            Assert.AreEqual(42, HorseRaceRules.TotalReturn(HorseBetType.Win, 2, 0, 10, 42, order));
            Assert.AreEqual(0, HorseRaceRules.TotalReturn(HorseBetType.Win, 4, 0, 10, 42, order));
            Assert.AreEqual(18, HorseRaceRules.TotalReturn(HorseBetType.Place, 4, 0, 10, 18, order), "2착도 연승 적중");
            Assert.AreEqual(0, HorseRaceRules.TotalReturn(HorseBetType.Place, 0, 0, 10, 18, order), "3착은 연승 미적중");
            Assert.AreEqual(235, HorseRaceRules.TotalReturn(HorseBetType.Exacta, 2, 4, 10, 235, order));
            Assert.AreEqual(0, HorseRaceRules.TotalReturn(HorseBetType.Exacta, 4, 2, 10, 235, order), "쌍승은 순서까지 맞아야 한다");
            Assert.IsFalse(HorseRaceRules.IsValidBet(HorseBetType.Exacta, 3, 3));
            Assert.IsFalse(HorseRaceRules.IsValidBet(HorseBetType.Win, 6, 0));
            HorseRaceRules.UnpackSelection(HorseRaceRules.PackSelection(HorseBetType.Exacta, 5, 1), out HorseBetType tp, out int a, out int b);
            Assert.AreEqual((HorseBetType.Exacta, 5, 1), (tp, a, b));
        }

        [Test]
        public void 경마_레이스_곡선은_단조_증가하고_정확한_결승_시각에_결승선에_닿는다()
        {
            var rng = new System.Random(9);
            var timesByPlace = new float[HorseRaceRules.RunnerCount];
            var runners = new HorseRunner[HorseRaceRules.RunnerCount];
            var order = new int[HorseRaceRules.RunnerCount];
            for (int trial = 0; trial < 40; trial++)
            {
                HorseRaceRules.BuildCard(runners, rng, 0.05f);
                HorseRaceRules.DrawFinishOrder(runners, rng, order);
                HorseRaceRules.DrawFinishTimes(rng, 15f, timesByPlace);
                uint seed = (uint)rng.Next(1, int.MaxValue);
                var curves = new float[HorseRaceRules.RunnerCount][];
                var finish = new float[HorseRaceRules.RunnerCount];
                for (int place = 0; place < order.Length; place++)
                {
                    int gate = order[place];
                    finish[gate] = timesByPlace[place];
                    curves[gate] = new float[HorseRaceRules.CurveSamples];
                    HorseRaceRules.BuildProgressCurve(seed, gate, place, finish[gate], curves[gate]);
                    float[] c = curves[gate];
                    Assert.AreEqual(0f, c[0]);
                    Assert.AreEqual(1f, c[c.Length - 1]);
                    for (int k = 1; k < c.Length; k++)
                        Assert.GreaterOrEqual(c[k], c[k - 1], "진행도는 뒤로 가지 않는다");
                    Assert.AreEqual(1f, HorseRaceRules.EvaluateProgress(c, finish[gate], finish[gate]), 1e-5f);
                    Assert.Less(HorseRaceRules.EvaluateProgress(c, finish[gate], finish[gate] - 0.02f), 1f);
                }
                // 같은 시드 → 같은 곡선(모든 클라이언트가 같은 레이스를 본다).
                var again = new float[HorseRaceRules.CurveSamples];
                HorseRaceRules.BuildProgressCurve(seed, order[0], 0, finish[order[0]], again);
                CollectionAssert.AreEqual(curves[order[0]], again);

                // 1착 결승 순간 다른 말은 모두 결승선 전이다.
                float t1 = finish[order[0]];
                for (int place = 1; place < order.Length; place++)
                    Assert.Less(HorseRaceRules.EvaluateProgress(curves[order[place]], finish[order[place]], t1), 1f);
            }
        }

        [Test]
        public void 경마_트랙_형상은_1_5바퀴_뒤_홈스트레치_결승선에서_끝난다()
        {
            RaceTrackShape shape = CasinoHorseRaceTrack.Shape;
            for (int gate = 0; gate < HorseRaceRules.RunnerCount; gate++)
            {
                float r = shape.LaneRadius(gate);
                Assert.That(r, Is.InRange(shape.InnerRadius, shape.OuterRadius));
                Vector3 start = shape.PathPoint(shape.LapFractionOfProgress(0f, r), r, out Vector3 startFwd);
                Vector3 finish = shape.PathPoint(shape.LapFractionOfProgress(1f, r), r, out Vector3 finishFwd);
                Assert.AreEqual(0f, start.x, 1e-3f, "출발 게이트는 백스트레치 가운데");
                Assert.AreEqual(-r, start.z, 1e-3f);
                Assert.AreEqual(1f, startFwd.x, 1e-3f, "백스트레치에서는 +x 로 출발");
                Assert.AreEqual(0f, finish.x, 2e-3f, "결승선은 홈스트레치 가운데");
                Assert.AreEqual(r, finish.z, 1e-3f);
                Assert.AreEqual(-1f, finishFwd.x, 1e-3f, "홈스트레치에서는 관람석 기준 왼쪽→오른쪽(-x)");

                // 경로 연속성.
                Vector3 prev = shape.PathPoint(0f, r, out _);
                for (int i = 1; i <= 400; i++)
                {
                    Vector3 p = shape.PathPoint(i / 400f, r, out _);
                    Assert.Less(Vector3.Distance(prev, p), shape.LapLength(r) / 400f * 1.05f);
                    prev = p;
                }
            }
        }

        // ───────────────────────── 아트 · 설정 · 씬 ─────────────────────────

        [Test]
        public void 룰렛과_경마_절차_텍스처가_생성된다()
        {
            using var art = new CasinoArtGenerator();
            Texture2D layout = art.GetRouletteLayoutTexture();
            Assert.AreEqual(2048, layout.width);
            Assert.Greater(layout.height, 800);
            Texture2D strip = art.GetRouletteWheelStripTexture();
            Assert.AreEqual(CasinoArtGenerator.RouletteWheelCellPx * 37, strip.width);
            Texture2D top = art.GetRaceTrackTopTexture(CasinoHorseRaceTrack.Shape, 1.47f, 0.83f);
            Assert.AreEqual(2048, top.width);
            for (int g = 0; g < HorseRaceRules.RunnerCount; g++)
                Assert.IsNotNull(art.GetSaddleClothTexture(g));
            Assert.AreSame(layout, art.GetRouletteLayoutTexture(), "같은 텍스처를 캐시로 재사용한다");
        }

        [Test]
        public void 카지노_설정_에셋에_룰렛과_경마_수치가_있다()
        {
            var settings = AssetDatabase.LoadAssetAtPath<CasinoSettings>("Assets/Settings/Gameplay/CasinoSettings_Default.asset");
            Assert.IsNotNull(settings);
            CollectionAssert.AreEqual(new[] { 1, 5, 10, 25, 50 }, settings.RouletteChipValues);
            Assert.AreEqual(50, settings.RouletteMaxInsidePerSpot);
            Assert.AreEqual(200, settings.RouletteMaxOutsidePerSpot);
            Assert.AreEqual(500, settings.RouletteMaxTotalPerSeat);
            Assert.Greater(settings.RouletteSpinSeconds, 4f);
            Assert.AreEqual(0.05f, settings.RaceHouseMargin, 1e-5f);
            Assert.Greater(settings.RaceWinnerSeconds, 6f);
            Assert.IsTrue(settings.IsValidRouletteChip(25));
            Assert.IsFalse(settings.IsValidRouletteChip(7));
        }

        [Test]
        public void InGameLobby_에_룰렛_테이블_2대와_경마_기계_1대와_베팅석_4개가_배치된다()
        {
            const string scenePath = "Assets/Scenes/InGameLobby.unity";
            Scene scene = SceneManager.GetSceneByPath(scenePath);
            bool openedHere = false;
            if (!scene.isLoaded)
            {
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
                openedHere = true;
            }
            try
            {
                GameObject[] roots = scene.GetRootGameObjects();
                CasinoRouletteTable[] roulettes = roots.SelectMany(r => r.GetComponentsInChildren<CasinoRouletteTable>(true)).ToArray();
                CasinoHorseRaceTrack[] tracks = roots.SelectMany(r => r.GetComponentsInChildren<CasinoHorseRaceTrack>(true)).ToArray();
                Assert.AreEqual(2, roulettes.Length, "룰렛 테이블 2대");
                foreach (CasinoRouletteTable t in roulettes)
                    Assert.IsNotNull(t.GetComponent<Collider>(), t.name);
                Assert.AreEqual(1, tracks.Length, "경마 기계 1대");
                CasinoHorseRaceTrack track = tracks[0];
                Assert.AreEqual(Vector3.one, track.transform.localScale);
                Assert.IsNotNull(track.GetComponent<Collider>());

                Physics.SyncTransforms();
                for (int i = 0; i < CasinoHorseRaceTrack.MaxStations; i++)
                {
                    Pose body = track.GetStationBodyPose(i);
                    Collider[] hits = Physics.OverlapSphere(body.position + Vector3.up * 0.3f, 0.12f, ~0, QueryTriggerInteraction.Ignore);
                    Assert.IsTrue(hits.Any(h => h.name.StartsWith("RaceStool")), $"베팅석 {i + 1} 자리에 스툴이 있다");
                }

                // 경마 기계는 블랙잭 테이블·캐셔·벽과 겹치지 않는다.
                Bounds b = track.GetComponent<Collider>().bounds;
                Assert.That(b.max.z, Is.LessThan(6.95f), "북쪽 벽 안쪽");
                Assert.That(b.min.x, Is.GreaterThan(3.2f), "캐셔 카운터 오른쪽");
                foreach (Collider c in Physics.OverlapBox(b.center, b.extents * 0.98f, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (c.transform.IsChildOf(track.transform) || c.name.StartsWith("CasinoRoom"))
                        continue;
                    Assert.Fail($"경마 기계가 {c.name} 와 겹친다");
                }
            }
            finally
            {
                if (openedHere && scene.isLoaded)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
