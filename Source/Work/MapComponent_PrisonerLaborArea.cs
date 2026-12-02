using System.Collections.Generic;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 囚犯劳作区的格子数据（每张地图一个）。
    ///
    /// 为什么不直接让 <see cref="Area_PrisonerLabor"/> 跟着 map/areaManager 存档：
    /// 原版 <c>AreaManager.ExposeData</c> 用 <c>Scribe_Collections.Look(ref areas, "areas", LookMode.Deep)</c>
    /// 保存整个区域列表，而读取时对"找不到的 Area 子类"没有任何容错 ——
    /// <c>ScribeExtractor.GetBestFallbackType</c> 只对 Thing/Hediff/Ability/Thought 有回退，
    /// Area 会退化成抽象基类并抛异常，最后往 areas 里塞一个 null，
    /// 紧接着 <c>UpdateAllAreasLinks()</c> 解引用 null → 整条 areaManager 读档失败变成 null，
    /// 地图永久损坏。也就是说只要我们的自定义区域写进存档，卸载 MOD 就等于毁档。
    ///
    /// 所以：区域本体不进存档（见 Harmony_LaborArea 的保存剥离），格子改由本组件按
    /// 地图 uniqueID 保存。卸载 MOD 后本组件类型找不到 → 原版
    /// <c>Map.FillComponents</c> 的 <c>components.RemoveAll(x => x == null)</c> 会安静丢弃它，
    /// 不会影响地图加载。
    /// </summary>
    public class MapComponent_PrisonerLaborArea : MapComponent
    {
        /// <summary>区域内格子的 cell index 列表（<see cref="CellIndices.CellToIndex(IntVec3)"/>）。</summary>
        public List<int> cells = new List<int>();

        public MapComponent_PrisonerLaborArea(Map map) : base(map) { }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref cells, "PPTE2_laborAreaCells", LookMode.Value);
            if (cells == null) cells = new List<int>();
        }
    }
}
