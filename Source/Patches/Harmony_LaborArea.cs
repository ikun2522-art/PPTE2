using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 囚犯劳作区的补丁，共三件事：
    ///
    /// 1. AreaManager 注册（PatchAll 自动应用）：新地图 AddStartingAreas 与老存档
    ///    ExposeData(PostLoadInit) 各补一次 Area_PrisonerLabor（照 vanilla Biotech
    ///    PollutionClear 的补区模式）。
    ///
    /// 2. 存档安全（v2.4.1）：自定义 Area 子类绝不能写进 map/areaManager 的存档节点。
    ///    原版读档对"找不到的 Area 类"零容错 —— ScribeExtractor 只会给 Thing/Hediff/Ability/Thought
    ///    找替代类型，Area 退化成抽象基类后抛异常，结果往 areas 里塞一个 null，紧接着
    ///    UpdateAllAreasLinks() 解引用 null → 整条 areaManager 读档失败变成 null，
    ///    地图永久损坏（详见 <see cref="MapComponent_PrisonerLaborArea"/> 的注释）。
    ///    所以保存时把本区域从 AllAreas 里临时摘掉，格子另存进 MapComponent；
    ///    另加一个 Finalizer 兜住"存档里已经有旧版区域节点"的情况。
    ///
    /// 3. 殖民者避让（手动 Apply，必须在 Defs 加载之后调用 —— 见 <see cref="PPTELateInit"/>，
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

    /// <summary>
    /// 区域读档/存档的唯一入口补丁。
    ///  - Saving：临时摘掉 Area_PrisonerLabor，使存档里不再出现
    ///    <c>Class="PrisonersPayToEat2.Area_PrisonerLabor"</c>；写完（含异常）必定放回原位置。
    ///  - PostLoadInit：补建区域并从 <see cref="MapComponent_PrisonerLaborArea"/> 恢复格子。
    ///  - Finalizer：如果 areas 里出现 null（缺失区域类），清掉并补回链接、吞掉异常，
    ///    避免整条 areaManager 被读成 null。
    /// </summary>
    [HarmonyPatch(typeof(AreaManager), nameof(AreaManager.ExposeData))]
    public static class Patch_AreaManager_ExposeData
    {
        private static readonly AccessTools.FieldRef<AreaManager, List<Area>> AreasRef =
            AccessTools.FieldRefAccess<AreaManager, List<Area>>("areas");

        /// <summary>摘掉时的原位置（index &lt; 0 = 没摘）。</summary>
        public struct StripState
        {
            public Area area;
            public int index;
        }

        [HarmonyPrefix]
        public static void Prefix(AreaManager __instance, out StripState __state)
        {
            __state = default;
            if (Scribe.mode != LoadSaveMode.Saving || __instance == null) return;
            var areas = AreasRef(__instance);
            if (areas == null) return;
            for (int i = areas.Count - 1; i >= 0; i--)
            {
                if (!(areas[i] is Area_PrisonerLabor labor)) continue;
                __state.area = labor;
                __state.index = i;
                areas.RemoveAt(i);
            }
        }

        [HarmonyPostfix]
        public static void Postfix(AreaManager __instance, StripState __state) => Finish(__instance, __state);

        [HarmonyFinalizer]
        public static Exception Finalizer(AreaManager __instance, StripState __state, Exception __exception)
        {
            if (__exception != null && __instance != null)
            {
                var areas = AreasRef(__instance);
                if (areas != null)
                {
                    int removed = areas.RemoveAll(a => a == null);
                    if (removed > 0)
                    {
                        // 原版那句 UpdateAllAreasLinks() 没能执行（异常就抛在它身上），这里补上
                        for (int i = 0; i < areas.Count; i++)
                            areas[i].areaManager = __instance;
                        Log.Warning($"[PPTE2] dropped {removed} area(s) whose class no longer exists (a mod was removed). Map kept intact.");
                        __exception = null;
                    }
                }
            }
            Finish(__instance, __state);
            return __exception;
        }

        private static void Finish(AreaManager mgr, StripState state)
        {
            if (mgr == null) return;

            // 放回保存时摘掉的区域
            if (state.area != null)
            {
                var areas = AreasRef(mgr);
                if (areas != null)
                {
                    bool present = false;
                    for (int i = 0; i < areas.Count; i++)
                        if (ReferenceEquals(areas[i], state.area)) { present = true; break; }
                    if (!present)
                    {
                        int index = state.index < 0 ? areas.Count : Math.Min(state.index, areas.Count);
                        areas.Insert(index, state.area);
                    }
                }
            }

            // 读档后补建区域（老存档 / 卸载后重装都走这里）
            if (Scribe.mode == LoadSaveMode.PostLoadInit) LaborAreaColonistBlock.EnsureArea(mgr);
        }
    }

    /// <summary>
    /// 保存地图前，把劳作区当前格子抄进 <see cref="MapComponent_PrisonerLaborArea"/>。
    /// 必须是 Prefix：Map.ExposeData 内部的 ExposeComponents() 早于 areaManager 的序列化，
    /// 而 GameComponent 更早（ExposeSmallComponents 在 maps 之前），都来不及写。
    /// </summary>
    [HarmonyPatch(typeof(Map), nameof(Map.ExposeData))]
    public static class Patch_Map_ExposeDataSnapshot
    {
        [HarmonyPrefix]
        public static void Prefix(Map __instance)
        {
            if (Scribe.mode != LoadSaveMode.Saving || __instance == null) return;
            var comp = __instance.GetComponent<MapComponent_PrisonerLaborArea>();
            if (comp == null) return;
            comp.cells.Clear();
            var area = __instance.areaManager?.Get<Area_PrisonerLabor>();
            if (area == null) return;
            var indices = __instance.cellIndices;
            foreach (var c in area.ActiveCells)
                comp.cells.Add(indices.CellToIndex(c));
        }
    }

    public static class LaborAreaColonistBlock
    {
        // v2.4.4：劳作区引用按 Map 缓存。InLaborArea 挂在约 194 个 WorkGiver 方法的 postfix 上，
        // 玩家派系 pawn 每次工作扫描的每个候选格/物都会调到；旧实现每次调用都做
        // areaManager.Get<T>() 的 AllAreas 线性遍历，是本 MOD 在主循环里最贵的一段代码。
        // 区域创建后永不移除（Mutable=false），缓存安全；ConditionalWeakTable 在地图销毁后
        // 自动释放条目，不会滞留 Map 引用。
        private static readonly ConditionalWeakTable<Map, Area_PrisonerLabor> areaCache =
            new ConditionalWeakTable<Map, Area_PrisonerLabor>();

        /// <summary>取某图的劳作区（带缓存；区域还没创建时返回 null 且不缓存，下次重试）。</summary>
        public static Area_PrisonerLabor AreaFor(Map map)
        {
            if (map == null) return null;
            if (areaCache.TryGetValue(map, out var cached) && cached != null) return cached;
            var area = map.areaManager?.Get<Area_PrisonerLabor>();
            if (area != null)
            {
                areaCache.Remove(map);
                areaCache.Add(map, area);
            }
            return area;
        }

        private static void CacheArea(Map map, Area_PrisonerLabor area)
        {
            if (map == null || area == null) return;
            areaCache.Remove(map);
            areaCache.Add(map, area);
        }

        public static void EnsureArea(AreaManager mgr)
        {
            if (mgr == null) return;
            var area = mgr.Get<Area_PrisonerLabor>();
            if (area != null)
            {
                CacheArea(mgr.map, area); // 旧版存档里区域节点仍在，格子已经随区域一起读出来了
                return;
            }
            area = new Area_PrisonerLabor(mgr);
            mgr.AllAreas.Add(area);
            CacheArea(mgr.map, area);

            // 新版存档：区域本体不落盘，格子从 MapComponent 恢复
            var comp = mgr.map?.GetComponent<MapComponent_PrisonerLaborArea>();
            if (comp == null || comp.cells.Count == 0) return;
            var indices = mgr.map.cellIndices;
            int limit = indices.NumGridCells;
            for (int i = 0; i < comp.cells.Count; i++)
            {
                int index = comp.cells[i];
                if (index < 0 || index >= limit) continue;
                area[index] = true;
            }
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
            // v2.4.3：GetMethod 也放进 try——其他 MOD 的 WorkGiver 若声明了同名不同签名的新
            // 重载（非 override），GetMethod 会抛 AmbiguousMatchException；在 try 外的话
            // PPTELateInit 静态构造整体崩溃，后续所有兼容补丁（劳作区/卫生/娱乐条）全失效。
            try
            {
                var m = type.GetMethod(name,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (m == null) return 0;
                harmony.Patch(m, postfix: postfix);
                return 1;
            }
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
            var area = AreaFor(map); // v2.4.4：按图缓存，替代每次 Get<T> 的线性扫描
            return area != null && area[c];
        }
    }
}
