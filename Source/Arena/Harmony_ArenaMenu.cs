using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using System.Reflection;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 斗兽场入口（v2.5.0）：选中殖民者右键一名囚犯 → 「组织斗兽…」→ 目标器点选对手 →
    /// 赛制弹窗（点到为止 / 死斗）→ <see cref="ArenaFightTracker.TryStartFight"/>。
    ///
    /// 挂在 1.7 的 FloatMenuMakerMap.GetOptions 上（右键菜单的总装配口）；ClickedPawns
    /// 里找到囚犯才追加选项，其余右键（空地/建筑/物品）零分配直接返回。
    /// 注：GetOptions 带 ref FloatMenuContext 参数，按 AI_DEV_NOTES §7.9 用
    /// TargetMethod() 静态解析而非特性构造参数。
    /// </summary>
    [HarmonyPatch]
    public static class Harmony_ArenaMenu
    {
        private static MethodBase TargetMethod() => AccessTools.Method(typeof(FloatMenuMakerMap), "GetOptions");

        [HarmonyPostfix]
        public static void Postfix(ref FloatMenuContext __2, List<FloatMenuOption> __result)
        {
            var s = PrisonersPayToEat2Mod.Settings;
            if (s == null || !s.enableArena || __result == null) return;
            var ctx = __2;
            if (ctx == null) return;

            // 右键目标里找到第一个殖民地囚犯
            var clicked = ctx.ClickedPawns;
            if (clicked == null || clicked.Count == 0) return;
            Pawn prisoner = null;
            for (int i = 0; i < clicked.Count; i++)
            {
                var p = clicked[i];
                if (p != null && p.IsPrisonerOfColony) { prisoner = p; break; }
            }
            if (prisoner == null) return;

            // 组织者 = 当前选中的玩家殖民者（右键发起者）
            var organizer = ctx.FirstSelectedPawn;
            if (organizer == null || !organizer.IsColonistPlayerControlled) return;

            int now = Find.TickManager.TicksGame;
            // 斗兽点：比赛必须有场地（仿文化 DLC 仪式点）；取距该囚犯最近的一个
            var spot = ArenaFightTracker.FindArenaSpot(prisoner.Map, prisoner.Position);
            string reasonKey = ArenaFightTracker.FightInProgress
                ? "PPTE2_ArenaNA_InProgress"
                : spot == null
                ? "PPTE2_ArenaNA_NoSpot"
                : ArenaFightTracker.IneligibilityKey(prisoner, now);
            if (reasonKey != null)
            {
                // 灰显选项 + 原因（vanilla 惯例：禁用项仍显示在菜单里）。
                // 统一传囚犯名参数：部分原因键（如冷却）带 {0} 占位，不带的键传参无害。
                __result.Add(new FloatMenuOption(
                    "PPTE2_ArenaOption".Translate() + " (" + reasonKey.Translate(prisoner.LabelShortCap) + ")", null)
                { Disabled = true });
                return;
            }

            __result.Add(new FloatMenuOption("PPTE2_ArenaOption".Translate(),
                () => BeginOpponentTargeting(organizer, prisoner, spot)));
        }

        /// <summary>目标器点选对手（同图另一名可参赛囚犯）。</summary>
        private static void BeginOpponentTargeting(Pawn organizer, Pawn first, Thing spot)
        {
            Find.Targeter.BeginTargeting(TargetingParameters.ForPawns(),
                t => OnOpponentPicked(organizer, first, t.Pawn, spot), organizer);
            Messages.Message("PPTE2_ArenaChooseOpponent".Translate(first.LabelShortCap),
                first, MessageTypeDefOf.NeutralEvent);
        }

        /// <summary>对手校验（不合格给原因并中止，玩家可重新右键发起）→ 赛制选择弹窗。</summary>
        private static void OnOpponentPicked(Pawn organizer, Pawn first, Pawn opponent, Thing spot)
        {
            if (opponent == null) return;
            if (opponent == first || opponent.Map != first.Map)
            {
                Messages.Message("PPTE2_ArenaInvalidOpponent".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            string key = ArenaFightTracker.IneligibilityKey(opponent, Find.TickManager.TicksGame);
            if (key != null)
            {
                Messages.Message(key.Translate(opponent.LabelShortCap), opponent, MessageTypeDefOf.RejectInput);
                return;
            }

            // 赛制选择：点到为止（倒地即停）/ 死斗（致死，标红）
            Find.WindowStack.Add(new Dialog_MessageBox(
                "PPTE2_ArenaModeText".Translate(first.LabelShortCap, opponent.LabelShortCap),
                "PPTE2_ArenaModeSpar".Translate(),
                () => ArenaFightTracker.TryStartFight(organizer, first, opponent, false, spot),
                "PPTE2_ArenaModeDeath".Translate(),
                () => ArenaFightTracker.TryStartFight(organizer, first, opponent, true, spot),
                "PPTE2_ArenaModeTitle".Translate(), true));
        }
    }
}
