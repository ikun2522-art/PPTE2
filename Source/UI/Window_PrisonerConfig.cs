using RimWorld;
using UnityEngine;
using Verse;

namespace PrisonersPayToEat2
{
    /// <summary>
    /// Per-prisoner settings window. Player adjusts individual food+wage multipliers and an
    /// organ-harvest override. Lives on top of the global settings.
    /// </summary>
    public class Window_PrisonerConfig : Window
    {
        private readonly Pawn _prisoner;
        private PrisonerTicketData _data;

        // v2.4.3：覆盖数值输入的持久缓冲。旧实现每帧从数据重建 buffer，键入"0."时
        // TryParse 得 0 → 写回 0 → 下帧 buffer 变回 ""，小数点永远输不进去。
        // 现在 buffer 独立持有，只在解析出有效正数（或清空）时才写回数据。
        private string _bufTicket;
        private string _bufDays;
        private string _bufMealPrice; // v2.5.0 伙食标准覆盖，同样是持久 buffer（见上方注释）

        public override Vector2 InitialSize => new Vector2(440f, 700f);

        public Window_PrisonerConfig(Pawn prisoner)
        {
            _prisoner = prisoner;
            _data = PrisonersPayToEat2Manager.Current?.DataFor(prisoner);
            doCloseX = true;
            forcePause = true;
            absorbInputAroundWindow = true;
        }

        /// <summary>一行三态按钮（跟随全局 / 允许 / 禁止），复用工资计费方式的行样式。</summary>
        private void DrawSocialFeatureRow(Listing_Standard list, Rect inRect, string label,
            PPTE2SocialSetting current, System.Action<PPTE2SocialSetting> set)
        {
            list.Label(label);
            float w = (inRect.width - 8f) / 3f;
            float by = list.CurHeight;
            Color gold = new Color(1f, 0.85f, 0.45f);
            for (int i = 0; i < 3; i++)
            {
                var v = (PPTE2SocialSetting)i;
                string text = v == PPTE2SocialSetting.Follow ? "PPTE2_SocialFollow".Translate()
                    : v == PPTE2SocialSetting.Allow ? "PPTE2_SocialAllow".Translate()
                    : "PPTE2_SocialDeny".Translate();
                var r = new Rect(inRect.x + i * w, by, w - 4f, 26f);
                if (current == v) GUI.color = gold;
                if (Widgets.ButtonText(r, text)) set(v);
                GUI.color = Color.white;
            }
            list.Gap(34f);
        }

        private Vector2 _scroll = Vector2.zero;

        public override void DoWindowContents(Rect inRect)
        {
            if (_data == null) { Close(); return; } // manager 不可用（理论上不会发生）
            // v2.3.1 起内容变多，包一层滚动视图；后续所有绘制都落在虚拟内容区 view 上
            // v2.5.0：新增医疗费三态/伙食标准/收支流水三区，虚拟内容区加高
            var view = new Rect(0f, 0f, inRect.width - 20f, 1480f);
            Widgets.BeginScrollView(inRect, ref _scroll, view);
            inRect = view;

            var list = new Listing_Standard();
            list.ColumnWidth = inRect.width - 8f;
            list.Begin(inRect);

            // title
            Text.Font = GameFont.Medium;
            list.Label(_prisoner.LabelShortCap);
            Text.Font = GameFont.Small;

            list.Gap(8f);
            list.Label("PPTE2_BalanceLabel".Translate(_data.ticketBalance.ToString("0.##"), PPTEName.Ticket));

            list.Gap(12f);
            list.Label("PPTE2_FoodMulLabel".Translate(_data.foodMultiplier.ToString("0.00")));
            _data.foodMultiplier = list.Slider(_data.foodMultiplier, 0.1f, 10f);

            list.Gap(4f);
            list.Label("PPTE2_WageMulLabel".Translate(_data.wageMultiplier.ToString("0.00")));
            _data.wageMultiplier = list.Slider(_data.wageMultiplier, 0.1f, 10f);

            list.Gap(10f);
            list.Label("PPTE2_WageModeLabel".Translate());
            float buttonW = (inRect.width - 8f) / 3f;
            float by = list.CurHeight;
            Color gold = new Color(1f, 0.85f, 0.45f);
            for (int i = 0; i < 3; i++)
            {
                var mode = (PieceRateMode)i;
                string label = mode == PieceRateMode.Follow ? "PPTE2_WageModeFollow".Translate()
                    : mode == PieceRateMode.PerHour ? "PPTE2_ModePerHour".Translate()
                    : "PPTE2_ModePerItem".Translate();
                var r = new Rect(inRect.x + i * buttonW, by, buttonW - 4f, 26f);
                if (_data.wageMode == mode) GUI.color = gold;
                if (Widgets.ButtonText(r, label)) _data.wageMode = mode;
                GUI.color = Color.white;
            }
            list.Gap(34f);

            // 囚犯社会行为：每项三态（跟随全局 / 允许 / 禁止）
            list.Gap(8f);
            list.Label("PPTE2_SocialSettingsTitle".Translate());
            list.Gap(4f);
            DrawSocialFeatureRow(list, inRect, "PPTE2_FeatureLoan".Translate(),
                _data.loanSetting, v => _data.loanSetting = v);
            DrawSocialFeatureRow(list, inRect, "PPTE2_FeatureRobbery".Translate(),
                _data.robberySetting, v => _data.robberySetting = v);
            DrawSocialFeatureRow(list, inRect, "PPTE2_FeatureBegging".Translate(),
                _data.beggingSetting, v => _data.beggingSetting = v);
            DrawSocialFeatureRow(list, inRect, "PPTE2_FeatureDrugPurchase".Translate(),
                _data.drugPurchaseSetting, v => _data.drugPurchaseSetting = v);

            // 免付费：每项三态（跟随全局 / 免费 / 收费）
            list.Gap(6f);
            list.Label("PPTE2_FeeExemptTitle".Translate());
            list.Gap(4f);
            DrawSocialFeatureRow(list, inRect, "PPTE2_FeeFood".Translate(),
                _data.foodFeeSetting, v => _data.foodFeeSetting = v);
            DrawSocialFeatureRow(list, inRect, "PPTE2_FeeJoy".Translate(),
                _data.joyFeeSetting, v => _data.joyFeeSetting = v);
            DrawSocialFeatureRow(list, inRect, "PPTE2_FeeHygiene".Translate(),
                _data.hygieneFeeSetting, v => _data.hygieneFeeSetting = v);
            // v2.5.0：医疗费三态（跟随全局 / 免费 / 收费），写法与食物/娱乐/卫生完全一致
            DrawSocialFeatureRow(list, inRect, "PPTE2_FeeMedical".Translate(),
                _data.medicalFeeSetting, v => _data.medicalFeeSetting = v);

            // v2.5.0 伙食标准：单餐饭票上限覆盖（0 / 留空 = 跟随全局 defaultMealMaxPrice）
            list.Gap(6f);
            list.Label("PPTE2_MealMaxPriceTitle".Translate());
            list.Gap(4f);
            if (_bufMealPrice == null)
                _bufMealPrice = _data.mealMaxPriceOverride > 0f ? _data.mealMaxPriceOverride.ToString("0.##") : "";
            float my = list.CurHeight;
            Widgets.Label(new Rect(inRect.x, my + 2f, 230f, 24f),
                "PPTE2_MealMaxPriceOverrideLabel".Translate(PPTEName.Ticket));
            string newBufMeal = Widgets.TextField(new Rect(inRect.x + 240f, my, 110f, 26f), _bufMealPrice);
            if (newBufMeal != _bufMealPrice)
            {
                _bufMealPrice = newBufMeal;
                if (string.IsNullOrWhiteSpace(newBufMeal)) _data.mealMaxPriceOverride = 0f;
                // v2.4.3 教训：TryParse("NaN") 会成功，必须显式拒绝 NaN/Infinity；负数同样拒绝。
                // 0 是合法值（= 跟随全局），中间态"0."解析为 0 写回也无害（buffer 不重建）。
                else if (float.TryParse(newBufMeal, out float res) && !float.IsNaN(res) && !float.IsInfinity(res) && res >= 0f)
                    _data.mealMaxPriceOverride = res;
            }
            list.Gap(32f);
            // 当前生效值提示（个人覆盖 > 全局默认；0 = 不限）
            var mgrMeal = PrisonersPayToEat2Manager.Current;
            if (mgrMeal != null)
            {
                float eff = mgrMeal.EffectiveMealMaxPrice(_prisoner);
                string effStr;
                if (eff > 0f) effStr = eff.ToString("0.##") + " " + PPTEName.Ticket;
                else effStr = "PPTE2_MealMaxPriceUnlimited".Translate();
                GUI.color = new Color(0.7f, 0.7f, 0.65f);
                list.Label("PPTE2_MealMaxPriceEffective".Translate(effStr));
                GUI.color = Color.white;
            }

            // 强制工作（内置劳工系统；装 Prison Labor 时由它接管，此处不显示）
            if (!PrisonLaborBridge.Present)
            {
                list.Gap(6f);
                list.Label("PPTE2_WorkSettingsTitle".Translate());
                list.Gap(4f);
                DrawSocialFeatureRow(list, inRect, "PPTE2_FeatureWork".Translate(),
                    _data.workSetting, v => _data.workSetting = v);
            }

            // 父母代付（仅儿童可见）：跟随全局 / 允许 / 禁止
            if (PrisonersPayToEat2Manager.IsChild(_prisoner))
            {
                list.Gap(6f);
                list.Label("PPTE2_ChildPayTitle".Translate());
                list.Gap(4f);
                DrawSocialFeatureRow(list, inRect, "PPTE2_FeatureChildPay".Translate(),
                    _data.childPaySetting, v => _data.childPaySetting = v);
            }

            list.Gap(12f);
            bool overrideOn = _data.organHarvestOverrideEnabled;
            list.CheckboxLabeled("PPTE2_OverrideOrganHarvest".Translate(), ref overrideOn);
            _data.organHarvestOverrideEnabled = overrideOn;
            if (overrideOn)
            {
                bool allow = _data.organHarvestOverride;
                list.CheckboxLabeled("PPTE2_AllowOrganHarvest".Translate(), ref allow);
                _data.organHarvestOverride = allow;
            }
            else
            {
                // when override is off, show the effective global value for context
                list.Label("    " + "PPTE2_GlobalSetting".Translate(
                    PrisonersPayToEat2Mod.Settings.enableOrganHarvest
                        ? "PPTE2_Enabled".Translate() : "PPTE2_Disabled".Translate()));
            }

            list.Gap(12f);
            if (list.ButtonText("PPTE2_ResetDefaults".Translate()))
            {
                _data.foodMultiplier = 1.0f;
                _data.wageMultiplier = 1.0f;
                _data.wageMode = PieceRateMode.Follow;
                _data.organHarvestOverrideEnabled = false;
                _data.organHarvestOverride = false;
                _data.ransomTicketOverride = 0f;
                _data.ransomMinDaysOverride = 0f;
                _data.loanSetting = PPTE2SocialSetting.Follow;
                _data.robberySetting = PPTE2SocialSetting.Follow;
                _data.beggingSetting = PPTE2SocialSetting.Follow;
                _data.drugPurchaseSetting = PPTE2SocialSetting.Follow;
                _data.childPaySetting = PPTE2SocialSetting.Follow;
                _data.workSetting = PPTE2SocialSetting.Follow;
                _data.foodFeeSetting = PPTE2SocialSetting.Follow;
                _data.joyFeeSetting = PPTE2SocialSetting.Follow;
                _data.hygieneFeeSetting = PPTE2SocialSetting.Follow;
                // v2.5.0：新增字段一并重置；buffer 置 null 让其按新数据重建，避免显示旧值
                _data.medicalFeeSetting = PPTE2SocialSetting.Follow;
                _data.mealMaxPriceOverride = 0f;
                _bufMealPrice = null;
            }

            list.Gap(16f);
            list.Label("PPTE2_RansomOverrideTitle".Translate());
            list.Gap(4f);

            // ransom ticket override (0 = follow global)；持久 buffer，见字段声明
            if (_bufTicket == null)
                _bufTicket = _data.ransomTicketOverride > 0f ? _data.ransomTicketOverride.ToString("0.##") : "";
            float oy = list.CurHeight;
            Widgets.Label(new Rect(inRect.x, oy + 2f, 230f, 24f), "PPTE2_RansomTicketOverrideLabel".Translate());
            string newBufTicket = Widgets.TextField(new Rect(inRect.x + 240f, oy, 110f, 26f), _bufTicket);
            if (newBufTicket != _bufTicket)
            {
                _bufTicket = newBufTicket;
                if (string.IsNullOrWhiteSpace(newBufTicket)) _data.ransomTicketOverride = 0f;
                // 中间态（"0."、"1."）解析不出有效正数就只留在 buffer，不写数据
                else if (float.TryParse(newBufTicket, out float res) && !float.IsNaN(res) && !float.IsInfinity(res) && res > 0f)
                    _data.ransomTicketOverride = res;
            }
            list.Gap(32f);

            // ransom minimum days override (0 = follow global)；同上
            if (_bufDays == null)
                _bufDays = _data.ransomMinDaysOverride > 0f ? _data.ransomMinDaysOverride.ToString("0.#") : "";
            float oy2 = list.CurHeight;
            Widgets.Label(new Rect(inRect.x, oy2 + 2f, 230f, 24f), "PPTE2_RansomMinDaysOverrideLabel".Translate());
            string newBufDays = Widgets.TextField(new Rect(inRect.x + 240f, oy2, 110f, 26f), _bufDays);
            if (newBufDays != _bufDays)
            {
                _bufDays = newBufDays;
                if (string.IsNullOrWhiteSpace(newBufDays)) _data.ransomMinDaysOverride = 0f;
                else if (float.TryParse(newBufDays, out float res) && !float.IsNaN(res) && !float.IsInfinity(res) && res > 0f)
                    _data.ransomMinDaysOverride = res;
            }
            list.Gap(32f);

            // effective values currently in use
            var mgr = PrisonersPayToEat2Manager.Current;
            if (mgr != null)
            {
                GUI.color = new Color(0.7f, 0.7f, 0.65f);
                list.Label("PPTE2_RansomEffective".Translate(
                    mgr.EffectiveRansomCost(_prisoner).ToString("0.##"),
                    mgr.EffectiveRansomMinDays(_prisoner).ToString("0.#")));
                GUI.color = Color.white;
            }

            // v2.5.0 收支流水（只读）：累计进账 / 累计支出 / 其中罚款
            list.Gap(16f);
            list.Label("PPTE2_LedgerTitle".Translate());
            list.Gap(4f);
            GUI.color = new Color(0.6f, 0.9f, 0.6f); // 进账：绿
            list.Label("PPTE2_LedgerEarned".Translate(_data.lifetimeEarned.ToString("0.##"), PPTEName.Ticket));
            GUI.color = new Color(0.75f, 0.75f, 0.72f); // 支出/罚款：灰
            list.Label("PPTE2_LedgerSpent".Translate(_data.lifetimeSpent.ToString("0.##"), PPTEName.Ticket));
            list.Label("PPTE2_LedgerFines".Translate(_data.lifetimeFines.ToString("0.##"), PPTEName.Ticket));
            GUI.color = Color.white;

            list.End();
            Widgets.EndScrollView();
        }
    }
}