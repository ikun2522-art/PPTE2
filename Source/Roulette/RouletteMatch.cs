using System.Collections.Generic;
using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    public class RouletteBet : IExposable
    {
        public Pawn bettor;
        public Pawn supported;
        public float amount;

        public void ExposeData()
        {
            Scribe_References.Look(ref bettor, "bettor");
            Scribe_References.Look(ref supported, "supported");
            Scribe_Values.Look(ref amount, "amount", 0f);
        }
    }

    public enum RouletteTurnOutcome
    {
        None,
        Betrayal,
        Click,
        ExtraClick,
        Live,
        ExtraLive
    }

    /// <summary>一场轮盘赌的全部持久化状态。读档后继续当前弹仓，不清空注单。</summary>
    public class RouletteMatch : IExposable
    {
        public Pawn a, b, current, organizer;
        public Thing gun, table;
        public IntVec3 seatA, seatB;
        public int mapId;
        public IntVec3 spotPos;
        public int phase; // 0 集结，1 开局后轮替，2 已结算，3 反戈瞄准中，4 反戈后的社交斗殴
        public int startTick;
        public int assembleArrivedTick = -1;
        public int lastShotTick = -1;
        public bool betrayalTriggered;
        public Pawn betrayalPawn, betrayalTarget;
        public int betrayalStartTick = -1;
        public int betrayalChoice; // 0 未选择，1 阻止，2 放任
        public int betrayalBranch; // 0 尚未决定，1 抢枪开枪，2 打落枪后攻击，3 违规者开枪
        public bool betrayalLiveRound;
        public bool betrayalAimDone;
        public int betrayalResolveTick = -1;
        // 反戈空枪/打落枪后的原版社交斗殴阶段（phase 4）。
        public int brawlStartTick = -1;
        public int brawlLastJobTick = -1;
        // 实弹结果不能在回合 job 的 finish action 里直接杀人：死亡会回收当前 job，
        // 导致 Toil.Cleanup 继续清理已回收的 job 而空引用。这里只登记，下一 tick 在顶层杀。
        public int pendingDeathPawnId = -1;
        public bool hesitationUsed;
        public bool extraShotUsed;
        public bool turnHesitation;
        public int turnOutcome;
        public int chamberIndex;
        public int bulletCount;
        public float purse;
        public List<bool> chambers = new List<bool>();
        public List<RouletteBet> bets = new List<RouletteBet>();
        public List<Pawn> watchers = new List<Pawn>();

        public void ExposeData()
        {
            Scribe_References.Look(ref a, "a");
            Scribe_References.Look(ref b, "b");
            Scribe_References.Look(ref current, "current");
            Scribe_References.Look(ref organizer, "organizer");
            Scribe_References.Look(ref gun, "gun");
            Scribe_References.Look(ref table, "table");
            Scribe_Values.Look(ref mapId, "mapId", 0);
            Scribe_Values.Look(ref spotPos, "spotPos");
            Scribe_Values.Look(ref seatA, "seatA");
            Scribe_Values.Look(ref seatB, "seatB");
            Scribe_Values.Look(ref phase, "phase", 0);
            Scribe_Values.Look(ref startTick, "startTick", 0);
            Scribe_Values.Look(ref assembleArrivedTick, "assembleArrivedTick", -1);
            Scribe_Values.Look(ref lastShotTick, "lastShotTick", -1);
            Scribe_Values.Look(ref betrayalTriggered, "betrayalTriggered", false);
            Scribe_References.Look(ref betrayalPawn, "betrayalPawn");
            Scribe_References.Look(ref betrayalTarget, "betrayalTarget");
            Scribe_Values.Look(ref betrayalStartTick, "betrayalStartTick", -1);
            Scribe_Values.Look(ref betrayalChoice, "betrayalChoice", 0);
            Scribe_Values.Look(ref betrayalBranch, "betrayalBranch", 0);
            Scribe_Values.Look(ref betrayalLiveRound, "betrayalLiveRound", false);
            Scribe_Values.Look(ref betrayalAimDone, "betrayalAimDone", false);
            Scribe_Values.Look(ref betrayalResolveTick, "betrayalResolveTick", -1);
            Scribe_Values.Look(ref brawlStartTick, "brawlStartTick", -1);
            Scribe_Values.Look(ref brawlLastJobTick, "brawlLastJobTick", -1);
            Scribe_Values.Look(ref pendingDeathPawnId, "pendingDeathPawnId", -1);
            Scribe_Values.Look(ref hesitationUsed, "hesitationUsed", false);
            Scribe_Values.Look(ref extraShotUsed, "extraShotUsed", false);
            Scribe_Values.Look(ref turnHesitation, "turnHesitation", false);
            Scribe_Values.Look(ref turnOutcome, "turnOutcome", 0);
            Scribe_Values.Look(ref chamberIndex, "chamberIndex", 0);
            Scribe_Values.Look(ref bulletCount, "bulletCount", 1);
            Scribe_Values.Look(ref purse, "purse", 0f);
            Scribe_Collections.Look(ref chambers, "chambers", LookMode.Value);
            Scribe_Collections.Look(ref bets, "bets", LookMode.Deep);
            Scribe_Collections.Look(ref watchers, "watchers", LookMode.Reference);
            if (chambers == null) chambers = new List<bool>();
            if (bets == null) bets = new List<RouletteBet>();
            if (watchers == null) watchers = new List<Pawn>();
        }
    }
}
