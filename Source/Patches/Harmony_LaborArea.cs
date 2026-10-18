using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 囚犯劳作区的两块补丁：
    ///
    /// 1. AreaManager 注册（PatchAll 自动应用）：新地图 AddStartingAreas 与老存档
    ///    ExposeData(PostLoadInit) 各补一次 Area_PrisonerLabor（照 vanilla Biotech
    ///    PollutionClear 的补区模式）。
    ///
    /// 2. 殖民者避让（手动 Apply，必须在 Defs 加载之后调用 —— 见 <see cref="PPTELateInit"/>，
    ///    切勿移回 Mod 构造函数）：劳作区语义是"禁止殖民者在此工作"。
    ///    HasJobOnThing/HasJobOnCell 是虚方法且各 WorkGiver 大量 override，补丁基类拦不到
    ///    override，所以在启动时枚举 WorkGiver_Scanner 的全部子类，给每个自己声明的
    ///    HasJobOnThing/HasJobOnCell 打 postfix（MOD 新增 WorkGiver 同样覆盖）。
    ///    拦截对象是玩家派系的自由工作者：殖民者、奴隶、机械体。囚犯不受影响。
    /// </summary>
    [HarmonyPatch(typeof(AreaManager), nameof(AreaManager.AddStartingAreas))]
    public static class Patch_AreaManager_StartingAreas
    {
        [HarmonyPostfix]
        public static void Postfix(AreaManager __instance) => LaborAreaColonistBlock.EnsureArea(__instance);
    }

    [HarmonyPatch(typeof(AreaManager), nameof(AreaManager.ExposeData))]
    public static class Patch_AreaManager_ExposeData
    {
        [HarmonyPostfix]
        public static void Postfix(AreaManager __instance)
        {
            if (Scribe.mode == LoadSaveMode.PostLoadInit) LaborAreaColonistBlock.EnsureArea(__instance);
        }
    }

    public static class LaborAreaColonistBlock
    {
        public static void EnsureArea(AreaManager mgr)
        {
            if (mgr == null) return;
            if (mgr.Get<Area_PrisonerLabor>() != null) return;
            mgr.AllAreas.Add(new Area_PrisonerLabor(mgr));
        }

        /// <summary>
        /// 给 WorkGiver_Scanner 及其全部子类的 HasJobOnThing/HasJobOnCell/JobOnThing/JobOnCell
        /// 打 postfix。
        ///
        /// 四个方法都要补，原因：
        ///  - 很多 WorkGiver 只重写 JobOnThing（搬运/采矿/割除/建造/DoBill 等 29 个），
        ///    HasJobOnThing 用基类实现。只补子类"自己声明"的 HasJobOnThing 会整类漏掉；
        ///  - 有些 HasJobOnThing 重写不调用 JobOnThing（自己写判定），所以 HasJobOn* 也要补；
        ///  - JobOn* 还会被工作优先级浮窗等路径直接调用。
        /// 基类自身的声明（DeclaredOnly）单独补一次，兜住所有"未重写"的子类。
        /// </summary>
        public static void Apply(Harmony harmony)
        {
            var hasThing = new HarmonyMethod(typeof(LaborAreaColonistBlock), nameof(HasJobOnThingPostfix));
            var hasCell = new HarmonyMethod(typeof(LaborAreaColonistBlock), nameof(HasJobOnCellPostfix));
            var jobThing = new HarmonyMethod(typeof(LaborAreaColonistBlock), nameof(JobOnThingPostfix));
            var jobCell = new HarmonyMethod(typeof(LaborAreaColonistBlock), nameof(JobOnCellPostfix));

            int patched = 0;
            var baseType = typeof(WorkGiver_Scanner);
            patched += PatchIfDeclared(harmony, baseType, "HasJobOnThing", hasThing);
            patched += PatchIfDeclared(harmony, baseType, "HasJobOnCell", hasCell);
            patched += PatchIfDeclared(harmony, baseType, "JobOnThing", jobThing);
            patched += PatchIfDeclared(harmony, baseType, "JobOnCell", jobCell);

            foreach (var type in GenTypes.AllTypes)
            {
                if (type == null || type == baseType || !baseType.IsAssignableFrom(type)) continue;
                patched += PatchIfDeclared(harmony, type, "HasJobOnThing", hasThing);
                patched += PatchIfDeclared(harmony, type, "HasJobOnCell", hasCell);
                patched += PatchIfDeclared(harmony, type, "JobOnThing", jobThing);
                patched += PatchIfDeclared(harmony, type, "JobOnCell", jobCell);
            }
            Log.Message($"[PrisonersPayToEat2] labor-area work-block patches applied: {patched}");
        }

        private static int PatchIfDeclared(Harmony harmony, Type type, string name, HarmonyMethod postfix)
        {
            MethodInfo m = type.GetMethod(name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (m == null) return 0;
            try { harmony.Patch(m, postfix: postfix); return 1; }
            catch (Exception ex)
            {
                Log.Warning($"[PPTE2] labor-area patch on {type.Name}.{name} failed: {ex.Message}");
                return 0;
            }
        }

        /// <summary>
        /// 原方法的参数按位置注入（__0/__1）：不同 WorkGiver 的 override 参数名并不统一
        /// （pawn / p / worker …），按名字注入会在打补丁时抛异常，那个 WorkGiver 就悄悄漏掉了。
        /// </summary>
        public static void HasJobOnThingPostfix(Pawn __0, Thing __1, ref bool __result)
        {
            if (__1 != null) BlockIfLaborArea(__0, __1.PositionHeld, ref __result);
        }

        public static void HasJobOnCellPostfix(Pawn __0, IntVec3 __1, ref bool __result)
        {
            BlockIfLaborArea(__0, __1, ref __result);
        }

        public static void JobOnThingPostfix(Pawn __0, Thing __1, ref Job __result)
        {
            if (__result == null || __1 == null) return;
            if (InLaborArea(__0, __1.PositionHeld)) __result = null;
        }

        public static void JobOnCellPostfix(Pawn __0, IntVec3 __1, ref Job __result)
        {
            if (__result == null) return;
            if (InLaborArea(__0, __1)) __result = null;
        }

        private static void BlockIfLaborArea(Pawn pawn, IntVec3 c, ref bool result)
        {
            if (!result) return;
            if (InLaborArea(pawn, c)) result = false;
        }

        /// <summary>
        /// 劳作区语义：玩家派系的自由工作者（殖民者 / 奴隶 / 机械体）不在区内工作，把活留给囚犯。
        /// 不看 <see cref="PrisonerWorkSystem.Active"/>：那是"囚犯是否会来干"的开关，不该影响
        /// 殖民者是否避让——装了 Prison Labor 时 Active 为 false，旧代码会把整块拦截关掉。
        /// </summary>
        private static bool InLaborArea(Pawn pawn, IntVec3 c)
        {
            if (pawn == null || !c.IsValid) return false;
            // 只挡玩家派系的自由工作者；囚犯派系非玩家，天然不受影响
            if (pawn.Faction != Faction.OfPlayer || pawn.IsPrisonerOfColony) return false;
            var map = pawn.MapHeld;
            if (map == null) return false;
            var area = map.areaManager.Get<Area_PrisonerLabor>();
            return area != null && area[c];
        }
    }
}
