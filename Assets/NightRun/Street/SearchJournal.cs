using System;
using ShotgunNeko.Contracts;
using ShotgunNeko.World;
using UnityEngine;

namespace ShotgunNeko.Night
{
    // Counts only confirmed outcomes. The city resets its counters *before* the new
    // Combat notification and can publish Combat twice in the same district.
    internal sealed class SearchJournal : IDisposable
    {
        const string RecordKey = "neko.market.best-first-gold.v1";
        const string SprintKey = "neko.market.sprint-gold.v1";
        public int BestSprint { get; private set; }
        public readonly SprintPace Pace=new();
        public readonly MarketPassport Passport=new();
        readonly CityWorld city;
        int stage, earlierKills;
        float completedSeconds, currentDuration;
        bool running;
        public int Kills { get; private set; }
        public int Bosses { get; private set; }
        public int BossMask { get; private set; }
        public string LastThreat { get; private set; }
        string counter;
        public bool LastBoss { get; private set; }
        public int Kicks { get; private set; }
        public int AirRefunds { get; private set; }
        public int GoldenShots { get; private set; }
        public int FirstGold { get; private set; }
        readonly int[] firstGoldByRoute = new int[RunDirector.RouteCount];
        public int BestFirstGold => firstGoldByRoute[city.Run.RouteNumber-1];
        static string RecordFor(int number) => number==1 ? RecordKey : RecordKey+".route-"+number;
        public bool NewBest { get; private set; }
        public float Seconds => completedSeconds + Mathf.Max(0, currentDuration - city.Run.TimeRemaining);
        public int Stage => stage;

        public SearchJournal(CityWorld city)
        {
            this.city = city;
            city.Enemies.KillsChanged += ConfirmKills;
            city.Enemies.StageBossDefeated += BossDefeated;
            for (int i=0;i<firstGoldByRoute.Length;i++) firstGoldByRoute[i]=ReadRecord(RecordFor(i+1));
            BestSprint = ReadRecord(SprintKey);
            Pace.Load(BestSprint);
        }

        static int ReadRecord(string key)
        {
            if (Application.isBatchMode) return 0;
            try { return Mathf.Max(0,PlayerPrefs.GetInt(key,0)); }
            catch (PlayerPrefsException) { return 0; }
        }
        public void Dispose()
        {
            city.Enemies.KillsChanged -= ConfirmKills;
            city.Enemies.StageBossDefeated -= BossDefeated;
        }
        void ConfirmKills()
        {
            if (running) Kills = Mathf.Max(Kills, earlierKills + city.Enemies.Kills);
        }
        void BossDefeated()
        {
            if (!running) return;
            int bit = 1 << (stage - 1);
            if ((BossMask & bit) != 0) return;
            BossMask |= bit;
            ++Bosses;
            if (stage == city.Run.FinalStage) LastBoss = true;
        }

        public void OnPhase(RunState state)
        {
            if (state.Phase == RunPhase.Intro)
            {
                running = false;
                return;
            }
            if (state.Phase == RunPhase.Combat)
            {
                if (!running)
                {
                    running = true;
                    if (city.Run.IsSprint) Pace.Begin();
                    stage = Kills = Bosses = Kicks = AirRefunds = GoldenShots = FirstGold = 0;
                    currentDuration = completedSeconds = 0;
                    BossMask = 0;
                    counter = LastThreat = null;
                    NewBest = LastBoss = false;
                }
                if (stage != state.Stage)
                {
                    completedSeconds += currentDuration;
                    currentDuration = city.Run.WaveDuration;
                    earlierKills = Kills;
                    stage = state.Stage;
                    ConfirmKills();
                }
            }
            if (!running || (state.Phase != RunPhase.Cleared && state.Phase != RunPhase.GameOver)) return;
            ConfirmKills();
            if (state.Phase == RunPhase.GameOver)
            {
                // The director keeps this reference only for the damage callback.
                // Copy human-readable strings before the machine returns to its pool.
                var source = city.Enemies.DamagingMachine;
                if (source) (LastThreat, counter) = Counter(source.Kind, source.Phase, source.BossMove);
            }
            running = false;
            bool sprint = city.Run.IsSprint;
            var cat=(AlleyPlayer)city.Socket.Player;
            Passport.Record(this,cat.BestAirChain,city.FishCaught,sprint,state.Phase==RunPhase.Cleared,!cat.ExternalInput);
            NewBest = sprint ? state.Phase == RunPhase.Cleared && GoldenShots > BestSprint : FirstGold > BestFirstGold;
            bool newTimes = sprint && Pace.Finish(state.Phase == RunPhase.Cleared,BestSprint);
            if (!NewBest && !newTimes) return;
            if (sprint) BestSprint = GoldenShots;
            else firstGoldByRoute[city.Run.RouteNumber-1] = FirstGold;
            // In a restricted iframe, play and this session's record still work without storage.
            if (Application.isBatchMode || cat.ExternalInput) return;
            try
            {
                if (newTimes) Pace.Write();
                PlayerPrefs.SetInt(sprint ? SprintKey : RecordFor(city.Run.RouteNumber), sprint ? BestSprint : BestFirstGold);
                PlayerPrefs.Save();
            }
            catch (PlayerPrefsException) { }
        }

        public void Record(string action)
        {
            if (!running) return;
            switch (action)
            {
                case "Executed": Kicks++; break;
                case "AirRefund": AirRefunds++; break;
                case "GoldenShot":
                    GoldenShots++;
                    if (city.Run.IsSprint) Pace.Fired(Seconds);
                    if (stage == 1) FirstGold++;
                    break;
            }
        }

        internal static (string Name, string Hint) Counter(MachineKind kind, MachinePhase phase, CompactorMove move)
        {
            if (phase == MachinePhase.CutoffImpact)
                return ("길목 차단", "발밑에 원이 뜨면 가던 방향을 틀어 봐.");
            if (phase == MachinePhase.RoofImpact)
                return ("옥상 급습", "옥상에 원이 뜨면 다음 건물에 줄을 걸자.");
            if (kind==MachineKind.Compactor && move==CompactorMove.DoublePulse)
                return ("두 겹 충격파", "민트색 틈으로 들어가거나 두 번 나눠서 뛰어 봐.");
            return kind switch
            {
                MachineKind.Compactor when move == CompactorMove.Pulse =>
                    ("압축기 충격파", "다가오는 파동을 Space로 뛰어넘어 봐."),
                MachineKind.Compactor when move == CompactorMove.Seals =>
                    ("바닥 압착", "원 밖으로 빠져나간 뒤 열린 코어를 노려 봐."),
                MachineKind.Compactor =>
                    ("압축기 돌진", "옆으로 피하고 방열할 때 공격하면 피해 1.5배!"),
                MachineKind.Post => ("배달기 돌진", "화살표가 고정되면 옆으로 한 걸음!"),
                MachineKind.Patrol => ("순찰 드론", "드론이 달려들기 전에 Shift로 끌려가서 차자."),
                MachineKind.Mule => ("운반기 돌진", "긴 직선에서 벗어나 모퉁이로 돌아 봐."),
                MachineKind.Mender => ("간판 수리기", "청록색 선이 보이면 수리기부터 견제하자."),
                MachineKind.Beacon => ("경보 비콘", "원이 커지기 전에 벽에 줄을 걸고 올라가자."),
                MachineKind.Signal or MachineKind.Reel =>
                    ("직선 공격", "바닥에 그어진 길을 옆으로 가로질러 봐."),
                _ => ("부채꼴 공격", "부채꼴이 넓어지기 전에 기계 옆으로 돌아가자.")
            };
        }

        public string NextTip => counter ?? (Kicks == 0 ? "드론을 겨누고 Shift를 꾹 눌러 날아차기!"
            : GoldenShots == 0 ? "날아차기 후 한 기 더 잡으면 다음 발은 황금탄!"
            : AirRefunds == 0 ? "벽에서 줄을 놓고 공중 처치하면 한 발을 돌려받아."
            : Bosses == 0 ? "압축기를 쓰러뜨리면 체력을 2까지 회복해."
            : "느려진 틈에 벽에 줄을 걸고 위로 빠져나가자.");
    }
}
