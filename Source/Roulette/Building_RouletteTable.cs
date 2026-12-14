using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 轮盘赌桌：外观沿用原版 2x2 桌子，建造材料里包含一把左轮。
    /// 建成后左轮存放在桌内的 CompThingContainer 中并绘制在桌面上；
    /// 比赛时被当前囚犯取走，空枪后放回，实弹则掉在桌上/地上。
    /// </summary>
    public class Building_RouletteTable : Building
    {
        public CompThingContainer GunComp => GetComp<CompThingContainer>();
        public Thing Gun => GunComp?.ContainedThing;

        /// <summary>选中赌桌后直接在检视面板给出「组织轮盘赌」按钮。</summary>
        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (var gizmo in base.GetGizmos()) yield return gizmo;
            yield return new Command_Action
            {
                defaultLabel = "PPTE2_RouletteOption".Translate(),
                defaultDesc = "PPTE2_RoulettePanelHint".Translate(),
                icon = def.uiIcon,
                action = () => Find.WindowStack.Add(new Window_RouletteSetup(FindOrganizer(), this))
            };
        }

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

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (!respawningAfterLoad) EnsureGun();
        }

        /// <summary>
        /// 桌子本体由地图网格绘制（MapMeshAndRealTime），这里只把枪动态画在桌面中心，
        /// 不调用 base，避免整张桌子被重复画一遍。
        /// </summary>
        public override void DynamicDrawPhaseAt(DrawPhase phase, Vector3 drawLoc, bool flip = false)
        {
            if (phase != DrawPhase.Draw) return;
            var gun = Gun;
            if (gun?.Graphic == null) return;
            gun.Graphic.Draw(drawLoc + new Vector3(0f, 0.06f, 0f), Rot4.South, gun);
        }

        /// <summary>新建的桌子：补一把左轮（建造材料里已经消耗了一把枪）。</summary>
        public void EnsureGun()
        {
            var comp = GunComp;
            if (comp == null || !comp.Empty) return;
            var def = DefDatabase<ThingDef>.GetNamedSilentFail("Gun_Revolver");
            if (def == null) return;
            comp.innerContainer.TryAdd(ThingMaker.MakeThing(def));
        }
    }
}
