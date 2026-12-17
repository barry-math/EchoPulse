# EchoPulse 核心架构说明

> 更新日期：2026-12-14
>
> 本文档拆解 `Seer.Battle.Next` 的**纯核心战斗微内核**（`Core/`、`Domain/`、`Events/`、`Buffs/`、`Ledger/`、`Combat/`、`Rules/`），不包含宿主桥接、协议编码或 UI 适配层。所有数据结构、枚举、流程与不变量均与当前公开内核源码一一对应。

## 1. 总体设计：四条核心公理 + 两条贯穿约束

内核围绕 **「4 核心公理（读、做、存、序）+ 2 全局贯穿约束（作用域、优先级）」** 构建，目标是**零历史特例开关、零反射、纯数据驱动、因果有界且可诊断**：

| 分类 | 维度 | 核心契约与落地方式 | 
| ----- | ----- | ----- | 
| **核心公理** | **公理一：读（Query）** | 一切战局对象通过 `RuleEngine.ReadProp` 封闭属性表寻址；`OverlayEngine.EvaluateProjectedInt` 收敛为**纯只读 Query**，求值本身绝不产生消费次数等隐式副作用，次数仅在裁决提交点由 `ConsumeProjectionCharges` 显式消费。 | 
| **核心公理** | **公理二：做（Action）** | 一切状态变更统一走 `ActionPipeline.Execute`（`ActionKind` 14 项动作）；所有非治疗伤害（单次伤害与 Step 7 四通道）统一归口 `SettleDamageBatch` 原子提交与唯一死亡捕获，先落账后反应。 | 
| **核心公理** | **公理三：存（State）** | 基础物理态（`Domain`）与临时叠加层（`Overlay`）/ 专属印记（`MarkEntry`）/ 分槽护盾（`ShieldSlots` / `BarrierSlots`）分离；`SourceKey + MountSeq` 管辖同源刷新与异源共存；异常状态回合数由 `UnitState.Statuses` 单源持有，衍生代理 `Overlay` 通过 `BoundStatusId` 绑定生命周期并由 `ReconcileStatusProxies` 兜底清理。 | 
| **核心公理** | **公理四：序（Timeline）** | 保留有限深度同步递归的 `ExecContext` 因果栈（支持 `FormatCausalChain()` 完整还原触发链），显式收编 `ReentryPolicy` 与循环上限并写入 `BattleState.CausalDiagnostics`；回合末拆分为「交互结算轨道」与「客观时间轨道」双轨解耦。 | 
| **贯穿约束** | **作用域（Scope）** | `OverlayScope`（`Unit / Side / Field`）与 `Caster / Owner / Target / Source` 角色分离，横跨 `Overlay`、`MarkEntry`、投影与钩子匹配。 | 
| **贯穿约束** | **优先级（Priority）** | 统一 `PriorityLayer`（`L0 ~ L3`）、显式拦截槽位 `HookSlot`（8 槽位，零字符串黑名单）与 `BattlePolicy` 确定性裁决规则。 | 

### 1.1 七大内核模块与物理组织

```
flowchart TD
    Core["Core/ (BattlePolicy, ReentryPolicy, XorShiftRng, IV3TypeChart)"]
    Domain["Domain/ (BattlePrimitives, HookSlot, BattleState, ActionRecord)"]
    Events["Events/ (ExecContext 因果栈与 FormatCausalChain 诊断)"]
    Buffs["Buffs/ (OverlayModels, OverlayEngine, MarkEngine)"]
    Rules["Rules/ (IrNodes, RuleBook, IrJsonLoader, RuleEngine)"]
    Ledger["Ledger/ (ActionPipeline 4 文件 partial class 管线)"]
    Combat["Combat/ (TurnClock 双轨回合时钟, StatusRules, DamageMath)"]

    Core --> Domain
    Domain --> Events
    Domain --> Buffs
    Events --> Rules
    Buffs --> Rules
    Rules --> Ledger
    Buffs --> Ledger
    Ledger --> Combat

```

* **单向依赖**：`Domain` 不依赖逻辑层；`Buffs` 不依赖 `ActionPipeline` 或 `ExecContext`；所有状态写入只允许通过 `Ledger/ActionPipeline` 完成。

* **`Ledger/ActionPipeline` 四文件 `partial class` 物理分层**：

  * `Ledger/ActionPipeline.cs`：主入口 `CanExecute` / `Execute`、唯一死亡派发 `DispatchUnitDeath`、`FlushPendingEnter`、`ValidateTarget`、`CommitAction` 路由。

  * `Ledger/ActionPipeline.Combat.cs`：出招 8 步 `CommitUseSkill`、伤害缓存 `BufferDamageToSession`、抗性/护盾/伴灵分摊与统一伤害批次引擎 `SettleStep7ParallelDamage` / `SettleDamageBatch`。

  * `Ledger/ActionPipeline.Hooks.cs`：显式 `HookSlot` 钩子采集与调度（`CollectHooks`、`RunGeneralBeforeHooks`、`RunSlotBeforeHooks`、`RunAfterHooks`、`RunPreDamageDefenderHooks`、`DispatchTimingRules`、`FireCallbackGuarded`）。

  * `Ledger/ActionPipeline.Commits.cs`：各领域提交器（治疗 `CommitChangeHp`、伴灵、额外行动、护盾、能力等级、异常状态、PP、换宠、复活、印记、叠加层、规则触发）与统一离场/阵亡清理契约（`CleanupUnitOnLeave`、`CleanupUnitOnDeath`）。

## 2. 领域基础态与策略配置（`Domain/` & `Core/`）

### 2.1 核心基础态实体（`Domain/BattleState.cs`）

* **`BattleState`（整场战局根对象）**：

  * `Teams[2]`：双方队伍（`Side.Self = 0`，`Side.Opp = 1`），含 `Units` 与 `Companions`。

  * `Turn`、`FirstSide`、`NoOrderThisTurn`、`BattleEnded`、`OnDeathUnitInstanceId`（仅在 `OnDeath` 窗口内允许显式在场自救复活）。

  * `ResolvedSkillPriorityThisTurn[2]`：记录 Phase 2 定序提交后的本回合双方最终先制，避免后续读取重复消费一次性先制投影。

  * `Session`：当前正在执行的一次 `AttackSession`（出招结束后 `finally` 必清为 `null`）。

  * `Overlays` / `Marks`：全场统一叠加层列表与专属印记列表，配合 `NextOverlaySeq` / `NextShieldSeq` 分配挂载时序。

  * `History`：动作账本 `List<ActionRecord>`。

  * `CausalDiagnostics`：`List<string>`（上限 64 条），通过 `RecordCausalDiagnostic(kind, detail)` 记录因果深度、额外行动循环或回合末回扫超限诊断信息。

  * `PendingEnterUnits` / `ExtraActions`：延迟入场队列与额外行动队列。

* **`UnitState`（单只精灵）**：

  * 物理状态：`CurrentHp`、`MaxHp`、`BaseStats[7]`、`Stages[7]`、`BaseElementId`、`Statuses`（`List<StatusEntry>`，异常持续回合唯一权威源）、`Skills`、`Resistance`（2018 抗性配置）。

  * 分槽护盾：`ShieldSlots`（普通护盾）与 `BarrierSlots`（恒定护盾/护罩），按 `SourceKey` 同源刷新、异源共存、FIFO 扣减。

  * 伴灵字段：`IsCompanion`、`CompanionKey`、`OwnerUnitInstanceId`。

### 2.2 全局裁决策略（`Core/BattlePolicy.cs`）

* `ProjectionOrder`：数值投影同层合成序（默认 `BaseMulAddOverrideClamp`）。

* `SameLayerOrder`：同优先级层冲突排序（默认 `FirstMoverThenMountSeq`）。

* `DefaultRuleOrder` + `TimingRuleOrderOverrides`：同方同时机内魂印与技能的先后序（默认 `SoulThenSkill`）。

* `MaxCausalDepth`：动作因果栈最大深度（默认 `16`）。

* `Reentry`（`ReentryPolicy`）：规则重入策略（`Default` 尊重规则 `AllowReentry`，`StrictRuleNoReentry` 全局禁止同规则重入）。

* `MaxExtraActionsPerTurn`：单次额外行动刷新上限（默认 `16`）。

* `MaxTurnEndRescanPasses`：回合末新挂载 `OnTurnEnd` 回扫上限（默认 `4`）。

## 3. 统一动作管线、显式 `HookSlot` 与统一伤害批次（`Events/` & `Ledger/`）

### 3.1 `ExecContext` 因果上下文与诊断链（`Events/ExecContext.cs`）

* 维护 `Depth`、`ActiveRuleIds`（防重入锁）、`Locals`、`CurrentSourcePrefix`、`MountSlotCounter`。

* 新增因果追踪字段：`ParentContext`、`ParentAction`、`TriggerSource`、`CurrentPhase`，通过 `FormatCausalChain(maxSteps = 16)` 还原完整嵌套调用链（如 `d0(Action/UseSkill/skill:100) -> d1(After/ChangeHp/ov:rebound)`）。

* 当 `ActionPipeline.Execute` 触及 `ctx.Depth >= maxDepth` 时，自动写入 `BattleState.CausalDiagnostics`（`MaxCausalDepth`）并返回 `InvalidTarget`。

### 3.2 显式 `HookSlot` 槽位体系（零字符串黑名单）

`Domain/BattlePrimitives.cs` 定义 8 个显式 `HookSlot`：

| `HookSlot` | 语义 | 调度位置 | 向后兼容旧标签 | 
| ----- | ----- | ----- | ----- | 
| `Auto (0)` | 未显式指定（挂载时自动解析） | — | 自动映射至下列槽位 | 
| `General (1)` | 通用行动拦截/改写/前置响应 | `Execute` Step 1 (`RunGeneralBeforeHooks`) | 无特殊阶段标签 | 
| `SkillInvalidation (2)` | 技能无效（封属/攻无效/失神/沉默） | `CommitUseSkill` Step 2a | `invalidate_skill` | 
| `HitEffectSuppression (3)` | 命中效果失效（去毒） | `CommitUseSkill` Step 2b | `suppress_hit_effects` | 
| `Dodge (4)` | 闪避 | `CommitUseSkill` Step 4 | `dodge` | 
| `AttackImmunity (5)` | 免疫攻击（狮盔） | `CommitUseSkill` Step 5a | `attack_immune` | 
| `BeforeBeingHit (6)` | 受击前反应 | `CommitUseSkill` Step 5b-pre | `before_being_hit` | 
| `LethalGuard (7)` | 致死与免死 | `SettleDamageBatch` Phase B | `endure` | 

`OverlayEngine.ResolveHookSlot(Overlay)` 在 `OverlayEngine.Mount` 时统一执行解析，同时覆盖 DSL / `IrJsonLoader`、`TurnClock` 原生构造与手写层；原有 `Tags` 完整保留供驱散与 `IgnoreTags` 使用。

### 3.3 统一伤害批次引擎（`SettleDamageBatch`）与唯一死亡出口

所有非治疗 `ChangeHp`（普通单次伤害与 Step 7 四通道并行伤害）统一抽象为 `List<DamageBatchChannel>` 走 `SettleDamageBatch` 三阶段原子提交：

1. **Phase A（逐通道裁决）**：对每个通道独立跑 `RunGeneralBeforeHooks`、存活校验与 `ResolveDamageAmount`（2018 抗性、伴灵分摊、普通/恒定护盾 FIFO 吸收）。

2. **Phase B（统一原子扣血 + 双层致死闸门）**：

   * 汇总 `totalSettled`，选取最高优先级的 `lethalCh`。

   * 当 `hpBefore - totalSettled <= 0` 时依次经过两道致死保护裁决：

     1. **第一道：对称「先致死存活律」**：目标为在场主宠、对手在场主宠已 `CurrentHp <= 0` 且本次伤害未声明 `tag == "allow_mutual_death"` → 直接锁血 `CurrentHp = 1`（不消耗免死次数）。

     2. **第二道：`HookSlot.LethalGuard` 免死裁决**：按 `ActionLayer` 对抗 `LethalGuard` 槽位上的免死层；拦截成功留 `1` 血，所有 `onSuccess` 与 `onFail` 回调均收入 `deferredEndure` 延迟派发。

   * **唯一死亡事实捕获**：`bool diedInCommit = hpBefore > 0 && target.CurrentHp <= 0`。

   * 按通道分摊实扣 `ActualDelta` 并逐条写入 `state.History`（同步累加 `session.ActualRedDamage` / `ActualPinkDamage`）。

3. **Phase C（先落账后反应）**：

   * 按严格因果序执行：`deferredEndure` 延迟回调 → 寄生白伤回血 → 各通道 `After(ChangeHp)` 钩子 → 若 `diedInCommit && target.CurrentHp <= 0` 则调用唯一一次 `DispatchUnitDeath`。

### 3.4 死亡、在场自救（涅槃）与离场/阵亡清理收敛

* **`DispatchUnitDeath`**：

  1. 伴灵阵亡：派发 `OnDeath` → `CleanupUnitOnDeath` → 若有绑定主宠则派发 `OnCompanionDeath`。

  2. 主宠阵亡：预判 `BattleEnded` → `try/finally` 栈式保存并设置 `state.OnDeathUnitInstanceId = victim.InstanceId` → 派发 `RuleTiming.OnDeath`。

  3. **在场自救短路**：若在 `OnDeath` 期间通过 `ReviveUnit(IntParam = 2 / Tag = "self_revive")` 恢复至 `CurrentHp > 0`，立即重算 `BattleEnded` 并直接 `return`（保留 PP 与场上状态，跳过对手 `OnKill` 与 `CleanupUnitOnDeath`）。

  4. **真阵亡收尾**：若仍 `CurrentHp <= 0`，先派发敌方存活击杀者的 `RuleTiming.OnKill`，再统一调用 `CleanupUnitOnDeath`（执行 `MarkEngine.OnUnitDeath` + `ClearUnitTransientState` + `OverlayEngine.OnUnitLeave`），最后重算 `BattleEnded`。

* **离场清理（`CleanupUnitOnLeave`）**：`CommitSwitchUnit` 统一调用，执行 `ClearUnitTransientState` + `OverlayEngine.OnUnitLeave` + `MarkEngine.OnUnitLeave` + `StatusRules.OnOpponentSwitchedOut`（保留 `RemoveOnLeave = false` 与 `ClearOnDeath = false` 持久效果）。

## 4. 投影 `Query / Consume` 分离与持久效果单源生命周期（`Buffs/`）

### 4.1 数值投影读写分离（公理一：读）

* **纯只读 Query**：`OverlayEngine.EvaluateProjectedInt`、`RuleEngine.ProjectInt`、`RuleEngine.ProjectSkillInt` 及所有 `ReadProp` 查询均为 100% 纯只读（不再自动扣减 `RemainingCharges`），可选输出 `List<Overlay> matchedOut` 记录实际参与求值的投影层。

* **裁决点显式 Consume**：仅在决策真正成立的节点调用 `OverlayEngine.ConsumeProjectionCharges(state, matched)`：

  * `TurnClock.Phase2_DetermineOrder`：完成双方先制对比提交 `FirstSide` 后消费 `SkillPriority` 参与层，并将结果缓存至 `BattleState.ResolvedSkillPriorityThisTurn`。

  * `ActionPipeline.CommitUseSkill` Step 4：`SkillGuaranteedHit`（必中成立点）、`SessionAccuracyPct`（实际进入命中掷骰点；必中跳过掷骰时不消费命中层）。

  * `ActionPipeline.CommitUseSkill` Step 5b：`SessionTypeMulPct`、`SessionCritRatePct`（暴击掷骰点）、`SkillPower`（威力计算点）、`SessionDamage`（红伤汇总点）。技能无效、MISS 或撞狮盔免疫时未进入的投影次数完整保留。

  * `ActionPipeline.ApplyCompanionDamageRedirect`：`DamageRedirectPct` 实际分摊成立点。

### 4.2 异常状态代理单源生命周期（公理三：存）

* `UnitState.Statuses` 中的 `StatusEntry.RemainingTurns` 是异常持续回合的**唯一权威源**。

* `Overlay` 新增 `BoundStatusId`（默认 `-1`）；`TurnClock.MountStatusHook` / `MountStatusAfterHook` / `MountStatusProj` 挂载异常代理时显式写入 `BoundStatusId` 并将 `RemainingTurns` 设为 `null`。

* `OverlayEngine.IsStatusProxyOverlay` 优先识别 `BoundStatusId >= 0`（兼容 `"status:"` 标签）；`OverlayEngine.TickTurnEnd` 跳过异常代理独立倒计时，并在回合末自动执行 `OverlayEngine.ReconcileStatusProxies(state)` 清理失主或异常条目已消失的孤立代理层，彻底消除双倒计时漂移。

* `StripByTagNonStatus` 与 `ModifyLifetimeByTag` 继续硬性跳过所有异常代理；异常增删改回合统一走 `ActionKind.ChangeStatus`。

### 4.3 护盾分槽与专属印记引擎（`MarkEngine`）

* 护盾/护罩分槽（`ShieldSlots` / `BarrierSlots`）遵循 `SourceKey` 同源尾插刷新、异源共存、FIFO 扣减。

* 专属印记（`MarkEngine` / `BattleState.Marks`）与 `Overlay` 物理隔离，层数与回合分离、天然免消回合，通过 `mark:<key>@...` 作用域前缀在印记消失时零泄漏拆净衍生叠加层。

## 5. 双轨回合时钟与诊断保护（`Combat/TurnClock.cs`）

* **Phase 0 \~ Phase 5**：开战登场 → 死亡替补 → 锁定双方选技 → 主动切宠、道具与 `OnTurnSwitch` 延迟驱逐 → `OnTurnStart` → `OnDetermineOrder` → 先制与速度定序（提交先制消费与缓存）→ `OnOrderResolved` → 双方出招（含即时额外行动 `FlushExtraActions(false)`）。

* **Phase 6 \~ Phase 7 双轨解耦**：

  * **交互结算轨道（`RunEndTurnInteractionTrack`，受 `!IsInteractionStopped` 门控）**：行动阶段末额外行动 `FlushExtraActions(true)` → `OnActionEnd` → 兜底 `DoT` → `OnTurnEnd`（静态魂印 + 动态叠加层 + 最多 `Policy.MaxTurnEndRescanPasses` 轮新挂载回扫）。

  * **客观时间轨道（`Phase6And7_EndTurn`，只要 `!IsBattleEnded` 始终执行）**：`DecrementStatusTurns` → `OverlayEngine.TickTurnEnd`（含 `ReconcileStatusProxies`）→ `MarkEngine.TickTurnEnd`。

  * **到期回调门控（受 `!IsInteractionStopped` 门控）**：派发未触发到期层的 `OnExpired` 与异常到期衍生结算 `FireExpiredStatuses`。

* **循环保护诊断**：`FlushExtraActions` 触及 `Policy.MaxExtraActionsPerTurn` 或 `RunEndTurnInteractionTrack` 触及 `Policy.MaxTurnEndRescanPasses` 时，自动写入 `BattleState.CausalDiagnostics`。

## 6. 核心架构不变量速查表

1. **禁止绕过管线直改状态**：除 `ActionPipeline` 提交函数外，任何规则或外部模块不得直改基础态。

2. **投影读纯、消费显式**：`EvaluateProjectedInt` 与 `ReadProp` 永远无副作用；次数仅在裁决提交点由 `ConsumeProjectionCharges` 消费。

3. **伤害与死亡唯一入口**：所有非治疗伤害统一走 `SettleDamageBatch`，每次归零事实仅捕获一次，免死回调统一延迟至落账后执行。

4. **显式槽位、零字符串黑名单**：Before 阶段按 `HookSlot` 枚举调度，不再在管线内硬编码标签排除列表。

5. **异常代理单源寿命**：异常回合唯一存于 `UnitState.Statuses`，代理层 `BoundStatusId >= 0` 且 `RemainingTurns == null`，由 `ReconcileStatusProxies` 兜底对齐。

6. **离场与阵亡统一清理**：分别收敛至 `CleanupUnitOnLeave` 与 `CleanupUnitOnDeath`；在场自救复活短路跳过 `OnKill` 与阵亡清理。

7. **因果有界且可诊断**：动作链受 `MaxCausalDepth`、`ActiveRuleIds` 与 `ReentryPolicy` 约束，投影链受 `Overlay.IsEvaluating` 约束，触及保护上限自动写入 `CausalDiagnostics`。

8. **IL2CPP / HybridCLR 安全与零破坏 ABI**：纯 `net472` / C# 9.0、零反射、零 `FieldRVA`、确定性 `XorShiftRng`，不依赖任何游戏客户端运行时或外部引擎框架。