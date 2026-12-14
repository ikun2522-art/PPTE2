using RimWorld;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// The single entry point for all meal-ticket controls of one prisoner (replaces the four
    /// separate gizmos): balance display, give/take tickets, individual configuration, and the
    /// ransom (赎身) request approval.
    ///
    /// v2.4.4 视觉重排：标题栏 = 票图标 + 囚犯名 + 彩色大余额；待玩家批准的请求
    /// （赎身/卖器官/借款）金色高亮置顶——它们是唯一需要玩家处理的事，不该埋在列表中间。
    /// </summary>
    public class Window_PrisonerMenu : Window
    {
        private readonly Pawn _prisoner;

        // v2.5.0：加高以容纳「策反为线人」一行
        public override Vector2 InitialSize => new Vector2(460f, 506f);

        public Window_PrisonerMenu(Pawn prisoner)
        {
            _prisoner = prisoner;
            doCloseX = true;
            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnAccept = false;
            closeOnClickedOutside = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr == null) { Close(); return; } // manager 不可用（理论上不会发生）
            var d = mgr.DataFor(_prisoner);
            var settings = PrisonersPayToEat2Mod.Settings;

            float x = inRect.x;
            float y = inRect.y;
            float w = inRect.width;

            // ===== 标题栏：票图标 + 名字 + 大余额（按 hediff 同一套颜色规则着色） =====
            GUI.DrawTexture(new Rect(x, y, 32f, 32f), PPTETextures.Ticket);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(x + 40f, y + 4f, w - 210f, 32f), _prisoner.LabelShortCap);
            float balance = mgr.Balance(_prisoner);
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = Hediff_MealTickets.ColorFor(balance);
            Widgets.Label(new Rect(x + w - 170f, y + 4f, 170f, 32f),
                balance.ToString("0.##") + " " + PPTEName.Ticket);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
            y += 38f;

            // 欠款 / 父母代付补充行
            float owed = mgr.OutstandingOwed(_prisoner);
            if (owed > 0f)
            {
                GUI.color = new Color(1f, 0.7f, 0.6f);
                Widgets.Label(new Rect(x, y, w, 20f),
                    "PPTE2_OwesLabel".Translate(owed.ToString("0.##"), PPTEName.Ticket));
                GUI.color = Color.white;
                y += 22f;
            }
            if (mgr.ChildParentPayActive(_prisoner))
            {
                GUI.color = new Color(0.75f, 0.9f, 0.75f);
                Widgets.Label(new Rect(x, y, w, 20f), "PPTE2_ParentPayLine".Translate(
                    mgr.ParentTotalBalance(_prisoner).ToString("0.##"), PPTEName.Ticket));
                GUI.color = Color.white;
                y += 22f;
            }
            y += 4f;
            Widgets.DrawLineHorizontal(x, y, w);
            y += 6f;

            // ===== 待批请求（金色高亮置顶；没有则不占位） =====
            bool hasPending = d.ransomRequested || d.organSaleRequested || d.playerLoanRequested
                              || d.fleshSaleRequested || d.implantSaleRequested;
            if (hasPending)
            {
                GUI.color = new Color(1f, 0.85f, 0.45f);
                Widgets.Label(new Rect(x, y, w, 22f), "PPTE2_MenuPendingHeader".Translate());
                GUI.color = Color.white;
                y += 26f;

                if (d.ransomRequested)
                    DrawPendingRow(ref y, x, w,
                        "PPTE2_RansomRequestPending".Translate(_prisoner.LabelShortCap,
                            mgr.EffectiveRansomCost(_prisoner).ToString("0.##"), PPTEName.Ticket),
                        "PPTE2_RansomApprove".Translate(), "PPTE2_RansomReject".Translate(),
                        () => { if (mgr.TryApproveRansom(_prisoner)) Close(); },
                        () => mgr.RejectRansom(_prisoner));

                if (d.organSaleRequested)
                    DrawPendingRow(ref y, x, w,
                        "PPTE2_OrganSaleRequestPending".Translate(_prisoner.LabelShortCap,
                            PrisonersPayToEat2Manager.OrganLabel(d.organSaleRequestedKey), PPTEName.Ticket),
                        "PPTE2_OrganSaleApprove".Translate(), "PPTE2_OrganSaleReject".Translate(),
                        () => mgr.TryApproveOrganSale(_prisoner),
                        () => mgr.RejectOrganSale(_prisoner));

                if (d.fleshSaleRequested)
                    DrawPendingRow(ref y, x, w,
                        "PPTE2_FleshSaleRequestPending".Translate(_prisoner.LabelShortCap,
                            BodySaleHelper.FleshPartLabel(mgr.FleshSaleRequestPart(_prisoner)), PPTEName.Ticket),
                        "PPTE2_FleshSaleApprove".Translate(), "PPTE2_FleshSaleReject".Translate(),
                        () => mgr.TryApproveFleshSale(_prisoner),
                        () => mgr.RejectBodySale(_prisoner));

                if (d.implantSaleRequested)
                    DrawPendingRow(ref y, x, w,
                        "PPTE2_ImplantSaleRequestPending".Translate(_prisoner.LabelShortCap,
                            BodySaleHelper.ImplantLabel(_prisoner), PPTEName.Ticket),
                        "PPTE2_ImplantSaleApprove".Translate(), "PPTE2_ImplantSaleReject".Translate(),
                        () => mgr.TryApproveImplantSale(_prisoner),
                        () => mgr.RejectBodySale(_prisoner));

                if (d.playerLoanRequested)
                    DrawPendingRow(ref y, x, w,
                        "PPTE2_PlayerLoanBody".Translate(_prisoner.LabelShortCap,
                            mgr.PlayerLoanAmountFor(_prisoner).ToString("0.##"), PPTEName.Ticket),
                        "PPTE2_PlayerLoanApprove".Translate(), "PPTE2_PlayerLoanReject".Translate(),
                        () => mgr.ApprovePlayerLoan(_prisoner),
                        () => mgr.RejectPlayerLoan(_prisoner));

                y += 4f;
                Widgets.DrawLineHorizontal(x, y, w);
                y += 6f;
            }

            // ===== 操作按钮：发放 / 扣除 / 配置 =====
            float btnW = (w - 8f) / 3f;
            if (Widgets.ButtonText(new Rect(x, y, btnW - 4f, 30f), "PPTE2_MenuGive".Translate()))
                Find.WindowStack.Add(new Dialog_GiveTickets(_prisoner, true));
            if (Widgets.ButtonText(new Rect(x + btnW, y, btnW - 4f, 30f), "PPTE2_MenuTake".Translate()))
                Find.WindowStack.Add(new Dialog_GiveTickets(_prisoner, false));
            if (Widgets.ButtonText(new Rect(x + btnW * 2f, y, btnW, 30f), "PPTE2_MenuConfig".Translate()))
                Find.WindowStack.Add(new Window_PrisonerConfig(_prisoner));
            y += 40f;

            // ===== 策反为线人（v2.5.0 二五仔系统；不满足条件时显示状态文本） =====
            DrawInformantRow(ref y, x, w, mgr, d, settings);

            // ===== 赎身状态（有待批赎身时已在上面显示，这里不重复） =====
            DrawRansomSection(ref y, x, w, mgr, d, settings);
        }

        /// <summary>一行待批请求：说明文字 + 批准/拒绝按钮。</summary>
        private static void DrawPendingRow(ref float y, float x, float w,
            string label, string approveText, string rejectText,
            System.Action onApprove, System.Action onReject)
        {
            const float btnW = 70f;
            var labelRect = new Rect(x, y + 3f, w - btnW * 2f - 12f, 24f);
            GUI.color = new Color(1f, 0.92f, 0.7f);
            Widgets.Label(labelRect, label);
            GUI.color = Color.white;
            if (Widgets.ButtonText(new Rect(x + w - btnW * 2f - 8f, y, btnW, 28f), approveText))
                onApprove();
            if (Widgets.ButtonText(new Rect(x + w - btnW, y, btnW, 28f), rejectText))
                onReject();
            y += 34f;
        }

        /// <summary>
        /// 「策反为线人」一行（v2.5.0 F0 二五仔系统）。条件：功能开启、在押、非线人、
        /// 非暴露过、非狱霸（狱霸统治地下秩序，不会当二五仔）。已是线人/已暴露/不可策反时
        /// 显示对应状态文本（不画可点按钮）。点击弹确认：花费 = 把饭票直接发给该囚犯。
        /// </summary>
        private void DrawInformantRow(ref float y, float x, float w,
            PrisonersPayToEat2Manager mgr, PrisonerTicketData d, PrisonersPayToEat2Settings settings)
        {
            if (settings == null || !settings.enableInformants) return;
            if (_prisoner == null || !_prisoner.IsPrisonerOfColony) return;

            // 不可策反的各种状态：显示状态文本而非禁用按钮（本窗口风格：状态用文字行）
            string status = null;
            Color statusColor = new Color(0.7f, 0.7f, 0.65f);
            if (d.informantExposed)
                status = "PPTE2_InformantStatusExposed".Translate();
            else if (d.isInformant)
            {
                status = "PPTE2_InformantStatusActive".Translate();
                statusColor = new Color(1f, 0.85f, 0.45f); // 金色：在职线人
            }
            else if (mgr.IsBoss(_prisoner))
                status = "PPTE2_InformantBossDenied".Translate();

            if (status != null)
            {
                GUI.color = statusColor;
                Widgets.Label(new Rect(x, y, w, 20f), status);
                GUI.color = Color.white;
                y += 24f;
                return;
            }

            float cost = settings.informantRecruitCost;
            if (Widgets.ButtonText(new Rect(x, y, w, 30f),
                    "PPTE2_RecruitInformant".Translate(cost.ToString("0.##"), PPTEName.Ticket)))
            {
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    "PPTE2_RecruitInformantConfirm".Translate(_prisoner.LabelShortCap,
                        cost.ToString("0.##"), PPTEName.Ticket),
                    () => RecruitInformant(mgr, d, cost)));
            }
            y += 36f;
        }

        /// <summary>确认策反：把策反费发给该囚犯并标记为线人（确认框弹出期间状态可能变化，二次校验）。</summary>
        private void RecruitInformant(PrisonersPayToEat2Manager mgr, PrisonerTicketData d, float cost)
        {
            if (_prisoner == null || _prisoner.Dead || !_prisoner.IsPrisonerOfColony) return;
            if (d.isInformant || d.informantExposed) return;
            if (mgr.IsBoss(_prisoner)) return;
            mgr.AddTickets(_prisoner, cost); // 策反费直接发给囚犯本人（他要用这笔钱在监狱里活下去）
            d.isInformant = true;
            Messages.Message("PPTE2_RecruitInformantDone".Translate(_prisoner.LabelShortCap),
                _prisoner, MessageTypeDefOf.PositiveEvent);
        }

        /// <summary>赎身需求与资格状态（赎身请求待批时不显示——已在上面的待批区）。</summary>
        private void DrawRansomSection(ref float y, float x, float w,
            PrisonersPayToEat2Manager mgr, PrisonerTicketData d, PrisonersPayToEat2Settings settings)
        {
            if (settings == null) return;
            GUI.color = new Color(0.85f, 0.85f, 0.75f);
            Widgets.Label(new Rect(x, y, w, 22f), "PPTE2_RansomTitle".Translate());
            GUI.color = Color.white;
            y += 26f;

            if (!settings.enableRansom)
            {
                GUI.color = new Color(0.7f, 0.7f, 0.65f);
                Widgets.Label(new Rect(x, y, w, 20f), "PPTE2_RansomDisabledGlobal".Translate());
                GUI.color = Color.white;
                return;
            }

            if (d.ransomRequested) return; // 待批赎身已在顶部待批区

            float cost = mgr.EffectiveRansomCost(_prisoner);
            float minDays = mgr.EffectiveRansomMinDays(_prisoner);
            float days = mgr.ImprisonedDays(_prisoner);
            float available = mgr.AvailableBalance(_prisoner); // 儿童含父母代付
            GUI.color = new Color(0.75f, 0.75f, 0.7f);
            Widgets.Label(new Rect(x, y, w, 20f),
                "PPTE2_RansomNeedTickets".Translate(cost.ToString("0.##"), available.ToString("0.##")));
            y += 22f;
            Widgets.Label(new Rect(x, y, w, 20f),
                "PPTE2_RansomNeedTime".Translate(minDays.ToString("0.#"), days.ToString("0.#")));
            y += 22f;
            if (mgr.HasOutstandingLoans(_prisoner))
            {
                GUI.color = new Color(1f, 0.7f, 0.6f);
                Widgets.Label(new Rect(x, y, w, 20f), "PPTE2_RansomHasDebt".Translate());
                GUI.color = Color.white;
                y += 22f;
            }
            GUI.color = Color.white;
            y += 4f;

            float cooldownLeft = (d.ransomDeniedUntilTick - Find.TickManager.TicksGame) / 60000f;
            if (cooldownLeft > 0f)
            {
                GUI.color = new Color(0.7f, 0.7f, 0.65f);
                Widgets.Label(new Rect(x, y, w, 20f), "PPTE2_RansomCooldown".Translate(cooldownLeft.ToString("0.#")));
                GUI.color = Color.white;
            }
            else if (mgr.CanRansom(_prisoner))
            {
                GUI.color = new Color(0.6f, 0.9f, 0.6f);
                Widgets.Label(new Rect(x, y, w, 20f), "PPTE2_RansomEligibleWait".Translate());
                GUI.color = Color.white;
            }
            else
            {
                GUI.color = new Color(0.7f, 0.7f, 0.65f);
                Widgets.Label(new Rect(x, y, w, 20f), "PPTE2_RansomNotEligible".Translate());
                GUI.color = Color.white;
            }
        }
    }
}
