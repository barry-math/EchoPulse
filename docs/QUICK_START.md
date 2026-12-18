# 从第一场对战到验证一个效果

在 Windows 上安装 .NET SDK 和 .NET Framework 4.7.2 或更高版本。首次构建需要从 NuGet 还原引用程序集。打开 PowerShell，进入同时包含 `README.md`、`Opponents` 和 `Seer.Battle.Next` 的仓库根目录。下面的相对路径都从这里解析。

## 先跑原始对战

~~~powershell
dotnet run --project Seer.Battle.Next/tests/EngineTests/EngineTests.csproj -c Release
~~~

`Duel()` 每回合输出我方和对方的剩余体力。最后一行 `failed 0` 表示本次运行的检查全部通过。默认对战使用基础技能。`Main()` 将压力测试 IR 载入单独的规则本，供加载检查使用。

## 找到队伍与技能

打开 [Program.cs](../Seer.Battle.Next/tests/EngineTests/Program.cs) 的 `CreateBattle()` 。循环为每方创建一个 `UnitState`，设置体力、速度和基础属性，再用 `unit.Skills.Add` 配置技能。示例双方初始体力均为 300，技能威力均为 110。我方速度 120，对方速度 100。`Duel()` 让己方执行第一个合法指令，对方用固定种子的随机控制器决策。

## 给我方技能绑定效果 #31

在 `CreateBattle()` 的组队循环结束后、`TurnClock.Phase0_StartBattle(state);` 之前插入以下代码。保留原有开战调用。每个新对局加载一次生产库。

~~~csharp
string path = Path.Combine("Seer.Battle.Next", "Data", "rules_production.ir.json");
IrJsonLoader.LoadIntoRuleBook(state.Rules, File.ReadAllText(path));

var skill = state.ActiveUnit(Side.Self).Skills[0];
skill.Effects.Add(new SkillEffectBinding
{
    EffectId = 31,
    Args = new[] { 2, 2 }
});
~~~

重新执行上面的命令。`Args` 的两项分别给出段数下限与上限。这里都设为 2，便于重复观察。技能本身的 `Id` 仍为 1。

## 再给对方装上魂印图标 #1

紧接上一个代码块，仍在开战前，追加这一行后再次运行。

~~~csharp
state.ActiveUnit(Side.Opp).SoulIconId = 1;
~~~

下表是 v0.1.0 示例配置的首回合输出。先看斜线右边的对方体力，再看双方是否都有机会行动。

| 配置 | 首回合输出 |
|---|---|
| 基础技能 | `Turn 1 \| HP 170 / 179` |
| 我方绑定 #31 | `Turn 1 \| HP 170 / 58` |
| 我方绑定 #31，对方装上魂印图标 #1 \| `Turn 1 | HP 170 / 83` |

若出现文件找不到的错误，检查 PowerShell 当前目录能否访问 `Seer.Battle.Next/Data/rules_production.ir.json`。将示例移到其他程序时，请把读取路径改为该程序实际使用的数据位置。

接下来可按 [规则指南](RULES_GUIDE.md) 替换效果、查参数或整理复现步骤。
