# EchoPulse

**EchoPulse** 是 **EchoTrace（星迹回响）** 的独立开源战斗引擎核心——一个纯 C#、数据驱动的跨年代回合制 PVP 战斗内核与 AI 决策推演底座。以简洁核心实现数千条效果。**本项目仅供机制研究与开源共创，基于 GNU AGPL-3.0 协议开源——任何衍生修改或网络部署均须同等开源。**

## 仓库结构

| 路径 | 说明 |
|---|---|
| `Seer.Battle.Next/` | 独立战斗微内核（`Core/`、`Domain/`、`Events/`、`Buffs/`、`Ledger/`、`Combat/`、`Rules/`） |
| `Seer.Battle.Next/Data/` | 规则 IR 数据：`rules_production.ir.json`（基准规则库，纯数字 ID 索引）与 `stress_tests.ir.json`（压力测试示例） |
| `Seer.Battle.Next/tests/EngineTests/` | 独立对战示例与核心回归测试 |
| `Opponents/` | 对战 AI 抽象契约（`IOpponentController`）、战局深拷贝与前向推演底座（`BattleStateCloner`、`BattleSimulator`）、异步调度器（`DecisionWorker`）、基线随机对手与预留的 LLM 战略顾问接口（`IBattleStrategyAdvisor`） |
| `docs/CORE_ARCHITECTURE.md` | [核心架构说明](docs/CORE_ARCHITECTURE.md)（四条核心公理、显式 `HookSlot`、统一伤害批次与双轨回合时钟） |
| `docs/QUICK_START.md` | [快速入门](docs/QUICK_START.md)（从第一场对战到绑定技能效果与魂印对照实验） |
| `docs/RULES_GUIDE.md` | [规则指南](docs/RULES_GUIDE.md)（按编号查规则、读懂 IR 与提交可复现 Issue） |

## 当前状态

- 核心战斗管线、基准规则库与 AI 推演底座均已可脱离客户端独立编译运行。
- 规则库当前进度：实装精灵序号覆盖至 `#3788`，已实现技能效果 **1,286** 条（主线覆盖至 `#1500`）、魂印效果 **980** 条（截至 `#1061`），并支持部分套装与称号功能。
- 注意：**免死与涅槃类效果仍有待进一步优化**。并仍有可能有零星bug

## 快速运行

环境要求：安装 .NET SDK（支持构建 `net472`，首次构建会自动通过 NuGet 还原 `Microsoft.NETFramework.ReferenceAssemblies.net472`）。在本仓库根目录执行：

```powershell
dotnet run --project Seer.Battle.Next/tests/EngineTests/EngineTests.csproj -c Release
```

该命令会同时编译引擎核心与 `Opponents`，运行独立对战示例（打印每回合剩余体力），并执行核心回归与 IR 加载校验。

## 接入指南

- **对战驱动**：参考 [示例入口](Seer.Battle.Next/tests/EngineTests/Program.cs)，通过构造 `BattleState` 与 `BattleSimulator.StepTurn` 驱动回合推进。
- **规则加载**：在 `TurnClock.Phase0_StartBattle` 之前，将 JSON 字符串传给 `IrJsonLoader.LoadIntoRuleBook(state.Rules, json)`。规则以数字 ID 索引，自定义规则结构可参考 `Seer.Battle.Next/Data/stress_tests.ir.json`。
- **接入自定义 AI**：实现 `Opponents/Contracts.cs` 中的 `IOpponentController` 接口，使用 `BattleStateCloner.Clone` 在克隆体上进行前向推演，严禁修改活体 `BattleState`。

## 协作与贡献约定

欢迎熟悉 2009–2022 机制的开发者与回合制博弈 AI 同好参与共创（未来跨年代泛用 AI 计划：`Harmonic` / `Oracle`）。提交 Issue 或 PR 前请遵守以下约定：

1. **版权与数据红线**：严禁在规则 JSON、代码注释、测试或文档中粘贴官方美术/音频、原始解包表或技能/魂印原文文案；规则条目仅使用数字 ID 与机制描述，审阅时请自行对照正版客户端或公开图鉴编号。
2. **收录范围**：仅收录 **2009–2022** 历史年代机制，暂时不接受 2023–2026 内容。
3. **提 PR / 报 Bug 规范**：反馈问题或提交修复请按 **「场景 → 预期结果 → 当前实际结果」** 写清复现步骤，并附上 `EngineTests` 的运行结果；不接受无复现信息的催更。

## 开源许可

本项目采用 **GNU AGPL-3.0** 协议开源，详见根目录 `LICENSE`。
