using HarmonyLib;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// Applies the compatibility patches that have to scan or patch other mods' types.
    ///
    /// These deliberately do NOT run from the Mod constructor. <see cref="LaborAreaColonistBlock.Apply"/>
    /// walks <see cref="GenTypes.AllTypes"/> and patches methods declared in every loaded assembly, and
    /// touching a foreign type's method runs that type's static initialiser. At mod-constructor time the
    /// def database is still empty, so a mod that resolves defs from static field initialisers caches
    /// every lookup as null and throws later — RJW resolves ~110 defs that way (see its rjw.xxx class),
    /// which is what breaks world/map generation and pawn rendering when it is loaded alongside us.
    /// [StaticConstructorOnStartup] runs from StaticConstructorOnStartupUtility.CallAll(), i.e. after
    /// defs are loaded and still well before any map or pawn exists, so patching there is harmless.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class PPTELateInit
    {
        static PPTELateInit()
        {
            var harmony = new Harmony(PrisonersPayToEat2Mod.HarmonyId + ".lateinit");
            LaborAreaColonistBlock.Apply(harmony);
            HygieneBridge.Apply(harmony);
            // v2.4.5：RimTalk 联动——注册 pawn 变量与囚犯经济上下文段落（纯注册表写入，无 patch）。
            // 在这里做而非 MOD 构造函数：保证 RimTalk 程序集已加载（About.xml 的 loadAfter 兜底顺序），
            // 且其静态注册表此时已可用，注册一次全局持久。
            RimTalkBridge.RegisterPromptHooks();
            // 囚犯娱乐条：按设置翻转原版 Joy def 的 neverOnPrisoner/colonistsOnly。
            // 必须在 Defs 加载完之后（这里）做，且会和其他 MOD 的同类 XML 补丁共存
            // （装了 Prisoner Recreation 时直接沿用它的改动，见 PrisonerJoyNeedControl）。
            PrisonerJoyNeedControl.Apply(PrisonersPayToEat2Mod.Settings?.enablePrisonerJoyNeed ?? true);
            Log.Message("[PrisonersPayToEat2] deferred compat patches applied (post-defs).");
        }
    }
}
