using System;
using System.IO;
using Seer.Battle.Next.Buffs;
using Seer.Battle.Next.Combat;
using Seer.Battle.Next.Domain;
using Seer.Battle.Next.Rules;
using Seer.Opponents;

internal static class Program
{
    private static int passed;
    private static int failed;

    private static void Check(string name, bool success, string detail = "")
    {
        if (success)
        {
            passed++;
            return;
        }

        failed++;
        Console.Error.WriteLine($"FAIL {name} {detail}");
    }

    private static BattleState CreateBattle()
    {
        var state = new BattleState { ForceCritMode = 0 };
        for (int side = 0; side < Side.Count; side++)
        {
            var unit = new UnitState
            {
                InstanceId = side + 1,
                CatchTime = side + 1,
                PetId = side + 1,
                Side = side,
                CurrentHp = 300,
                MaxHp = 300,
                BaseElementId = 1
            };
            for (int i = 0; i < unit.BaseStats.Length; i++)
                unit.BaseStats[i] = 100;
            unit.BaseStats[(int)StatKind.Speed] = 120 - side * 20;
            unit.BaseStats[(int)StatKind.MaxHp] = unit.MaxHp;
            unit.Skills.Add(new SkillState
            {
                Id = 1 + side,
                Category = SkillCategory.Physical,
                ElementId = 1,
                Power = 110,
                IsGuaranteedHit = true,
                MaxPp = 20,
                CurrentPp = 20
            });
            state.Teams[side].Units.Add(unit);
        }
        TurnClock.Phase0_StartBattle(state);
        return state;
    }

    private static void Duel()
    {
        BattleState state = CreateBattle();
        var opponent = new RandomOpponent(17);
        for (int round = 1; round <= 20 && !TurnClock.IsBattleEnded(state); round++)
        {
            var legal = BattleSimulator.GetLegalCommands(state, Side.Self, false);
            var replies = BattleSimulator.GetLegalCommands(state, Side.Opp, false);
            BattleSimulator.StepTurn(state, legal[0], opponent.DecideTurn(replies));
            Console.WriteLine($"Turn {round} | HP {state.ActiveUnit(0).CurrentHp} / {state.ActiveUnit(1).CurrentHp}");
        }
        Check("duel_completed", TurnClock.IsBattleEnded(state)
            && state.HasAliveUnit(0) != state.HasAliveUnit(1));
    }

    private static void TestMarkScopes()
    {
        BattleState state = CreateBattle();
        var unit = state.ActiveUnit(0);
        state.Marks.Add(new MarkEntry { Key = "sample", Scope = OverlayScope.Unit,
            OwnerUnitInstanceId = unit.InstanceId, OwnerSide = 0, Stacks = 2, RemainingTurns = 1 });
        state.Marks.Add(new MarkEntry { Key = "sample", Scope = OverlayScope.Side,
            OwnerSide = 0, Stacks = 3, RemainingTurns = -1 });
        state.Marks.Add(new MarkEntry { Key = "sample", Scope = OverlayScope.Field,
            Stacks = 4, RemainingTurns = -1 });
        Check("unit_stacks", MarkEngine.Query(state, unit, "sample", false) == 2);
        Check("unit_isolation", MarkEngine.Query(state, state.ActiveUnit(1), "sample", false) == 0);
        Check("side_stacks", MarkEngine.Query(state, state.Teams[0], "sample", false) == 3);
        Check("side_isolation", MarkEngine.Query(state, state.Teams[1], "sample", false) == 0);
        Check("field_stacks", MarkEngine.Find(state, "sample", OverlayScope.Field, -1, -1)?.Stacks == 4);
        MarkEngine.TickTurnEnd(state);
        Check("unit_expired", MarkEngine.Query(state, unit, "sample", false) == 0 && state.Marks.Count == 2);
    }

    private static int Main()
    {
        Duel();
        TestMarkScopes();
        string path = Path.Combine(AppContext.BaseDirectory, "stress_tests.ir.json");
        var rules = new RuleBook();
        int loaded = IrJsonLoader.LoadIntoRuleBook(rules, File.ReadAllText(path));
        Check("load_ir", loaded > 0 && rules.SkillRules.ContainsKey(90000));
        KernelV120LockTests.Run(Check);
        KernelAxiomCompletionTests.Run(Check);
        Console.WriteLine($"Passed {passed}, failed {failed}");
        return failed == 0 ? 0 : 1;
    }
}
