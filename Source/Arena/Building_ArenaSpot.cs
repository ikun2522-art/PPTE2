using System.Collections.Generic;
using RimWorld;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 斗兽点：选中建筑后直接在检视面板给出「组织斗兽」按钮，不再必须先选殖民者再去右键。
    /// </summary>
    public class Building_ArenaSpot : Building
    {
        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (var gizmo in base.GetGizmos()) yield return gizmo;
            yield return new Command_Action
            {
                defaultLabel = "PPTE2_ArenaOption".Translate(),
                defaultDesc = "PPTE2_ArenaPanelHint".Translate(),
                icon = def.uiIcon,
                action = () => Find.WindowStack.Add(new Window_ArenaSetup(FindOrganizer(), this))
            };
        }

        /// <summary>优先用当前选中的殖民者；选中建筑时没有选中殖民者，就取地图上第一个可行动的殖民者。</summary>
        private Pawn FindOrganizer()
        {
            var selected = Find.Selector.SelectedPawns;
            for (int i = 0; i < selected.Count; i++)
                if (selected[i] != null && selected[i].IsColonistPlayerControlled && selected[i].Map == Map)
                    return selected[i];
            var colonists = Map?.mapPawns?.FreeColonistsSpawned;
            if (colonists != null)
                for (int i = 0; i < colonists.Count; i++)
                {
                    var c = colonists[i];
                    if (c != null && !c.Dead && !c.Downed) return c;
                }
            return null;
        }
    }
}
