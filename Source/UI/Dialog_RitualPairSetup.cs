using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// 仿文化 DLC 仪式选人窗口：直接继承 Dialog_BeginLordJob，拿到 845×740 的仪式窗口骨架、
    /// 标题/描述/底部确认取消按钮和红色阻断提示。左列用原版仪式风格的肖像分组，
    /// 右列是两张角色卡 + 子类自己的赛制/装弹选项。
    /// </summary>
    public abstract class Dialog_RitualPairSetup : Dialog_BeginLordJob
    {
        protected readonly Pawn organizer;
        protected Pawn a, b;
        protected int selectedSlot;

        private Vector2 candidateScroll;
        private readonly List<Pawn> candidates = new List<Pawn>();

        protected abstract string TitleKey { get; }
        protected abstract string HintKey { get; }
        protected abstract Texture2D IconTex { get; }
        protected abstract string RulesText { get; }
        protected abstract void DrawOptions(Rect rect);
        protected abstract bool TryStart();
        protected abstract bool Eligible(Pawn p, out string reason);

        public override TaggedString HeaderLabel => TitleKey.Translate();
        public override TaggedString DescriptionLabel => HintKey.Translate();
        public override Texture2D Icon => IconTex;
        public override TaggedString OkButtonLabel => "PPTE2_PairSetupStart".Translate();
        public override TaggedString CancelButtonLabel => "PPTE2_PairSetupCancel".Translate();

        protected virtual string ExtraRulesText => null;

        protected Dialog_RitualPairSetup(Pawn organizer) : base(null)
        {
            this.organizer = organizer;
            // Dialog_BeginLordJob.WindowUpdate() 会无条件调用 participantsDrawer.WindowUpdate()，
            // 传 null 会每帧空引用。这里放一个空实现，真正的左列由本类重写。
            participantsDrawer = new NoopRoleWidget();
            // Dialog_BeginLordJob 的构造函数只在文化 DLC 开启时才设置这些窗口属性，
            // 本 MOD 不强制要求 DLC，所以这里自己设一遍。
            doCloseX = true;
            closeOnClickedOutside = true;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        private sealed class NoopRoleWidget : IPawnRoleSelectionWidget
        {
            public void DrawPawnList(Rect listRectPawns) { }
            public void WindowUpdate() { }
        }

        protected override IEnumerable<string> BlockingIssues()
        {
            if (a == null) yield return "PPTE2_PairSetupNeedA".Translate();
            if (b == null) yield return "PPTE2_PairSetupNeedB".Translate();
            if (a != null && a == b) yield return "PPTE2_PairSetupSamePawn".Translate();
            if (a != null && !Eligible(a, out var reasonA))
                yield return reasonA ?? "PPTE2_ArenaNA_Generic".Translate();
            if (b != null && b != a && !Eligible(b, out var reasonB))
                yield return reasonB ?? "PPTE2_ArenaNA_Generic".Translate();
        }

        protected override void Start()
        {
            if (TryStart()) Close();
        }

        // ================= 左列：仪式风格肖像分组 =================

        public override void DoLeftColumn(ref RectDivider layout)
        {
            var rect = (Rect)layout;
            RefreshCandidates();
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Widgets.Label(new Rect(rect.x, rect.y, rect.width, 24f),
                "PPTE2_PairSetupCandidates".Translate());

            var listRect = new Rect(rect.x, rect.y + 26f, rect.width, rect.height - 26f);
            float viewWidth = Mathf.Max(1f, listRect.width - 16f);
            var groups = LayoutGroups(viewWidth);
            float viewHeight = 8f;
            for (int i = 0; i < groups.Count; i++)
                viewHeight = Mathf.Max(viewHeight, groups[i].boxRect.yMax + 10f);

            var view = new Rect(0f, 0f, viewWidth, viewHeight);
            Widgets.BeginScrollView(listRect, ref candidateScroll, view);
            for (int i = 0; i < groups.Count; i++) DrawGroup(groups[i]);
            Widgets.EndScrollView();
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
        }

        private class GroupLayout
        {
            public string label;
            public List<Pawn> pawns;
            public int slot; // -1 = 未参加池
            public int cols;
            public Rect headerRect;
            public Rect boxRect;
        }

        private List<GroupLayout> LayoutGroups(float width)
        {
            var groups = new List<GroupLayout>();
            float curX = 0f, curY = 0f, rowHeight = 0f;
            AddGroup(groups, ref curX, ref curY, ref rowHeight, width,
                "PPTE2_PairSetupFighterA".Translate(), a != null ? new List<Pawn> { a } : new List<Pawn>(), 0);
            AddGroup(groups, ref curX, ref curY, ref rowHeight, width,
                "PPTE2_PairSetupFighterB".Translate(), b != null ? new List<Pawn> { b } : new List<Pawn>(), 1);

            var pool = new List<Pawn>();
            for (int i = 0; i < candidates.Count; i++)
            {
                var p = candidates[i];
                if (p != a && p != b) pool.Add(p);
            }
            AddGroup(groups, ref curX, ref curY, ref rowHeight, width,
                "PPTE2_PairSetupPool".Translate(), pool, -1);
            return groups;
        }

        private void AddGroup(List<GroupLayout> groups, ref float curX, ref float curY, ref float rowHeight,
            float width, string label, List<Pawn> pawns, int slot)
        {
            int perRow = Mathf.Max(1, Mathf.FloorToInt((width - 8f) / 54f));
            int slots = slot >= 0 ? 1 : Mathf.Max(1, pawns.Count);
            int cols = Mathf.Min(perRow, slots);
            int rows = Mathf.CeilToInt((float)slots / cols);
            float boxW = cols * 50f + (cols - 1) * 4f + 8f;
            float boxH = rows * 70f + (rows - 1) * 4f + 8f;
            float groupW = Mathf.Max(boxW, Text.CalcSize(label).x + 70f);

            if (curX > 0f && curX + groupW + 26f > width)
            {
                curY += rowHeight;
                curX = 0f;
                rowHeight = 0f;
            }

            groups.Add(new GroupLayout
            {
                label = label,
                pawns = pawns,
                slot = slot,
                cols = cols,
                headerRect = new Rect(curX, curY, groupW, 22f),
                boxRect = new Rect(curX, curY + 24f, boxW, boxH)
            });
            curX += groupW + 26f;
            rowHeight = Mathf.Max(rowHeight, 24f + boxH + 10f);
        }

        private void DrawGroup(GroupLayout g)
        {
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = g.slot >= 0 && selectedSlot == g.slot
                ? new Color(1f, 0.88f, 0.45f)
                : Color.white;
            Widgets.Label(g.headerRect, g.label);
            GUI.color = Color.white;
            Widgets.DrawRectFast(g.boxRect, Widgets.MenuSectionBGFillColor);

            var inner = g.boxRect.ContractedBy(4f);
            if (g.slot >= 0)
            {
                var r = new Rect(inner.x, inner.y, 50f, 70f);
                if (g.pawns.Count > 0) DrawPortrait(r, g.pawns[0], true, g.slot);
                else DrawEmptySlot(r, g.slot);
                return;
            }

            if (g.pawns.Count == 0)
            {
                DrawEmptySlot(new Rect(inner.x, inner.y, 50f, 70f), -1);
                return;
            }
            for (int i = 0; i < g.pawns.Count; i++)
            {
                int col = i % g.cols;
                int row = i / g.cols;
                var r = new Rect(inner.x + col * 54f, inner.y + row * 74f, 50f, 70f);
                DrawPortrait(r, g.pawns[i], false, -1);
            }
        }

        private void DrawEmptySlot(Rect rect, int slot)
        {
            Widgets.DrawRectFast(rect, new Color(0.12f, 0.12f, 0.12f, 1f));
            DrawBorder(rect, new Color(0.35f, 0.35f, 0.35f, 1f), 1f);
            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = new Color(0.55f, 0.55f, 0.5f);
            Widgets.Label(rect, "+");
            GUI.color = Color.white;
            if (Widgets.ButtonInvisible(rect) && slot >= 0) selectedSlot = slot;
            TooltipHandler.TipRegion(rect, slot >= 0
                ? "PPTE2_PairSetupEmptyRole".Translate()
                : "PPTE2_PairSetupNoCandidates".Translate());
        }

        private void DrawPortrait(Rect rect, Pawn p, bool assigned, int slot)
        {
            if (p == null) return;
            bool eligible = Eligible(p, out var reason);
            var portraitRect = new Rect(rect.x, rect.y, 50f, 50f);
            var labelRect = new Rect(rect.x, rect.y + 50f, 50f, 20f);

            Widgets.DrawRectFast(rect, new Color(0.1f, 0.1f, 0.1f, 1f));
            if (p.Spawned)
            {
                var tex = PortraitsCache.Get(p, new Vector2(100f, 100f), Rot4.South,
                    new Vector3(0f, 0f, 0.1f), 1.5f);
                if (tex != null)
                {
                    if (!eligible) GUI.color = new Color(0.45f, 0.45f, 0.45f, 1f);
                    GUI.DrawTexture(portraitRect, tex, ScaleMode.ScaleToFit, true);
                    GUI.color = Color.white;
                }
            }
            else
            {
                Text.Font = GameFont.Medium;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.gray;
                Widgets.Label(portraitRect, "?");
                GUI.color = Color.white;
            }

            Widgets.DrawRectFast(labelRect, Widgets.WindowBGFillColor);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = eligible ? Color.white : Color.gray;
            Widgets.LabelFit(labelRect, p.LabelShortCap);
            GUI.color = Color.white;

            if (assigned) Widgets.DrawHighlightSelected(portraitRect);
            if (Mouse.IsOver(rect)) Widgets.DrawHighlight(rect);

            if (Widgets.ButtonInvisible(rect))
            {
                if (assigned) selectedSlot = slot;
                else OnCandidateClicked(p);
            }
            if (Mouse.IsOver(rect) && Event.current.type == EventType.MouseDown && Event.current.button == 1)
            {
                RemovePawn(p);
                Event.current.Use();
            }

            string tip = p.LabelShortCap + "\n"
                + "PPTE2_PairSetupTicketLine".Translate(
                    (PrisonersPayToEat2Manager.Current?.Balance(p) ?? 0f).ToString("0.##"), PPTEName.Ticket)
                + "\n" + "PPTE2_PairSetupMelee".Translate(MeleeLevel(p));
            if (!eligible) tip += "\n" + (reason ?? "PPTE2_ArenaNA_Generic".Translate());
            else tip += "\n" + "PPTE2_PairSetupAssignHint".Translate();
            TooltipHandler.TipRegion(rect, tip);
        }

        private void RefreshCandidates()
        {
            candidates.Clear();
            var map = organizer?.Map ?? Find.CurrentMap;
            if (map == null) return;
            var list = map.mapPawns.PrisonersOfColonySpawned;
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                if (p == null || p.Dead || !p.Spawned) continue;
                candidates.Add(p);
            }
            var eligibleIds = new HashSet<int>();
            for (int i = 0; i < candidates.Count; i++)
                if (Eligible(candidates[i], out _)) eligibleIds.Add(candidates[i].thingIDNumber);
            candidates.Sort((x, y) =>
            {
                bool ex = eligibleIds.Contains(x.thingIDNumber);
                bool ey = eligibleIds.Contains(y.thingIDNumber);
                if (ex != ey) return ex ? -1 : 1;
                return string.Compare(x.LabelShortCap, y.LabelShortCap);
            });        }

        private void OnCandidateClicked(Pawn p)
        {
            if (!Eligible(p, out var reason))
            {
                Messages.Message(reason ?? "PPTE2_ArenaNA_Generic".Translate(),
                    MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (p == a) { a = null; selectedSlot = 0; return; }
            if (p == b) { b = null; selectedSlot = 1; return; }
            if (selectedSlot == 0)
            {
                if (p == b) b = null;
                a = p;
                selectedSlot = b == null ? 1 : 0;
            }
            else
            {
                if (p == a) a = null;
                b = p;
                selectedSlot = a == null ? 0 : 1;
            }
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
        }

        private void RemovePawn(Pawn p)
        {
            if (p == null) return;
            bool removed = false;
            if (p == a) { a = null; selectedSlot = 0; removed = true; }
            if (p == b) { b = null; selectedSlot = 1; removed = true; }
            if (removed) SoundDefOf.Tick_Low.PlayOneShotOnCamera();
        }

        private static int MeleeLevel(Pawn p)
            => p?.skills?.GetSkill(SkillDefOf.Melee)?.Level ?? 0;

        // ================= 右列：角色卡 + 子类选项 =================

        public override void DoRightColumn(ref RectDivider layout)
        {
            var rect = (Rect)layout;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;

            float gap = 12f;
            float cardW = (rect.width - gap) / 2f;
            float cardH = 132f;
            DrawRoleCard(new Rect(rect.x, rect.y, cardW, cardH), a, 0);
            DrawRoleCard(new Rect(rect.x + cardW + gap, rect.y, cardW, cardH), b, 1);

            float y = rect.y + cardH + gap;
            var optionsRect = new Rect(rect.x, y, rect.width, 190f);
            Widgets.DrawMenuSection(optionsRect);
            DrawOptions(optionsRect.ContractedBy(8f));

            y = optionsRect.yMax + 10f;
            var rules = RulesText;
            if (!string.IsNullOrEmpty(rules))
            {
                Widgets.Label(new Rect(rect.x, y, rect.width, 22f), "PPTE2_PairSetupRules".Translate());
                float h = Text.CalcHeight(rules, rect.width);
                GUI.color = new Color(0.78f, 0.78f, 0.72f);
                Widgets.Label(new Rect(rect.x, y + 24f, rect.width, h), rules);
                GUI.color = Color.white;
                y += 24f + h;
            }
            if (!string.IsNullOrEmpty(ExtraRulesText))
            {
                float h = Text.CalcHeight(ExtraRulesText, rect.width);
                GUI.color = new Color(0.78f, 0.72f, 0.62f);
                Widgets.Label(new Rect(rect.x, y + 4f, rect.width, h), ExtraRulesText);
                GUI.color = Color.white;
                y += 4f + h;
            }

            if (!string.IsNullOrEmpty(SummaryText))
            {
                float sy = Mathf.Max(y + 8f, rect.yMax - 30f);
                GUI.color = new Color(0.95f, 0.9f, 0.7f);
                Widgets.Label(new Rect(rect.x, sy, rect.width, 28f), SummaryText);
                GUI.color = Color.white;
            }
        }

        protected virtual string SummaryText
        {
            get
            {
                if (a == null || b == null) return null;
                return "PPTE2_ArenaPanelMatchup".Translate(a.LabelShortCap, b.LabelShortCap);
            }
        }

        private void DrawRoleCard(Rect rect, Pawn p, int slot)
        {
            Widgets.DrawMenuSection(rect);
            if (selectedSlot == slot) DrawBorder(rect, new Color(1f, 0.87f, 0.4f, 1f), 2f);

            var headerRect = new Rect(rect.x + 8f, rect.y + 6f, rect.width - 16f, 22f);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = slot == 0 ? new Color(0.68f, 0.85f, 1f) : new Color(1f, 0.72f, 0.66f);
            Widgets.Label(headerRect, (slot == 0 ? "PPTE2_PairSetupFighterA" : "PPTE2_PairSetupFighterB").Translate());
            GUI.color = Color.white;
            if (Widgets.ButtonInvisible(headerRect)) selectedSlot = slot;

            var port = new Rect(rect.x + 8f, rect.y + 32f, 64f, 64f);
            Widgets.DrawRectFast(port, new Color(0.1f, 0.1f, 0.1f, 1f));
            if (p != null && p.Spawned)
            {
                var tex = PortraitsCache.Get(p, new Vector2(128f, 128f), Rot4.South,
                    new Vector3(0f, 0f, 0.1f), 1.5f);
                if (tex != null) GUI.DrawTexture(port, tex, ScaleMode.ScaleToFit, true);
            }
            else
            {
                Text.Font = GameFont.Medium;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.gray;
                Widgets.Label(port, "+");
                GUI.color = Color.white;
            }
            DrawBorder(port, new Color(0.4f, 0.4f, 0.4f, 1f), 1f);
            if (Widgets.ButtonInvisible(port)) selectedSlot = slot;

            float tx = port.xMax + 8f;
            float tw = rect.xMax - tx - 8f;
            if (p != null)
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
                Widgets.LabelEllipses(new Rect(tx, port.y, tw, 24f), p.LabelShortCap);
                GUI.color = new Color(0.9f, 0.85f, 0.6f);
                Widgets.Label(new Rect(tx, port.y + 24f, tw, 22f),
                    "PPTE2_PairSetupTicketLine".Translate(
                        (PrisonersPayToEat2Manager.Current?.Balance(p) ?? 0f).ToString("0.##"), PPTEName.Ticket));
                GUI.color = new Color(0.78f, 0.82f, 0.78f);
                Widgets.Label(new Rect(tx, port.y + 44f, tw, 22f),
                    "PPTE2_PairSetupMelee".Translate(MeleeLevel(p)));
                GUI.color = Color.white;
                var remove = new Rect(rect.xMax - 68f, rect.yMax - 28f, 60f, 22f);
                if (Widgets.ButtonText(remove, "PPTE2_PairSetupRemove".Translate())) RemovePawn(p);
            }
            else
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = new Color(0.68f, 0.68f, 0.62f);
                Widgets.Label(new Rect(tx, port.y + 20f, tw, 44f), "PPTE2_PairSetupEmptyRole".Translate());
                GUI.color = Color.white;
            }
        }

        private static void DrawBorder(Rect rect, Color color, float thickness)
        {
            Widgets.DrawRectFast(new Rect(rect.x, rect.y, rect.width, thickness), color);
            Widgets.DrawRectFast(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
            Widgets.DrawRectFast(new Rect(rect.x, rect.y, thickness, rect.height), color);
            Widgets.DrawRectFast(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
        }
    }
}
