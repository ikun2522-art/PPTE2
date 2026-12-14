# 囚犯付费吃饭2（Prisoners Pay To Eat 2）

[![RimWorld 1.7](https://img.shields.io/badge/RimWorld-1.7-blue)](https://store.steampowered.com/app/294100/RimWorld/)
[![Steam Workshop](https://img.shields.io/badge/Steam-Workshop-1b2838?logo=steam)](https://steamcommunity.com/sharedfiles/filedetails/?id=3780939234)

> ⚠️ 实验性版本（Exp）· Experimental build

囚犯再也不能白嫖殖民地的食物了！每一位囚犯进食都必须支付「饭票」，没有饭票就只能挨饿。

Prisoners can no longer freeload off your colony's food supply! Every meal a prisoner eats must be paid for with a meal ticket — no tickets, no food.

---

## ✨ 功能特性 / Features

### 🍚 饭票经济 / Meal Ticket Economy
- 囚犯进食必须支付饭票，价格由食物的**市场价值**决定（精致食物贵，简单食物便宜，营养膏按营养值折算）
- 支持小数饭票（如 0.01 张），价格与余额精确到百分位
- 支持**逐种食物单独定价**：设置页可对每种食物单独设置饭票价格
- **伙食标准（v2.5.0）**：给囚犯设单餐饭票上限（全局默认 + 个人覆盖），超标食物自动换成标准内的便宜货，绝不因此饿死
- **Meal budget (v2.5.0)**: cap the ticket price of a single meal (global default + per-prisoner override); over-budget food falls back to in-budget affordable meals — nobody starves because of a budget.
- **赊账机制**（默认开启）：余额不足时囚犯仍可吃饭，余额扣成负数（欠款），之后工资等收入优先还债；健康页会以红字显示欠款。关闭赊账后，余额不足的囚犯将吃不到饭（食物保留不浪费）
- Prisoners must pay meal tickets to eat. Price is based on the food's **market value**.
- Fractional tickets supported (e.g. 0.01); prices and balances work down to two decimals.
- Per-food pricing: override the ticket cost of any individual food item.
- **Meal credit** (on by default): broke prisoners may still eat and the balance goes negative (debt); wages and other income repay the debt first. Debt shows in red in the health tab. With credit off, a prisoner who can't afford a meal simply cannot eat it (the food is kept, not wasted).

### ⛏️ 囚犯工作赚饭票 / Prisoners Work for Tickets
- **内置囚犯劳工系统（v2.3+）**：无需安装 Prison Labor，囚犯也能打工！默认只开放粗活（采矿/建造/种植/割除/搬运/清洁），其余工种可在设置中勾选；看守/医生/驯兽/灭火/狩猎等敏感工种永不开放
- 新增**「囚犯」主标签页**统一管理：**总览**（每囚犯工作开关、动机条、饭票余额、当前状态）· **工作**（1-4 优先级表）· **日程**（时间表 + 活动区限制）· **分配**（医疗/着装方案/饮食/药品）
- **动机系统**：无人看管或挨饿的囚犯动机下降，过低会怠工并降低工作速度；被看管、吃饱饭、领到工资会提升干劲（可在设置中关闭/调阈值）
- **囚犯劳作区**：建筑规划 → 区域中划定后，殖民者不会在区内工作，把活留给囚犯
- **账单限制**：生产台账单可设「仅囚犯 / 仅殖民者与奴隶」
- 安装了 **Prison Labor** 时内置系统自动停用，由它接管工作分配（工资结算不受影响）
- 按**工作种类**分别设置每小时饭票；**按时 / 按量双计费**，按产出发饭票——生产台按批次、采矿按矿脉、建造按建筑、种植/砍伐/播种按株、搬运按次、清洁按块、研究按科技（多人按贡献比例分）
- **未知工种通用兜底**：其他 MOD 新增的工种自动支持按量（按完成一次工作计费），无需额外配置
- 每个囚犯可单独覆盖计费方式（跟随全局 / 按时 / 按量）；全局工资倍率 + 个人工资倍率可叠加
- **技能工资（v2.5.0）**：工资按工种相关技能等级加成（默认 5%/级，时薪计件都生效），熟练囚犯更值钱
- **Skill wages (v2.5.0)**: wages scale with the work type's relevant skill levels (default +5%/level, hourly and piece-rate alike) — skilled prisoners earn more.
- **Built-in prisoner labour system (v2.3+)**: prisoners work without Prison Labor! Dumb labour (mining/construction/growing/cutting/hauling/cleaning) is on by default; more work types can be enabled in settings; warden/doctor/handling/firefighting/hunting are never available.
- New **"Prisoners" main tab**: **Overview** (per-prisoner work toggle, motivation bar, ticket balance, status) · **Work** (1-4 priorities) · **Schedule** (timetable + allowed area) · **Assign** (medical/outfit/food/drugs).
- **Motivation system**: unsupervised or starving prisoners lose motivation and refuse to work below a threshold; supervision, full bellies and wages raise it (toggleable).
- **Prisoner labor area**: designate an area where colonists won't work, leaving the jobs to prisoners.
- **Bill restriction**: production bills can be set to "prisoners only / colonists & slaves only".
- With **Prison Labor** installed, the built-in system steps aside and lets it assign work (wages keep flowing).
- Per-work-type hourly wages; **hourly or piece-rate billing** — piece rate pays per completed output: production per recipe batch, mining per vein, construction per building, growing/cutting per plant, hauling per haul, cleaning per filth, research per tech (split among contributors by work share).
- **Generic fallback for unknown work types**: work types added by other MODs support piece rate automatically (paid per completed job).
- Per-prisoner billing override (follow global / hourly / piece-rate); global wage multiplier + per-prisoner wage multiplier stack.

### 🏥 贩卖器官换饭票 / Sell Organs for Tickets
- 新增两种医疗手术：**摘取肾脏** / **摘取肺**，成功后囚犯获得饭票
- 非致命保障：仅当囚犯仍有两颗肾/两叶肺时才可摘取其一
- 摘下的器官作为物品正常生成；每个器官只能卖一次
- 可在设置页一键关闭，或对单个囚犯单独覆盖
- Two new surgeries: **remove kidney** / **remove lung**, paying tickets on success.
- Non-lethal safety: an organ can only be harvested while a matching one remains.
- Harvested organs spawn as items; each organ sells only once.
- Can be disabled globally in settings, or overridden per prisoner.

### 🔓 囚犯赎身 / Prisoner Ransom
- 囚犯攒够一定数量的饭票（默认 **1000**，可配置）并满足最短囚禁时间后，有一定概率提出**赎身请求**
- 请求需要**玩家同意**：同意后自动扣除对应饭票并**自动释放**囚犯；拒绝后需等待一段时间才能再次请求
- 全局设置：赎身所需饭票数、最短囚禁天数（自成为囚犯起算）
- 单个囚犯可单独覆盖所需饭票数与最短囚禁天数（配置囚犯窗口，0 = 跟随全局）
- Once a prisoner has saved up enough tickets (default **1000**, configurable) and served the minimum imprisonment time, they may occasionally **ask to buy their freedom**
- The request needs **your approval**: approving automatically deducts the tickets and **releases the prisoner**; rejecting starts a cooldown before they may ask again
- Global settings: required ticket count and minimum imprisonment time (since capture)
- Per-prisoner override for both values (prisoner config window, 0 = follow global)

### 🎛️ 玩家管理 / Player Controls
- 选中囚犯：一个**「囚犯饭票」按钮**整合全部操作——饭票余额、发放/扣除饭票、配置囚犯、赎身批准
- 囚犯的**健康标签页**会以「健康状态」形式直接显示饭票余额，颜色随余额变化（绿/黄/橙/红），悬停可见具体数量；欠款显示为红字
- 每个囚犯单独配置：个人食物倍率、个人工资倍率、计费方式（按时/按量）、是否允许贩卖器官、赎身所需饭票与最短囚禁天数、**借款/抢劫/乞讨/强制工作各自允许/禁止**、医疗费三态豁免与伙食标准（v2.5.0）
- 手动发放/扣除支持小数
- **批量操作与经济流水（v2.5.0）**：「囚犯」标签页一键打开批量窗口——勾选多名囚犯批量发放/扣除饭票、批量设置个人倍率；总览新增收支流水列，「配置囚犯」窗口显示该囚犯累计进账/支出/罚款
- **自动救济（v2.5.0，默认关）**：余额见底的囚犯自动发放救济饭票，阈值/金额/间隔可调
- **Batch actions & ledger (v2.5.0)**: open the batch window from the Prisoners tab — give/deduct tickets or set multipliers for any checked prisoners; a new income/expense ledger column; lifetime earned/spent/fined in the config window.
- **Auto-relief (v2.5.0, off by default)**: broke prisoners automatically receive relief tickets; threshold/amount/cooldown adjustable.
- One **"Prisoner tickets" button** on a selected prisoner gathers every control — balance, give/take tickets, configure, ransom approval.
- The prisoner's **health tab** shows the ticket balance as a "health status" row, colored by how much is left (green/yellow/orange/red); debt shows in red; hover for details.
- Per-prisoner settings: food multiplier, wage multiplier, billing mode (hourly/piece-rate), organ-sale permission, ransom ticket count & minimum imprisonment time, and **per-feature allow/deny for loans, robbery, begging and forced work**.
- Manual give/take supports decimals.

### 🗣️ 囚犯社会行为 / Prisoner Social Behaviors
- 吃不起饭的囚犯会自己想办法：**借款 / 乞讨 / 抢劫**（AI 自动触发，可全局开关或单囚犯允许/禁止）
- **借款**：向其他囚犯借饭票，**利率随好感度浮动**（好感越低利息越高）；借方收入自动优先还贷；借方被释放/死亡则坏账，贷方心情受损；有未还借款的囚犯无法赎身
- **乞讨**：成功率取决于对方对自己的好感度，成功讨到少量饭票，失败则丢脸（心情减益）
- **抢劫**：真实近战！谁先倒地谁输（可能致死），赢家拿走目标余额的一部分；输家挨打还丢脸
- 可开启「向玩家借款」：囚犯会弹出请求窗口，由玩家逐笔批准（默认关闭）
- Broke prisoners take matters into their own hands: **borrowing, begging and robbery** (AI-driven; global toggles plus per-prisoner allow/deny).
- **Loans**: borrow tickets from other prisoners — **interest scales with opinion** (the worse they like you, the higher the interest). Income automatically repays loans first; if the borrower is released or dies it's bad debt and the lender's mood suffers. Prisoners with outstanding loans can't ransom themselves.
- **Begging**: success depends on how much the target likes the beggar; small handouts on success, embarrassment on failure.
- **Robbery**: a real melee fight! Whoever falls first loses (can be lethal); the winner takes a share of the victim's balance. The loser gets beaten up and humiliated.
- Optional "borrow from the player": prisoners pop a request window you approve one by one (off by default).

### 👶 儿童父母代付 / Parents Pay for Children
- 儿童囚犯（Biotech，成人年龄线以下）吃饭时，费用可由**在押的父母**代付——生父母/养父母都算，父母被释放/招募/越狱/死亡后代付自动失效
- 三种扣费模式（全局设置）：**先自己**（孩子余额优先，父母补差）/ **先父母**（父母按余额比例分摊，孩子补差）/ **合并钱包**（家庭视为一个账户，按各自余额比例共同分摊，健康页显示合计余额）
- 多位在押父母按**余额比例**平摊（负余额的父母不参与）
- 父母有钱的儿童不会去乞讨/借钱/抢劫；抢劫目标仍只看被抢者自己的实际余额，抢不走父母的饭票
- **赎身同样支持父母代付**：儿童可用余额（含父母）满足赎身要求即可提出请求，批准后从家庭余额中扣除
- 可全局开关（默认开），也可在「配置囚犯」窗口对单个儿童允许/禁止
- Child prisoners (Biotech, below the adult age) can have their meals paid from their **imprisoned parents'** tickets — biological and adopted parents both count; support ends automatically when a parent is released, recruited, escapes or dies.
- Three payment modes (global setting): **Own first** (child's balance pays first, parents cover the shortfall) / **Parents first** (parents split by balance share, child covers the shortfall) / **Shared wallet** (the family is one account; costs are split by each member's balance share, and the health tab shows the combined balance).
- Multiple imprisoned parents **split costs proportionally to their balances** (parents with negative balances don't contribute).
- A child backed by well-off parents won't beg, borrow or rob; robbery targets still count only the victim's own balance — nobody can steal the parents' tickets by attacking the child.
- **Ransom also supports parent pay**: a child can request freedom once the combined available balance (including parents) meets the ransom cost; approving deducts from the family balance.
- Global toggle (on by default) plus a per-prisoner allow/deny in the prisoner config window.

### 📞 派系索要（通讯台）/ Faction Requests
- 殖民者或奴隶**右键通讯台**，可为囚犯向其所属派系索要生活费：选择囚犯（按派系分组）、在按其市场价值计算的范围内自定索要金额，社交技能越高成功率越高
- 成功后白银空投到通讯台附近，囚犯同时获得等额饭票（默认 1 白银 = 1 饭票，沿用汇率设置）
- 把通讯台建在牢房里，没钱的囚犯会**自己走过去**向派系索要（可在设置中关闭）
- Right-click a **comms console** (colonist/slave) to demand living expenses from a prisoner's faction: pick the prisoner (grouped by faction), choose an amount within a range based on their market value; higher Social skill means better odds.
- On success silver is drop-podded near the console and the prisoner gets the same amount in tickets (default 1 silver = 1 ticket, following the exchange-rate setting).
- Build a comms console inside the cell and broke prisoners will **walk over and ask their faction themselves** (toggleable).

### 🎮 娱乐费与囚犯娱乐条 / Recreation Fees & Prisoner Recreation
- 囚犯获得**与殖民者相同的「娱乐」需求条**（原版囚犯没有）：娱乐不足时他们会主动使用牢房里够得着的娱乐设施，心情随娱乐变化；可在设置中关闭（实现与 Prisoner Recreation 一致，两者同时安装不冲突）
- 囚犯使用娱乐建筑**按次缴费**（默认 50 白银/次，可按建筑单独定价）；赊账关闭时付不起就不去娱乐
- Prisoners get the **same recreation need bar as colonists** (vanilla prisoners have none): when low on recreation they actively use recreation facilities reachable from their cell, and their mood follows; can be disabled in settings (implemented like Prisoner Recreation; the two mods can coexist).
- Prisoners **pay per use** of recreation buildings (default 50 silver per session, per-building pricing supported); with credit off, those who can't afford it simply skip recreation.

### 🚿 卫生费（卫生与温控模组）/ Hygiene Fees (Dubs Bad Hygiene)
- 安装 **Dubs Bad Hygiene** 后，囚犯上厕所、洗澡按消耗的水电缴费（水默认 0.2 饭票/升、电 0.05 饭票/Wd，均可调，可整体关闭）
- 付不起就禁用：囚犯会一直憋尿到憋不住、或忍着不洗；牢房够得着河的话仍能去河里**免费洗**
- With **Dubs Bad Hygiene** installed, prisoners pay for the water and power they use in toilets and showers (defaults: 0.2 tickets per liter, 0.05 tickets per Wd; all adjustable or fully toggleable).
- Those who can't pay hold it in until they burst, or skip bathing; if a river is reachable from the cell they can still **wash for free**.

### 🆓 免付费 / Fee Exemptions
- 「配置囚犯」窗口可按类别给单个囚犯设置免费（食物/娱乐/卫生/医疗，三态：跟随全局 / 免费 / 收费）
- 设置里可一键全免某类费用；指定食物免费在「食物价格」页勾选（尸体、营养膏等任意食物都行）
- The prisoner config window can exempt individual prisoners per category (food / recreation / hygiene / medical; three states: follow global / free / charged).
- Settings can make a whole category free for everyone; specific foods are exempted on the "Food prices" tab (anything works, even corpses or nutrient paste).

### 💉 医疗费 / Medical Fees (v2.5.0)
- 囚犯被治疗要付饭票：基础服务费 + 药品按市场价值折算（倍率可调）
- 付不起且赊账关闭时由殖民地慈善买单（不会见死不救）；「配置囚犯」窗口可单独豁免，设置里可全员免费
- Prisoners pay for treatment: a base service fee plus the market value of medicine used (multiplier adjustable).
- Those who can't pay with meal credit disabled are treated for free (no leaving them to die); per-prisoner exemption in the config window, or free for all in settings.

### ⚖️ 罚款与满勤奖 / Fines & Good-behavior Bonus (v2.5.0)
- 参与越狱 / 袭击殖民者 / 精神发狂自动罚款（各项金额可调，0 = 不罚）
- 全天有工作收入且无罚单的囚犯发放满勤奖——胡萝卜与大棒齐了
- Automatic fines for joining prison breaks / assaulting colonists / violent mental breaks (each amount adjustable, 0 = off).
- Prisoners who earned income all day without a single fine get a daily good-behavior bonus — carrot and stick.

### 🕵️ 二五仔（线人）/ Informants (v2.5.0)
- 策反囚犯当线人（发饭票收买）：解锁「囚犯」标签页情报列——崩溃风险 / 越狱倾向 / 借贷关系网 / 狱霸身份
- 越狱发生时线人提前密报发起者；线人每天有小概率暴露，暴露会被围殴并失去线人身份
- Turn a prisoner into an informant (paid in tickets): unlocks intel columns in the Prisoners tab — break risk / escape risk / loan web / boss identity.
- Informants tip you off about who started a prison break; every day carries a small exposure chance — an exposed informant gets beaten and burns.

### 👑 狱霸 / Prison Boss (v2.5.0)
- 同图成年囚犯够多时自动产生狱霸：每天向其他囚犯收保护费（缴费者免遭抢劫，狱霸不下场）
- 狱霸攒够钱也会赎身走人，权力真空后新狱霸自动上位；纵容狱霸会被 Geneva Checklist 登记战争罪
- With enough adult prisoners on a map a boss emerges: collects daily protection fees (payers are safe from robbery; the boss never fights).
- A boss who saves enough will ransom himself out — after a power vacuum a new boss rises. Tolerating a boss is registered as a war crime (Geneva Checklist).

### 🥊 斗兽场 / Prisoner Arena (v2.5.0)
- 先在建筑规划 → 杂项里建一个**斗兽点**；选中殖民者右键囚犯「组织斗兽」，点选对手并选择赛制：**点到为止**（倒地即停）或**死斗**（打到一方死亡）
- 两名囚犯各自走到斗兽点，到齐才开打（仿文化 DLC 仪式）；附近够得着的囚犯会围过来观赛
- 赢家**掠夺输家的全部饭票余额**；围观囚犯与殖民者获得娱乐与心情；同一囚犯有参赛间隔
- 关系差的囚犯有小概率抗命：点到为止打成下死手——倒地瞬间会来信提醒，留有及时制止的时间
- 关系好的也会抗命：拒绝开打 / 拒绝死斗 / 赢了拒绝抢朋友饭票——你可以处死立威、强制转移，或网开一面
- Build an **arena spot** first (Architect → Misc); right-click a prisoner with a colonist selected, pick the opponent and the rules: **sparring** (stops at first knockdown) or **deathmatch** (until someone dies).
- Both fighters walk to the arena spot and the bout starts once they arrive (Ideology-ritual style); nearby prisoners who can reach it gather to watch.
- The winner **plunders the loser's entire ticket balance**; watching prisoners and colonists gain recreation and mood; per-fighter cooldown applies.
- Fighters on bad terms may disobey: a sparring match can turn lethal — a letter warns you the moment someone goes down, leaving time to intervene.
- Fighters on good terms disobey too: refusing to fight / refusing a deathmatch / refusing to plunder a friend's tickets — execute to make an example, force the transfer, or let them off.

### ⚙️ 其他 / Extras
- **自定义饭票名称**（如改成"代币""劳动券"）
- 设置页八个标签页：通用设置 / 按工种饭票 / 食物价格（带搜索）/ 囚犯社会 / 囚犯工作 / 派系索要 / 娱乐与卫生 / 监狱管理（医疗费、罚款、伙食标准、技能工资、自动救济、二五仔、狱霸、斗兽场、成瘾品、器官、轮盘赌、派系赎回）
- 越狱 / 精神崩溃期间跳过饭票检查（可关闭）
- 中英双语
- Custom ticket name (e.g. "token", "labor voucher").
- Settings tabs: General / Work-type wages / Food prices (searchable) / Prisoner social / Prisoner work / Faction requests / Recreation & hygiene / Prison management (medical fees, fines, meal budget, skill wages, auto-relief, informants, boss, arena, drugs, organs, roulette, faction redemption).
- Ticket check skipped during prison breaks / mental breaks (toggleable).
- Bilingual UI (简体中文 / English).

---

## 🐛 更新日志 / Changelog

### v2.5.1 · 成瘾品与轮盘赌 / Drugs & Russian Roulette
- ✨ **囚犯购买成瘾品**：有化学依赖或对化学品感兴趣的囚犯会自主从殖民地库存找药，实际支付饭票后使用；价格、购买间隔、意愿和可购买药物可配置，自动购买不允许赊账。
- ✨ **轮盘赌**：两名囚犯共用一把左轮，六个弹仓可装 1～5 发。输家当场死亡，赢家拿走输家全部饭票，并按装弹数获得额外奖金。
- ✨ **囚犯自愿下注**：附近爱赌、贪婪、嗜血或追求刺激的囚犯会自主围观、选择支持对象并用自己的饭票下注；猜中者按注池比例分走猜错方的注池，比赛与注单随存档保存。
- ✨ **器官贩卖修正**：主动卖器官检查余额，有钱囚犯不再主动卖；等待批准期间脱贫或吃饱后请求自动失效。
- ✨ **派系赎回**：通讯台可联系囚犯原派系，由派系支付白银赎回囚犯；报价越高成功率越低，与索要生活费及囚犯自费赎身使用独立冷却。
- ✨ **轮盘赌反戈**：小概率囚犯突然把枪转向对手，举枪瞄准约五秒并来信，玩家可阻止（比赛作废、赌注全退、可处置违规者）或放任；放任后对手可能夺枪回射、打落枪后动手，违规者也可能空枪或实弹击中对手。
- ✨ **自愿卖肉**：手术不摘除部位，每次留下原版永久切伤疤痕、扣 1 点部位血量并产出该种族对应的肉；不设次数上限，部位血量降到 1 就不能再卖。
- ✨ **自愿卖植入物**：囚犯可卖掉身上可回收的植入物，拆下后原样生成物品并按半价折算饭票；请求与账单锁定具体植入物与部位。
- 🛠 **斗兽死斗修复与完整处决**：死斗不再出现「倒地后站着的人反复休息/闲逛/补刀」的卡死；攻击与拉开绕圈按原版文化 DLC 决斗节奏轮替，一方倒地后由胜者走完处决流程，按武器播放挥砍、枪决或空手处决动画，命中帧才杀死败者。
- 🎛 **斗兽点 GUI**：右键斗兽点（或附近囚犯）打开完整继承文化 DLC 仪式窗口的组织面板：左侧肖像分组、右侧 A/B 角色卡、底部红色阻断提示，直接选两名囚犯与点到为止/死斗，无需目标器点选。
- 🪑 **轮盘赌桌与入座流程**：新增 2×2 轮盘赌桌（原版桌子贴图，建造材料含一把左轮），枪存放在桌面并绘制在桌上；两名囚犯坐到桌子两侧的凳子，每回合由当前囚犯从桌面取枪、对自己扣扳机，空枪后放回桌面换人。右键赌桌打开同一套仪式窗口组织面板并选择装弹数。
- 🎬 **小概率事件动画**：轮盘赌新增迟疑（举枪发抖迟迟不扣）、空枪后补枪（可能补出实弹）、反戈瞄准/夺枪/打落枪等专属程序化动作，自瞄时枪口顶在太阳穴而不是穿过后脑；处决也区分武器与空手。
- 🤜 **反戈斗殴**：反戈空枪、夺枪空枪或打落枪后，不再是一瞬间的伤害结算，而是两人用原版社交斗殴互殴，每 60 tick 续挂一次，直到一方倒地或死亡才收场退款；把对手打死的违规者仍会收到处置信件。
- 🥊 **原版决斗走位**：斗兽双方改为分站斗兽点东西/南北两侧的固定起点，每轮互砍 4～8 下后进入 6～10 秒的冲刺绕圈，目标点限制在斗兽点 3.1 格内、离对手至少 1.9 格，路径也会绕开对手，不再站着不动对打。
- 🐛 **抢劫负余额修复**：抢劫只按受害者的非负饭票余额结算，欠款不会因为负数 `take` 反向转移给抢劫者。
- 🎯 **自瞄枪口修正**：修正 RimWorld 平面角度约定（0°=北、90°=东）导致的自瞄枪横向穿脸问题；左轮现在竖持在太阳穴侧，枪口顶住头部，拿枪过程从桌面横放旋转到竖持。
- 🐛 **轮盘实弹结算崩溃修复**：实弹致死不再发生在回合 job 的 finish action 内（会回收当前 job 并引发 `Toil.Cleanup` 空引用），改为下一 tick 在顶层执行死亡，随后正常结算。
- 🐛 **父母代付儿童借款修复**：父母代付生效的儿童不再发起囚犯借款或玩家借款；借款金额与玩家借款额度改用含父母代付的家庭可用余额计算。
- 🧱 **斗兽点可拆**：斗兽点显式标记为可拆除，并新增右键「移除斗兽点」。
- 🖱 **建筑按钮**：选中斗兽点或轮盘赌桌后，检视面板直接出现「组织斗兽 / 组织轮盘赌」按钮，点击即可打开仪式窗口；不再必须先选殖民者再右键。
- 🪓 **原版处决流程**：玩家在反戈或斗兽处置中选择处决后不再立即处死，而是把囚犯切换为原版「处决囚犯」互动，由典狱长走完原版处决；自动斗兽处决也改用原版 `ExecutionUtility.DoExecutionByCut`（颈/头优先、ExecutionCut 伤害与原版音效）。
- 🎯 **实弹头部中弹**：轮盘实弹改为优先命中大脑/头部，命中时附带血渍与枪口闪光，不再是一般的全身枪伤。
- ✨ **Drug purchases**: chemically dependent or interested prisoners buy from colony stock and pay with their own tickets; auto-purchases cannot go into debt.
- ✨ **Russian roulette**: two prisoners share a revolver with 1–5 loaded chambers; the loser dies, the winner takes their tickets plus a per-bullet bonus.
- ✨ **Voluntary betting**: nearby gambling-minded prisoners choose a side and wager their own tickets; bets and match state persist in saves.
- ✨ **Organ-sale fix**: automatic organ-sale requests now require genuine poverty and are withdrawn if the prisoner recovers financially.
- ✨ **Faction redemption**: contact a prisoner's faction via comms; higher offers lower the success chance, with independent cooldowns from other requests.
- ✨ **Roulette betrayal**: a prisoner may suddenly aim at their opponent for about five seconds; the letter lets you stop it (match void, all bets refunded, offender left to you) or let it play out — the opponent may seize or knock away the gun, and the shot may be a click or a live round.
- ✨ **Voluntary flesh sale**: surgery keeps the body part, adds a vanilla permanent cut scar, removes 1 part health and yields the race's meat; repeatable until only 1 health remains.
- ✨ **Voluntary implant sale**: prisoners can sell recoverable implants; the item is spawned and paid at half market value, with the exact implant and part locked in the request.
- 🛠 **Deathmatch fix & full executions**: deathmatches no longer stall with the standing fighter alternating rest/wander/attack; attack and circling stages follow the vanilla Ideology duel rhythm, and the winner plays a weapon-specific (melee, ranged, or unarmed) execution animation before the loser dies on the impact frame.
- 🎛 **Arena spot GUI**: right-click the arena spot (or a nearby prisoner) to open a full Ideology ritual-style window — portrait groups on the left, A/B role cards on the right, red blocking issues at the bottom — and pick two fighters and sparring/deathmatch without a targeter.
- 🪑 **Roulette table & seating**: a new 2×2 roulette table uses the vanilla table texture and costs a revolver; the gun sits on the tabletop, two prisoners sit on opposite stools, and each turn the current prisoner takes the gun, shoots at their own head, and returns it after a click. Right-click the table to open the same ritual-style window and choose the number of loaded chambers.
- 🎬 **Rare-event animations**: roulette hesitation (trembling aim), an extra self-shot after a click (which may turn out live), and betrayal aim/seize/disarm animations; the self-aim pose now puts the muzzle at the temple instead of running through the back of the head. Executions also distinguish weapon and unarmed variants.
- 🤜 **Betrayal brawl**: an empty-chamber betrayal, a seized-gun click, or a disarm now turns into a vanilla social fight instead of instant damage; jobs are reissued every 60 ticks until one fighter is downed or dead, then the match is voided and bets are refunded. A betrayer who kills their opponent still gets the disposition letter.
- 🥊 **Vanilla duel movement**: fighters now assemble at fixed opposite cells west/east or north/south of the spot, trade 4–8 attacks per stage, then sprint around for 6–10 seconds. Move targets stay within 3.1 cells of the spot, at least 1.9 cells from the opponent, and paths avoid the opponent — no more standing still and swinging.
- 🐛 **Robbery negative-balance fix**: robberies only settle against the victim's non-negative ticket balance, so debt can no longer transfer to the robber through a negative `take`.
- 🎯 **Self-aim muzzle fix**: corrected the RimWorld flat-angle convention (0° = north, 90° = east) that left the gun lying horizontally across the face; the revolver is now held vertically at the temple with the muzzle against the head, rotating from the tabletop pose during the draw.
- 🐛 **Roulette live-round crash fix**: the lethal shot no longer kills inside the turn job's finish action (which could recycle the current job and throw a `Toil.Cleanup` null reference); death is deferred to the next top-level tick, then the match settles normally.
- 🐛 **Parent-paid child loan fix**: children with active parent payment no longer start prisoner or player loans; loan amounts and player-loan top-ups now use the family's available balance, including supporting parents.
- 🧱 **Arena spot deconstruct**: the arena spot is explicitly deconstructible and has a right-click "Remove arena spot" option.
- 🖱 **Building buttons**: selecting the arena spot or roulette table now shows an "Organize fight / Organize roulette" gizmo in the inspect pane; click it to open the ritual-style window without selecting a colonist first.
- 🪓 **Vanilla execution flow**: choosing to execute in a betrayal or arena disposition no longer kills the prisoner on the spot; it switches them to the vanilla "Execution" prisoner interaction so a warden carries out the vanilla execution. Automatic arena executions now also use vanilla `ExecutionUtility.DoExecutionByCut` (neck/head priority, ExecutionCut damage and sound).
- 🎯 **Live-round headshot**: the live roulette round now prioritizes a brain/head hit, with blood filth and a muzzle flash instead of a generic body gunshot wound.

### v2.5.0 · 二百五纪念版 / The "250" Anniversary Edition
- ✨ **新收费支柱「医疗费」**：囚犯被治疗按「基础服务费 + 药品市价」收费（倍率可调）；付不起且赊账关闭时由殖民地慈善买单；支持三态豁免与全员免费。
- ✨ **罚款与满勤奖**：参与越狱 / 袭击殖民者 / 精神发狂自动罚款（金额可调）；全天有收入且无罚单的囚犯发满勤奖。
- ✨ **伙食标准**：单餐饭票上限（全局默认 + 个人覆盖），超标自动改吃标准内的便宜货；标准内没得吃时仍买负担得起的，绝不饿死。
- ✨ **技能工资**：工资按工种相关技能等级加成（默认 5%/级，时薪与计件都生效）。
- ✨ **自动救济**：余额见底的囚犯自动发救济（默认关；阈值/金额/间隔可调）。
- ✨ **经济流水与批量操作**：「囚犯」总览新增收支流水列；新增批量操作窗口（批量发放/扣除/设倍率）；「配置囚犯」窗口显示累计进账/支出/罚款。
- ✨ **二五仔系统**：策反线人解锁情报列（崩溃风险/越狱倾向/借贷网/狱霸身份）+ 越狱密报；线人每天小概率暴露并被围殴。
- ✨ **狱霸系统**：自动产生狱霸，每日收保护费（缴费免抢）；狱霸攒够钱会赎身，权力真空后新人上位；Geneva 登记「纵容狱霸欺凌」。
- ✨ **斗兽场**：右键组织两名囚犯真打（点到为止 / 死斗两种赛制），赢家掠夺输家全部饭票余额，观众获得娱乐与心情；关系差者可能抗命下死手（倒地即来信提醒），关系好者可能拒斗/拒杀/拒掠夺（可处死立威或网开一面）。
- ✨ **Medical fees**: treatment costs a base fee plus the market value of medicine (multiplier adjustable); charity care when broke with credit off; tri-state exemption per prisoner or free for all.
- ✨ **Fines & bonus**: automatic fines for prison breaks / assaulting colonists / violent breaks; daily good-behavior bonus for a full day of honest work without fines.
- ✨ **Meal budget**: per-meal ticket cap (global default + per-prisoner override); over-budget food falls back to affordable in-budget meals, never starving anyone.
- ✨ **Skill wages**: wages scale with the work type's relevant skill levels (default +5%/level, hourly and piece-rate alike).
- ✨ **Auto-relief**: broke prisoners automatically receive relief tickets (off by default; threshold/amount/cooldown adjustable).
- ✨ **Ledger & batch actions**: income/expense column in the Prisoners tab; batch window for giving/deducting tickets and setting multipliers; per-prisoner lifetime earned/spent/fined in the config window.
- ✨ **Informants**: recruit a prisoner to unlock intel columns (break risk / escape risk / loan web / boss) and prison-break tip-offs; small daily exposure chance — exposed informants get beaten and burn.
- ✨ **Prison boss**: a boss emerges among adult prisoners, collecting daily protection fees (payers are safe from robbery); bosses ransom themselves out and get replaced; tolerating a boss is a Geneva war crime.
- ✨ **Arena**: order two prisoners into a real fight (sparring or deathmatch); the winner plunders the loser's entire balance, spectators gain recreation and mood; fighters on bad terms may go lethal (letter warns you in time), fighters on good terms may refuse to fight / refuse to kill / refuse to plunder (execute them or let them off).

### v2.4.6
- ⚡ **性能极致化**：所有周期扫描改用原版持续维护的「已生成囚犯」缓存列表（工资结算每 10 tick、囚犯社会行为每 250 tick、器官贩卖每 500 tick、杀鸡儆猴每 600 tick、警报与概览条）——原先每次调用都要清空并全图重建囚犯列表（其内部还会递归扫描全图容器），是本 MOD 稳态开销的最大头。
- ⚡ 管理器组件引用按 Game 实例缓存：进食扣费/食物搜索否决/工资结算/UI 等热路径每次事件原先要重复线性扫描组件列表 2~4 次，现在是一次引用比较。
- ⚡ 进食计费的弱引用登记表加空表短路：全图生物（动物/殖民者/访客）的每一餐不再做无谓的加锁表操作。
- ⚡ 收工计件结算先判囚犯身份再查工种：殖民者/动物收工零开销。
- ⚡ 「囚犯吃不起饭」警报按 tick 缓存结果：鼠标悬停警报时原版会每帧重查，现在不再每帧全图扫描。
- ℹ️ 功能行为与 v2.4.5 完全一致，老存档直接升级。
- ⚡ **Performance overhaul**: all periodic scans now use the game's continuously-maintained spawned-prisoner list (wage ticker every 10 ticks, prisoner social behavior every 250, organ sale every 500, torture-fear every 600, alert and tab summary) — previously every call rebuilt the full prisoner list, including a recursive scan of all map containers; this was the mod's biggest steady-state cost.
- ⚡ The manager component reference is cached per Game instance: hot paths (meal charging / food-search veto / wage payout / UI) used to linearly re-scan the component list 2–4 times per event, now it's a single reference compare.
- ⚡ The weak-reference meal-charge table short-circuits when empty: every meal of every creature on the map (animals/colonists/visitors) no longer pays for a locked table operation.
- ⚡ Piece-rate job-done settlement checks prisoner status before the work type: colonist/animal job completions cost nothing.
- ⚡ The "prisoners can't afford food" alert caches its report per tick: the game re-queries it every frame while hovered — no more per-frame full-map scans.
- ℹ️ Behavior is identical to v2.4.5; old saves upgrade in place.

### v2.4.5
- ✨ **联动 Geneva Checklist（战争罪清单）**：本 MOD 的四种行为会带受害者名字登记进战犯清单——器官买卖（卖器官付款成功）、纵容监狱暴力（囚犯抢劫得手）、强迫劳动（内置劳工系统开工中的囚犯，每日巡检）、债务饥饿（囚犯因付不起饭票挨饿，每日巡检）。持续性罪行与日内瓦自有罪行同语义：同一受害者 15 天内不重复登记。
- ✨ **联动 RimTalk（AI 对话）**：向 RimTalk 注入囚犯饭票上下文（`{{pawn.mealtickets}}` 变量 + 余额/欠款/动机/已卖器官/未还借款段落），AI 对话时囚犯知道自己的经济处境；关键时刻囚犯会主动开口：吃不起饭被拦、提出赎身、请求卖器官、乞讨、借款、抢劫。每次触发真实消耗 RimTalk 的 API 额度，已按事件类型逐囚犯冷却节流，可在设置中整体关闭。
- ✨ **联动 COF's Execute（杀鸡儆猴）**：地图上有囚犯被拷打/处刑时，同图其他囚犯陷入恐惧——工作动机强力提升且保底不敢怠工，持续到最后一次拷打结束后 6 小时；恐惧刚蔓延时围观囚犯获得短期心情减益「目睹受刑」。
- ⚡ **性能收尾**：工资 ticker 内同一囚犯不再重复查表；hediff 巡检从每 120 tick 降到每 300 tick；进食守卫对非付费主体（动物/殖民者每餐）不再做空表删除；娱乐计费先做免费检查再做字典查找。
- ✨ **Geneva Checklist integration**: four behaviors are now registered in the war-crime checklist with named victims — organ trafficking (successful organ-sale surgery), condoning prison violence (successful ticket robbery), compulsory labor (prisoners working under the built-in labor system, daily check), and starvation by debt (prisoners going hungry because they cannot afford food, daily check). Ongoing crimes dedupe per victim per quadrum, same as Geneva's own daily crimes.
- ✨ **RimTalk integration**: injects prisoner ticket context (`{{pawn.mealtickets}}` variable + a balance/debt/motivation/sold-organs/loans section) so AI-generated prisoner dialogue knows their economic situation; prisoners also speak up at key moments — denied food, ransom plea, organ-sale offer, begging, borrowing, robbery. Each accepted trigger spends real RimTalk API quota, so per-prisoner per-type cooldowns apply and a master toggle is available in settings.
- ✨ **COF's Execute integration (make an example)**: while a prisoner is being tortured/executed on a map, other prisoners there are frightened into working — motivation gets a strong boost with a floor (no slacking), lasting 6 hours after the last session; witnesses get a short "witnessed torture" mood debuff.
- ⚡ Performance: the wage ticker no longer re-queries per-prisoner data twice per cycle; the ticket-hediff sweep runs every 300 ticks instead of 120; the ingest guard no longer prunes an empty throttle table for every animal meal; joy-fee accumulation checks the free delta before dictionary lookups.

### v2.4.4
- ✨ **首次捕获教学信**：每个存档第一次捕获囚犯时发一封信，三句话说清饭票经济循环（吃饭扣饭票 → 工作赚钱或手动发放 → 「囚犯」标签页/囚犯身上的按钮管理）；配套游戏内帮助条目（按 ❔ 可查「饭票」「囚犯劳作区」两个概念）。
- ✨ **「囚犯」标签页新增经济概览条**：在押人数 · 流通饭票 · 吃不起饭人数（红色）· 待批请求（金色，点击列出对应囚犯、选中即跳转并打开其饭票菜单）——赎身/卖器官/借款请求不再被消息流淹没。
- ✨ **余额列着色**：总览页余额按健康页同一套规则着色（绿充裕/黄一般/橙紧张/红见底或欠款），一眼扫出问题囚犯。
- ✨ **「囚犯饭票」菜单重排**：标题栏 = 票图标 + 囚犯名 + 彩色大余额；待批请求金色高亮置顶（每个请求内联批准/拒绝按钮）。
- ✨ **「吃不起饭」警报附解决办法**（发饭票 / 检查工作安排 / 开启赊账）。
- ⚡ **性能**：劳作区判定按图缓存（`ConditionalWeakTable`）——它挂在约 194 个 WorkGiver 方法上，殖民者每次工作扫描的每个候选格/物原先都要线性遍历区域列表；设置里的三个清单（免费食物/计件工种/允许工种）改为 HashSet 查找缓存，消除工作扫描、食物搜索、工资结算里的字符串线性扫描；`Thing.Ingested` 前缀改为先判定再分配，全图生物每餐一次的堆分配被消除（动物多的存档收益明显）；「囚犯」表格列与 gizmo 的逐帧字符串分配改为文本缓存 + 悬停时才构造 tooltip；工资 ticker 去掉重复的当前工种查询。

### v2.4.3
- 🐛 **修复严重漏洞：发放/扣除饭票可输入 NaN/Infinity**。`float.TryParse("NaN")` 会解析成功且 `NaN <= 0` 为 false，旧校验直接放行——NaN 余额的一切比较恒为 false（囚犯永远买不起饭），还款逻辑还会把 NaN 传染给贷方，并随存档持久化无法自愈；`1e999` 一类的输入在 .NET 10 下还会解析成 +Infinity（无限饭票）。现在输入框与 `AddTickets` 双层拦截 NaN/Infinity（含余额写坏时的自动归零兜底）。
- 🐛 **修复严重漏洞：器官手术灾难性失败仍全额发薪**。原版手术失败（`SurgeryOutcomeBase`，灾难性失败对手术部位造成 65 点伤害——肾只有 15 HP）会摧毁器官、不产出器官物品，但旧代码把「部位缺失」当成功，照样发 40 饭票并把该器官永久标记为「已卖」。现在只认 `DamagePart` 造成的 `SurgicalCut` 缺失（失败伤害用的是 Cut/Scratch/Stab/Crush，永不混淆），失败不付款；两个配方的成功率系数也从 1 提到 2（与原版麻醉同级）。
- 🐛 **修复严重漏洞：休眠舱/运输舱/商队中的借贷双方被误判「消失」**。`FindPawnById` 原先只扫各图已生成 pawn，导致躺休眠舱的贷方债权被作废、运输途中的借方被记坏账（玩家甚至能利用每日清扫主动逃债）。现在搜索覆盖地图持有（含未生成）与世界层全部存活 pawn；顺带修复跨图转移中囚犯的服刑起点被每日清理误删（赎身时钟被重置）的问题。
- 🐛 **修复：自动索要饭票可能陷入「派发-失败」死循环**——通讯台在囚犯活动区外时寻路必败而冷却永远不写，每个思考周期重新派发。现在 JobGiver 会检查通讯台相邻格是否在活动区内，且自动索要失败会写 1 小时的短退避冷却。通话期间目标囚犯死亡/被释放/被招募时工作会正确中止，不再白做或错发给前囚犯；索要窗口确认时也会重新校验 caller/通讯台/目标状态。
- 🐛 **修复吃饭否决的三个外溢**：① 破产囚犯会「一觉睡到饿死」——原版「有食物就醒来吃饭」的睡醒探测也被否决了，现在躺着的自我搜索一律放行（醒了站起来再否决）；② 库存里带着买不起的食物会堵死整个搜索（库存物品不吃禁止标记），现在会先把买不起的库存食物丢到地上再重搜；③ 营养膏机缺料时的回退搜索走的是另一条未拦截路径，造成「走过去→空嚼→被拦→再来一遍」的空转循环，现已一并拦截。
- 🐛 **修复：免费娱乐被误拦**。门禁原先按「目标是建筑」判断收费，但王座冥想、坐椅子社交等 driver 从不传 joySource、永远免费——破产囚犯连这些都不能玩。现在门禁只对真正会被计费的 11 个原版娱乐 JobDef（桌球/棋牌/电视/望远镜/乐器/赏画/扫墓等）生效，MOD 新增的娱乐默认放行（收费侧只会按实有余额部分收取，不会透支）。
- 🐛 **修复**：搬运计件在放置失败（目标格被占/容器满）时也发工资；关闭内置劳工系统时囚犯的工作状态不还原（现在会停下当前工作并清零工种优先级）；「配置囚犯」窗口的赎金覆盖输入框输不了小数（每帧重建 buffer 把「0.」吃掉）；设置页「清空娱乐费」按钮错用了「清空食物价格」的文本。
- ⚡ **性能**：借款还款扫描按借方节流（工资高频发放不再每次都全图+世界扫 pawn）；「囚犯吃不起饭」警报与代付判断不再每帧分配 List；主标签页子标签翻译缓存；hediff 巡检的全图扫描从每 120 tick 降到每 600 tick；死亡/消失囚犯的残留数据每日自动清理，长线存档不再膨胀。
- 🧪 **卫生费（DBH）**：反射读数不再把水箱容量/发电功率误当成单次用量（跳过电力组件、优先「每次使用」语义的字段名、读取来源写入 verbose 日志）；DBH 未重写预留方法的 JobDriver 原先「穷人被拦、富人免费」，现在这类 driver 在派发时直接收费，两端对称。
- 🐛 Fix: **NaN/Infinity could be entered in the give/take-tickets dialog**, permanently corrupting a prisoner's balance (all comparisons on NaN are false), poisoning lenders via loan repayment, and persisting in the save; inputs like `1e999` parsed as +Infinity on .NET 10. Both the dialog and `AddTickets` now reject NaN/Infinity, with a self-healing reset if a balance is ever corrupted.
- 🐛 Fix: **failed organ-sale surgeries still paid out in full**. A catastrophic vanilla surgery failure (65 damage vs a 15-HP kidney) destroys the organ without producing the organ item, yet the old code treated "part is missing" as success — paying 40 tickets and permanently marking the organ as sold. Payment now requires an actual surgical removal (the missing-part hediff's `lastInjury` must be `SurgicalCut`; failure damage uses Cut/Scratch/Stab/Crush), and both recipes' success-chance factor was raised from 1 to 2.
- 🐛 Fix: **borrowers/lenders in cryptosleep, transport pods or caravans were treated as "gone"** — loans were wrongly voided or written off as bad debt (exploitable to dodge repayment). `FindPawnById` now covers map-held unspawned pawns and world pawns; the ransom clock of prisoners in transit is no longer reset by the daily prune.
- 🐛 Fix: **auto-request-tickets dispatch loop** (console outside the prisoner's allowed area failed pathing forever with no cooldown) — the job giver now checks the allowed area and failed auto-requests get a 1-hour backoff. Requests are correctly aborted if the target prisoner dies/is released mid-call, and the request dialog re-validates caller/console/target when confirming.
- 🐛 Fix: **starving broke prisoners slept through starvation** (the vanilla "wake up to eat" probe was being vetoed too); an unaffordable food item in inventory deadlocked the whole food search (it's now dropped on the ground first); the nutrient-paste-dispenser-empty fallback path bypassed the affordability check (walk-chew-blocked loop) and is now vetoed as well.
- 🐛 Fix: **free recreation was blocked for broke prisoners** (meditation at a throne, social relaxation, etc. never pass a joySource and are never charged) — the gate now only applies to the 11 vanilla joy jobs that are actually billed; modded joy jobs are allowed (the charge side only ever takes what's actually there).
- 🐛 Fix: hauling piece-rate paid even when the drop failed; disabling built-in prison labor now stops prisoners' current work and clears their priorities; ransom override text fields accept decimals again; the "clear joy fees" button used the wrong translation key.
- ⚡ Performance: loan repayment scans are throttled per borrower; the "can't afford food" alert and parent-pay checks no longer allocate lists every frame; main-tab labels are cached; the map-wide hediff sweep runs every 600 ticks instead of 120; leftover data of long-gone prisoners is pruned daily.
- 🧪 Hygiene fees (DBH): reflection no longer misreads tank capacity/power output as per-use consumption (power comps are skipped, per-use field names are preferred, and the read source is logged in verbose mode); DBH job drivers without their own reservation override used to be "blocked when broke, free when rich" — those now charge at dispatch so both ends are symmetric.

### v2.4.2
- 🐛 **修复：囚犯宁可饿死也不吃便宜食物**。赊账关闭时，买不起「搜索首选食物」的囚犯会被直接否决整个搜索结果（比如首选是奢侈餐但买不起），而不会退而求其次去吃负担得起的便宜食物——搜索是确定性的，每次重试都命中同一份贵食物，囚犯就这样饿死在一堆米饭旁边。现在会先临时排除买不起的候选并重新搜索，自动落到负担得起的食物上；确实什么都买不起时才否决，并通过节流消息 + 新增的红色警报「囚犯吃不起饭」（点击跳转囚犯）通知玩家。顺带修复：吃饭免费豁免的囚犯在赊账关闭时反而一口都吃不上（搜索层漏查了豁免）。
- ✨ **还款不再饿死借方**：借款自动还款新增「还款保留底金」（可在设置调整，默认 10）——借方收入只动用超出底金的部分还债。之前是 100% 扣押全部收入，借方在还清前一分钱留不住：赊账关时一边打工一边饿死，赊账开时每顿饭都刷欠账心情减益。
- ✨ **贷方可以拒借**：贷方对借方好感为负时有概率拒绝出借（越讨厌越不肯借），被拒的借方心情小降，并回退到「向玩家借款」路径（若开启）。
- ✨ **向玩家借款不再弹窗刷屏**：改为普通消息提示 + 在「囚犯饭票」菜单里逐笔批准/拒绝（与器官请求、赎身请求同一模式），不再有强制暂停弹窗。
- 🐛 **借款/抢劫/乞讨冷却现在写入存档**，读档不再重置冷却。
- ✨ 赊账吃饭的欠账消息改为每囚犯每 0.5 天最多一条（之前每顿饭一条，穷囚犯多了会刷屏）；欠款飘字从容易误读的红色「+X!」改为明确的「欠款 +X」。
- 🌐 新增**繁体中文**与**日语**翻译（完整界面 + 全部注入文本）。
- 🐛 Fix: **prisoners would rather starve than eat cheap food**. With meal credit off, a prisoner who couldn't afford the search's *first* pick (e.g. a lavish meal) had the whole search vetoed instead of falling back to affordable food — the search is deterministic, so every retry hit the same pricey meal and the prisoner starved next to a pile of rice. Unaffordable candidates are now temporarily excluded and the search re-runs, landing on food the prisoner can actually pay for; a veto only happens when literally nothing is affordable, and now comes with a throttled message plus a new **"Prisoners can't afford food" alert** (click to jump). Also fixed: prisoners exempt from food fees couldn't eat at all with credit off (the search layer skipped the exemption check).
- ✨ **Loan repayment no longer starves the borrower**: auto-repayment now respects a configurable "repayment reserve" (default 10) — only income above the reserve goes to the lender. Previously 100% of income was seized, so a borrower could never keep food money: with credit off they starved while working; with credit on every meal re-applied the debt mood penalty.
- ✨ **Lenders can refuse**: a lender with negative opinion of the borrower may turn the loan down (the more they dislike them, the likelier), giving the borrower a small mood penalty and falling back to the player-loan path (if enabled).
- ✨ **Player loan requests no longer pause the game**: they're now a regular message plus an approve/reject section in the "Prisoner tickets" menu (same pattern as organ-sale and ransom requests).
- 🐛 Loan/robbery/begging cooldowns are now **saved** (loading a save no longer resets them).
- ✨ The meal-credit debt message is throttled to one per prisoner per half-day (was: one per meal); the debt mote now reads "debt +X" instead of the misleading red "+X!".
- 🌐 New translations: **繁體中文** and **日本語** (full UI + all injected texts).

### v2.4.1
- 🐛 **修复：卸载 MOD 后读档会毁掉整张地图**。囚犯劳作区（自定义 `Area` 子类）原先被直接写进地图的 `areaManager` 存档节点，而原版读档对"找不到的 Area 类"没有容错 —— areas 列表会留下 null 并让 `UpdateAllAreasLinks` 抛空引用，整条 areaManager 读成 null，家区/屋顶/警报等每帧报错。现在保存时不再把劳作区写进存档（格子改存到 MapComponent，卸载时原版会安静丢弃），读档时重建并恢复格子；旧档里已有的旧节点也会被兜住（清掉缺失类区域、保住地图）。同时修复：卸载后存档里若留有"进行中"的本 MOD 工作（如囚犯正在索要饭票），该小人会因缺失 JobDef 永久僵住 —— 现在读档时会安全清掉这种任务。
- ⚠️ 注意：**老存档必须先由 v2.4.1 加载并保存一次**，劳作区才会从存档里消失，之后才能安全卸载 MOD。
- ✨ **囚犯娱乐条重做**：囚犯直接获得原版「娱乐」需求（实现与创意工坊 Prisoner Recreation 一致，但可在设置中开关；两者同时安装不冲突）。娱乐不足时囚犯会主动使用牢房里够得着的娱乐设施，心情随娱乐变化；娱乐收费（按次/按建筑定价）现在真正生效。原先自定义的娱乐需求条已移除（它只减不增，从未实际生效）。
- 🐛 Fix: **uninstalling the mod corrupted maps on load**. The prisoner labor area (a custom `Area` subclass) was written into the map's `areaManager` save node, and vanilla has no fallback for a missing Area class — the areas list ended up with a null entry, `UpdateAllAreasLinks` threw, and the whole areaManager came back null (home area/roof/alerts error-spam every frame). The labor area is no longer saved to the map (its cells live in a MapComponent that vanilla silently drops when the mod is gone) and is rebuilt on load; old saves containing the legacy node are repaired too. Also fixed: a saved in-progress mod job (e.g. a prisoner mid phone-call) with a missing JobDef used to freeze that pawn forever after uninstalling — such jobs are now cleared safely on load.
- ⚠️ Note: **load and re-save old saves with v2.4.1 first** before uninstalling the mod, so the labor area gets written out of the save.
- ✨ **Prisoner recreation reworked**: prisoners now get the vanilla recreation need (same approach as Prisoner Recreation, but toggleable in settings; the two mods coexist). Prisoners with low recreation actively use recreation facilities reachable from their cell, and mood follows; recreation fees (per use / per building) now actually apply. The old custom recreation bar was removed (it could only ever fall, never rise).

### v2.4.0
- 🚀 **适配 RimWorld 1.7**（新引擎 Waylith / .NET 10）。工程目标框架改为 `net10.0`，引擎引用从 `RimWorldWin64_Data\Managed\UnityEngine*.dll` 改为安装根目录下的 `Assembly-CSharp.dll` + `UnityStubs.dll`（1.7 把整个 UnityEngine 表面合并进 `UnityStubs`），产物输出到 `1.7/Assemblies/`。
- 🐛 **修复：器官换饭的手术不出现在手术列表里**。两个 `RecipeDef` 没有 `recipeUsers`，而原版 `ThingDef.AllRecipes` 只收集 `recipes` 列表或 `recipeUsers` 里引用了它的配方 —— 于是手术永远不会出现在任何 pawn 身上。现已显式挂到 `Human`。
- ✨ **新增：囚犯会主动请求卖器官换饭票**。快饿死时囚犯会提出卖一颗肾 / 一叶肺，玩家在「囚犯饭票」菜单里批准后自动挂上手术账单，手术成功才发饭票；拒绝后冷却 2 天。
- 🐛 **修复：婴儿囚犯吃饭不扣饭票**。原版从不会给囚犯所生的新生儿囚犯身份（婴儿阶段是 `claimable`，连抓捕都不允许），所以旧代码的 `IsPrisonerOfColony` 判断直接把婴儿放过了。现在把「在押父母的非殖民地儿童」也算作付费主体，费用走已有的父母代付逻辑结算；已收养的婴儿和奴隶不受影响。
- 🐛 **修复：划分劳作区后殖民者与机械体仍会进去工作**。原因有三个：代码显式放行了机械体；`PrisonerWorkSystem.Active` 为 false（装了 Prison Labor 或关掉内置劳工）时整块拦截被跳过；以及 29 个 WorkGiver（搬运/采矿/割除/建造/DoBill 等）只重写了 `JobOnThing` 而没重写 `HasJobOnThing`，旧补丁只补子类自己声明的 `HasJobOnThing`，这些工种整类漏掉。现在同时补 `HasJobOn*` 与 `JobOn*`（含基类声明），且不再受劳工系统开关影响。
- 补丁参数改为按位置注入（`__0`/`__1`），避免不同 WorkGiver 的 override 参数名不一致导致补丁失败。

### v2.3.2
- 🐛 **修复：与其他 MOD 共存时可能导致「地图无法生成 / 渲染报错」**。劳作区避让与 Dubs Bad Hygiene 兼容补丁原先在 Mod 构造函数里执行，会枚举并补丁其他 MOD 的类型，而触碰其他 MOD 的方法会触发对方的静态构造器 —— 此时 RimWorld 尚未加载 Defs，凡是在静态字段里解析 Def 的 MOD（如 RJW 的 `xxx` 类，约 110 个 Def）都会把查找结果缓存成 `null`，随后生成 Pawn 时抛 `NullReferenceException`，世界 / 地图生成与渲染一并崩溃。现改为在 Defs 加载完成后（`[StaticConstructorOnStartup]`）再应用这类补丁。
- 🐛 修复：自带贴图类型缺少 `[StaticConstructorOnStartup]` 导致的启动警告（贴图须在主线程加载）。
- Fix: mods that resolve defs in static field initializers could have those lookups poisoned (cached as `null`) because our cross-mod patches ran from the Mod constructor, before defs were loaded — that broke world/map generation and rendering when such a mod was loaded alongside us. Those patches are now applied from a `[StaticConstructorOnStartup]` class, i.e. after defs load.

---

## 📦 依赖 / Requirements

| 依赖 | 必需 | 说明 |
|------|------|------|
| [Harmony](https://github.com/pardeike/HarmonyRimWorld/releases/latest) | ✅ 必须 | 补丁框架 |
| [Prison Labor](https://steamcommunity.com/sharedfiles/filedetails/?id=1899474310) | ⭕ 可选 | v2.3 起内置囚犯劳工系统；安装后由 Prison Labor 接管工作分配 |
| [Dubs Bad Hygiene](https://steamcommunity.com/sharedfiles/filedetails/?id=836308268) | ⭕ 可选 | 启用卫生费（上厕所/洗澡按水电扣饭票） |
| [Geneva Checklist](https://steamcommunity.com/workshop/filedetails/?id=3339044171) | ⭕ 可选（v2.4.5） | 卖器官/强迫劳动/债务饥饿/监狱暴力登记为战争罪 |
| [RimTalk](https://steamcommunity.com/sharedfiles/filedetails/?id=3551203752) | ⭕ 可选（v2.4.5） | 囚犯 AI 对话感知饭票经济，关键时刻主动开口 |
| [COF's Execute](https://steamcommunity.com/sharedfiles/filedetails/?id=3849375119) | ⭕ 可选（v2.4.5） | 杀鸡儆猴：拷打时其他囚犯恐惧劳作 |

RimWorld **1.6 / 1.7** supported.

---

## 🚀 安装 / Installation

**方式一：Steam 创意工坊（推荐）**
1. 在 [Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3780939234) 订阅「囚犯付费吃饭2（Prisoners Pay To Eat 2）」
2. 游戏启动器 → MOD → 启用「囚犯付费吃饭2」

> ⚠️ 当前为**实验性（Exp）版本**，功能仍在完善中。

**方式二：直接放入 Mods 目录**
1. 将整个 `PrisonersPayToEat2` 文件夹复制到 `RimWorld/Mods/` 下（注意不是把里面的文件散开，是整个文件夹）
2. 启动游戏 → 游戏启动器 → MOD → 勾选启用「囚犯付费吃饭2」

**方式三：从 GitHub 拉取**
```bash
git clone https://github.com/ikun2522-art/PPTE2.git RimWorld/Mods/PrisonersPayToEat2
```

> ⚠️ 加载顺序：确保本 MOD 在 **Prison Labor** 之后加载（About.xml 已声明 loadAfter）。

---

## 🔨 从源码构建 / Building from Source

需要 .NET 10 SDK（RimWorld 1.7 的 Assembly-CSharp 与 UnityStubs 都是 `net10.0`）+ 本机 RimWorld 安装。

1. 复制 `Source/LocalPaths.props.example` 为 `Source/Directory.Build.props`（该文件已被 git 忽略）
2. 在 `Directory.Build.props` 中填写你自己的路径：
   ```xml
   <RimWorldDir>你的RimWorld安装目录</RimWorldDir>
   <HarmonyDir>包含 0Harmony.dll 的目录（1.7 版子目录）</HarmonyDir>
   ```
3. 编译：
   ```bash
   cd Source
   dotnet build PrisonersPayToEat2.csproj -c Release
   ```
4. DLL 与 PDB 自动复制到 `1.7/Assemblies/`

> 1.7 起引擎不再使用 Unity 的 `RimWorldWin64_Data\Managed` 目录：`Assembly-CSharp.dll` 与
> `UnityStubs.dll` 直接放在安装根目录，所有 `UnityEngine.*` 引用都被运行时重定向到
> `UnityStubs.dll`。构建时只需引用这两个程序集。

---

## 🗂️ 目录结构 / Structure

```
PrisonersPayToEat2/
├── About/About.xml            # MOD 元数据
├── Defs/                      # 手术配方 / 思维树 / 需求 / 标签页 / 区域等定义
├── Patches/                   # XML 补丁（劳作区画笔、动机工作速度）
├── Languages/                 # 中英双语翻译
├── Source/                    # C# 源码
└── 1.7/Assemblies/            # 编译产物 (dll + pdb)
```

---

## 📄 许可 / License

本项目基于 [MIT License](LICENSE) 发布。

---

*作者：AAA不玩抽象 · Author: AAA不玩抽象 — Made with ❤️ for the RimWorld community*
