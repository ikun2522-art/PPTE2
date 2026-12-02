using System;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 卸载安全：存档里可能留着"当前正在做的 Job 的 JobDef 已经不在了"（本 MOD 的
    /// PPTE2_RequestTickets，或任何被删掉 JobDef 的 MOD）。
    ///
    /// 原版 <c>Pawn_JobTracker.ExposeData</c> 的 PostLoadInit 分支会调用
    /// <c>EndCurrentJob(JobCondition.Errored)</c> 试图清理这种状态，但它在
    /// <c>curJob.def.collideWithPawns</c> 处直接空引用（def 为 null）——
    /// 异常被 PostLoadIniter 吞掉后，这个 pawn 的 curJob 就永远停在 def=null 的状态：
    /// 既不会结束也不会重新派活（<c>JobTrackerTickInterval</c> 只在 curJob == null 时找新工作），
    /// 表现为"某个小人彻底僵住"。
    ///
    /// 这里用 Finalizer 在异常发生后把这种任务清干净（并释放占位），异常本身吞掉；
    /// 没有异常时也顺手清一次，覆盖"driver 类缺失但 def 还在"以外的边角情况。
    /// 只在 PostLoadInit 阶段动手，不影响正常存读档流程。
    /// </summary>
    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.ExposeData))]
    public static class Patch_JobTrackerMissingJobDef
    {
        private static readonly AccessTools.FieldRef<Pawn_JobTracker, Pawn> PawnRef =
            AccessTools.FieldRefAccess<Pawn_JobTracker, Pawn>("pawn");

        [HarmonyFinalizer]
        public static Exception Finalizer(Pawn_JobTracker __instance, Exception __exception)
        {
            if (Scribe.mode != LoadSaveMode.PostLoadInit || __instance == null) return __exception;

            var job = __instance.curJob;
            if (job == null || job.def != null) return __exception;

            var pawn = PawnRef(__instance);
            try
            {
                if (pawn != null) pawn.ClearReservationsForJob(job);
            }
            catch (Exception ex)
            {
                Log.Warning("[PPTE2] failed to clear reservations of a job with a missing def: " + ex.Message);
            }
            __instance.curJob = null;
            __instance.curDriver = null;
            Log.Warning($"[PPTE2] cleared a saved job whose JobDef no longer exists on {pawn.ToStringSafe()}");
            return null;
        }
    }

    /// <summary>
    /// 已经坏掉的存档抢救：如果某张地图读档后 <c>areaManager</c> 为 null（旧版本被"区域类缺失"
    /// 打坏后玩家又存了一次档，存档里根本没有 areaManager 节点），地图会被永久废掉。
    /// 这里在 PostLoadInit 重建一个默认 AreaManager（含原版家区/屋顶区等），至少让地图能继续玩。
    /// </summary>
    [HarmonyPatch(typeof(Map), nameof(Map.ExposeData))]
    public static class Patch_Map_MissingAreaManagerRecovery
    {
        [HarmonyPostfix]
        public static void Postfix(Map __instance)
        {
            if (Scribe.mode != LoadSaveMode.PostLoadInit || __instance == null) return;
            if (__instance.areaManager != null) return;

            Log.Warning("[PPTE2] map had no areaManager (damaged save). Recreating default areas so the map stays playable.");
            try
            {
                __instance.areaManager = new AreaManager(__instance);
                __instance.areaManager.AddStartingAreas();
            }
            catch (Exception ex)
            {
                Log.Error("[PPTE2] failed to recreate areaManager: " + ex);
            }
        }
    }
}
