# 按编号查规则和复现问题

先完成 [快速入门](QUICK_START.md) 中的对照实验。下面沿用同一场对战，所有字段均来自 [基准规则库](../Seer.Battle.Next/Data/rules_production.ir.json)。

## 选对编号

| 要查的对象 | JSON 路径示例 | 在对局里设置的位置 |
|---|---|---|
| 技能携带的效果 | `effects["31"]` | `SkillState.Effects` 中的 `SkillEffectBinding.EffectId` |
| 效果参数个数 | `effectArgsNum["31"]` | `SkillEffectBinding.Args` 的长度 |
| 魂印图标 | `soulIcons["1"]` | `UnitState.SoulIconId` |
| 按技能 ID 注册的规则 | `skills["90000"]` | `SkillState.Id`，见 [压力测试示例](../Seer.Battle.Next/Data/stress_tests.ir.json) |

生产库的 `skills` 为空。按效果编号测试时，在技能上添加绑定即可。一个技能可挂多个效果，先单独验证一个，再按需要追加。每个绑定有自己的参数数组。

## 在 PowerShell 中查看单条规则

从仓库根目录执行。`ConvertTo-Json` 的深度参数用于展开嵌套的条件和动作。

~~~powershell
$rules = Get-Content -Raw -Encoding UTF8 Seer.Battle.Next/Data/rules_production.ir.json | ConvertFrom-Json
$rules.effectArgsNum.'31'
$rules.effects.'31' | ConvertTo-Json -Depth 100
$rules.soulIcons.'1' | ConvertTo-Json -Depth 100
~~~

## 从触发时机读到结果

一个编号下可以有多条规则。先用 `ruleId` 定位，再看 `timing` 和可选的 `condition`，最后按顺序读 `body`。`effectArgsNum` 提供参数个数，参数用途要结合 `arg` 节点中的 `intArg` 和上下文判断。索引从 0 开始。

- `eff_31_multi_hit_damage` 在 `BeforeAttack` 读取两个参数，用 `randRange` 得到 `hits`。随后把 `hits × 100` 作为百分比乘数作用于本次 `SessionDamage`。`removeOnActionEnd` 让它在行动结束时移除。观察时以本次结算的体力变化为准。
- `soul_1_dmg_reduce` 在 `OnSwitchIn` 给持有者挂上 `Unit` 作用域的投影。`AsTarget` 表示持有者受击时生效，`MulPct` 的值 90 表示按 90％ 计算。要在首次登场时触发，请在开战前设置图标 ID。

要独立验证 #1，可保留生产库加载和魂印绑定，移除 #31 的绑定块，再与基础对战比较。修改规则时，先在本地副本中只改目标 `ruleId` 下的字段，重新启动示例以加载 JSON，再核对同一回合的结果。提交前检查差异，避免整份 IR 因格式化发生变化。

## 提交可复现的问题

可复制下面的文本到 Issue。用自己的话说明预期，保留数字编号和实际输出。涉及随机效果时，附上双方行动顺序和复现频率。

~~~text
版本或提交号
双方体力、速度与技能配置
效果 ID、Args、魂印图标 ID、所在方
第几回合、谁先动、双方各用了什么
预期结果及依据
实际结果、对应回合输出、测试汇总
~~~

进一步排查可从 [IR 加载器](../Seer.Battle.Next/Rules/IrJsonLoader.cs)、[规则执行器](../Seer.Battle.Next/Rules/RuleEngine.cs) 和 [核心架构](CORE_ARCHITECTURE.md) 继续阅读。
