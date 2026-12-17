using System;
using System.Collections.Generic;
using Seer.Battle.Next.Buffs;
using Seer.Battle.Next.Core;
using Seer.Battle.Next.Domain;
using Seer.Battle.Next.Events;
using Seer.Battle.Next.Ledger;
using Seer.Battle.Next.Rules;

namespace Seer.Battle.Next.Combat
{
    public static partial class TurnClock
    {
        public static bool IsBattleEnded(BattleState state)
        {
            if (state == null) return true;
            if (!state.HasAliveUnit(Side.Self) || !state.HasAliveUnit(Side.Opp))
                state.BattleEnded = true;
            return state.BattleEnded;
        }

        public static bool HasDeadActiveUnit(BattleState state)
        {
            if (state == null) return true;
            UnitState self = state.ActiveUnit(Side.Self);
            UnitState opp = state.ActiveUnit(Side.Opp);
            return self == null || self.CurrentHp <= 0 || opp == null || opp.CurrentHp <= 0;
        }

        public static bool IsInteractionStopped(BattleState state)
        {
            return IsBattleEnded(state) || HasDeadActiveUnit(state);
        }

        public static void Phase0_StartBattle(BattleState state)
        {
            if (state == null) return;
            state.Turn = 0;
            state.SetSelectedSkill(Side.Self, null);
            state.SetSelectedSkill(Side.Opp, null);
            state.BattleEnded = false;

            int first = DecideSpeedOrder(state);
            int second = Side.Other(first);
            state.FirstSide = first;

            UnitState leadFirst = state.ActiveUnit(first);
            UnitState leadSecond = state.ActiveUnit(second);

            DispatchTeamBattleStart(state, first);
            if (IsInteractionStopped(state)) return;
            DispatchTeamBattleStart(state, second);
            if (IsInteractionStopped(state)) return;

            FireSwitch(state, first, leadFirst, SwitchReason.BattleStart);
            if (IsInteractionStopped(state)) return;

            // 仅当后手首发精灵未被先手首发强切替换掉时，才执行后手 BattleStart 切入（防止双倍 OnSwitchIn）
            if (state.ActiveUnit(second) == leadSecond)
            {
                FireSwitch(state, second, leadSecond, SwitchReason.BattleStart);
                IsBattleEnded(state);
            }
        }

        public static void Phase1_ResolveDeathSwitch(BattleState state, UnitState selfSub, UnitState oppSub)
        {
            if (IsBattleEnded(state)) return;
            if (selfSub == null && oppSub == null) return;

            // 双死切按即将登场的替补速度定序，同速随机（遵循同阶段双边定序）
            int spdCmp = CompareUnitSpeed(state, selfSub, oppSub);
            int first = spdCmp != 0 ? (spdCmp > 0 ? Side.Self : Side.Opp)
                : (state.Rng != null && state.Rng.RollPercent(50) ? Side.Self : Side.Opp);
            int second = Side.Other(first);
            UnitState firstSub = first == Side.Self ? selfSub : oppSub;
            UnitState secondSub = second == Side.Self ? selfSub : oppSub;

            if (firstSub != null)
            {
                FireSwitch(state, first, firstSub, SwitchReason.OnDeath);
                // 双死切时另一侧尚未换入，不能在此处因另一侧旧宠阵亡提前熔断；仅在单死切或终局时熔断
                if (secondSub == null)
                {
                    if (IsInteractionStopped(state)) return;
                }
                else if (!state.HasAliveUnit(Side.Self) || !state.HasAliveUnit(Side.Opp))
                {
                    state.BattleEnded = true;
                    return;
                }
            }
            if (secondSub != null)
            {
                FireSwitch(state, second, secondSub, SwitchReason.OnDeath);
                IsBattleEnded(state);
            }
        }

        public static bool FireUseItem(BattleState state, int side, BattleItemCommand cmd)
        {
            if (state == null || cmd == null || side < 0 || side >= Side.Count) return false;
            UnitState active = state.ActiveUnit(side);
            if (active == null || active.CurrentHp <= 0) return false;
            BattleItemSlot slot = state.Teams[side].FindItem(cmd.ItemId);
            if (slot == null || slot.Count <= 0 || slot.Kind == BattleItemKind.None) return false;

            SkillState targetSkill = null;
            if (slot.Kind == BattleItemKind.RestorePpSingle)
            {
                for (int i = 0; i < active.Skills.Count; i++)
                {
                    if (active.Skills[i] != null && active.Skills[i].Id == cmd.TargetSkillId)
                    {
                        targetSkill = active.Skills[i];
                        break;
                    }
                }
                if (targetSkill == null) return false;
            }

            slot.Count--;
            state.ActionCancelledThisTurn[side] = true;
            var ctx = new ExecContext(side, active, state.ActiveUnit(Side.Other(side)));

            if (slot.Kind == BattleItemKind.RestorePpSingle)
            {
                ActionPipeline.Execute(state, new ActionRequest
                {
                    Kind = ActionKind.ChangePp,
                    SourceSide = side,
                    SourceUnit = active,
                    TargetSide = side,
                    TargetUnit = active,
                    Skill = targetSkill,
                    IntParam = (int)PpOp.Delta,
                    Amount = slot.Amount > 0 ? slot.Amount : 0,
                    Tag = "battle_item"
                }, ctx, false);
            }
            else if (slot.Kind == BattleItemKind.RestorePpAll)
            {
                for (int i = 0; i < active.Skills.Count; i++)
                {
                    SkillState sk = active.Skills[i];
                    if (sk == null) continue;
                    ActionPipeline.Execute(state, new ActionRequest
                    {
                        Kind = ActionKind.ChangePp,
                        SourceSide = side,
                        SourceUnit = active,
                        TargetSide = side,
                        TargetUnit = active,
                        Skill = sk,
                        IntParam = (int)PpOp.Delta,
                        Amount = slot.Amount > 0 ? slot.Amount : 0,
                        Tag = "battle_item"
                    }, ctx, false);
                }
            }
            else if (slot.Kind == BattleItemKind.HealFixed)
            {
                ActionPipeline.Execute(state, new ActionRequest
                {
                    Kind = ActionKind.ChangeHp,
                    SourceSide = side,
                    SourceUnit = active,
                    TargetSide = side,
                    TargetUnit = active,
                    IntParam = (int)HpChangeKind.ItemHeal,
                    Amount = slot.Amount > 0 ? slot.Amount : 0,
                    Tag = "battle_item"
                }, ctx, false);
            }
            else if (slot.Kind == BattleItemKind.HealPercent)
            {
                int maxHp = RuleEngine.ProjectInt(state, active, ProjField.UnitMaxHp, StatKind.MaxHp, active.MaxHp, ctx);
                int pct = slot.Amount > 0 ? slot.Amount : 0;
                int healAmt = pct > 0 ? (int)((long)maxHp * pct / 100L) : 0;
                ActionPipeline.Execute(state, new ActionRequest
                {
                    Kind = ActionKind.ChangeHp,
                    SourceSide = side,
                    SourceUnit = active,
                    TargetSide = side,
                    TargetUnit = active,
                    IntParam = (int)HpChangeKind.ItemHeal,
                    Amount = healAmt,
                    Tag = "battle_item"
                }, ctx, false);
            }

            ActionPipeline.FlushPendingEnter(state, ctx);
            return true;
        }

        public static int Phase1To3_BeginTurn(
            BattleState state,
            SkillState selfSkill,
            SkillState oppSkill,
            UnitState selfManualSwitch,
            UnitState oppManualSwitch,
            bool forceNoOrder = false,
            BattleItemCommand selfItem = null,
            BattleItemCommand oppItem = null)
        {
            if (IsBattleEnded(state)) return state != null ? state.FirstSide : Side.Self;

            state.Turn++;
            state.SetSelectedSkill(Side.Self, selfManualSwitch == null && selfItem == null ? selfSkill : null);
            state.SetSelectedSkill(Side.Opp, oppManualSwitch == null && oppItem == null ? oppSkill : null);
            state.NoOrderThisTurn = forceNoOrder;
            state.ActionCancelledThisTurn[Side.Self] = false;
            state.ActionCancelledThisTurn[Side.Opp] = false;
            state.SideDotSettledThisTurn[Side.Self] = false;
            state.SideDotSettledThisTurn[Side.Opp] = false;
            state.ResolvedSkillPriorityThisTurn[Side.Self] = null;
            state.ResolvedSkillPriorityThisTurn[Side.Opp] = null;
            state.ExtraActions.Clear();

            bool selfImmediate = false;
            bool oppImmediate = false;
            if (selfManualSwitch != null || oppManualSwitch != null || selfItem != null || oppItem != null)
            {
                int spdFirst = DecideSpeedOrder(state);
                int spdSecond = Side.Other(spdFirst);
                UnitState firstSw = spdFirst == Side.Self ? selfManualSwitch : oppManualSwitch;
                UnitState secondSw = spdSecond == Side.Self ? selfManualSwitch : oppManualSwitch;
                BattleItemCommand firstItem = spdFirst == Side.Self ? selfItem : oppItem;
                BattleItemCommand secondItem = spdSecond == Side.Self ? selfItem : oppItem;

                if (firstSw != null)
                {
                    ActionRecord r1 = FireSwitch(state, spdFirst, firstSw, SwitchReason.Manual);
                    if (spdFirst == Side.Self) selfImmediate = r1.Success;
                    else oppImmediate = r1.Success;
                    if (IsInteractionStopped(state)) return state.FirstSide;
                }
                else if (firstItem != null)
                {
                    bool used1 = FireUseItem(state, spdFirst, firstItem);
                    if (spdFirst == Side.Self) selfImmediate = used1;
                    else oppImmediate = used1;
                    if (IsInteractionStopped(state)) return state.FirstSide;
                }

                if (secondSw != null)
                {
                    ActionRecord r2 = FireSwitch(state, spdSecond, secondSw, SwitchReason.Manual);
                    if (spdSecond == Side.Self) selfImmediate = r2.Success;
                    else oppImmediate = r2.Success;
                    if (IsInteractionStopped(state)) return state.FirstSide;
                }
                else if (secondItem != null)
                {
                    bool used2 = FireUseItem(state, spdSecond, secondItem);
                    if (spdSecond == Side.Self) selfImmediate = used2;
                    else oppImmediate = used2;
                    if (IsInteractionStopped(state)) return state.FirstSide;
                }
            }

            // 延迟驱逐和主动切换同属换宠阶段，替补不继承离场精灵的选技。
            UnitState selfBeforeSwitch = state.ActiveUnit(Side.Self);
            UnitState oppBeforeSwitch = state.ActiveUnit(Side.Opp);
            int startFirst = DecideSpeedOrder(state);
            state.FirstSide = startFirst;
            if (!DispatchTurnTiming(state, startFirst, RuleTiming.OnTurnSwitch))
                return state.FirstSide;

            // 驱逐改变了在场阵容时重新排队。进入回合初以后队列固定。
            if (selfBeforeSwitch != state.ActiveUnit(Side.Self) || oppBeforeSwitch != state.ActiveUnit(Side.Opp))
                startFirst = DecideSpeedOrder(state);
            state.FirstSide = startFirst;
            if (!DispatchTurnTiming(state, startFirst, RuleTiming.OnTurnStart))
                return state.FirstSide;

            selfImmediate |= state.ActionCancelledThisTurn[Side.Self];
            oppImmediate |= state.ActionCancelledThisTurn[Side.Opp];
            selfSkill = state.SelectedSkill(state.ActiveUnit(Side.Self));
            oppSkill = state.SelectedSkill(state.ActiveUnit(Side.Opp));
            // 正式定序：双方均立即行动或免排则置 NoOrder；仅一方立即行动则另一方为唯一常规行动方；否则走定序
            if (forceNoOrder || (selfImmediate && oppImmediate))
            {
                state.NoOrderThisTurn = true;
                state.FirstSide = Side.Self;
            }
            else if (selfImmediate)
            {
                state.FirstSide = Side.Opp;
            }
            else if (oppImmediate)
            {
                state.FirstSide = Side.Self;
            }
            else
            {
                int orderFirst = DecideSpeedOrder(state);
                if (!DispatchTurnTiming(state, orderFirst, RuleTiming.OnDetermineOrder))
                    return state.FirstSide;

                var selfPrioMatched = new List<Overlay>();
                var oppPrioMatched = new List<Overlay>();
                int selfPrio = ReadSkillPriority(state, Side.Self, selfSkill, selfPrioMatched);
                int oppPrio = ReadSkillPriority(state, Side.Opp, oppSkill, oppPrioMatched);
                if (selfPrio != oppPrio)
                    state.FirstSide = selfPrio > oppPrio ? Side.Self : Side.Opp;
                else
                    state.FirstSide = DecideSpeedOrder(state);
                if (selfSkill != null) state.ResolvedSkillPriorityThisTurn[Side.Self] = selfPrio;
                if (oppSkill != null) state.ResolvedSkillPriorityThisTurn[Side.Opp] = oppPrio;
                OverlayEngine.ConsumeProjectionCharges(state, selfPrioMatched);
                OverlayEngine.ConsumeProjectionCharges(state, oppPrioMatched);
            }

            if (!state.NoOrderThisTurn)
                DispatchTurnTiming(state, state.FirstSide, RuleTiming.OnOrderResolved);

            return state.FirstSide;
        }

        private static bool DispatchTurnTiming(BattleState state, int first, RuleTiming timing)
        {
            for (int index = 0; index < Side.Count; index++)
            {
                int side = index == 0 ? first : Side.Other(first);
                var skill = state.SelectedSkill(state.ActiveUnit(side));
                DispatchSideTiming(state, side, timing, skill);
                if (IsInteractionStopped(state)) return false;
            }
            return true;
        }

        public static ActionRecord Phase4Or5_ExecuteAction(BattleState state, int side, SkillState skill)
        {
            if (state == null || side < 0 || side >= Side.Count || IsInteractionStopped(state) || state.ActionCancelledThisTurn[side])
            {
                return new ActionRecord { Turn = state != null ? state.Turn : 0, Kind = ActionKind.UseSkill, Outcome = ActionOutcome.InvalidTarget };
            }

            UnitState actor = state.ActiveUnit(side);
            if (actor == null || actor.CurrentHp <= 0 || skill == null)
            {
                return new ActionRecord { Turn = state.Turn, Kind = ActionKind.UseSkill, Outcome = ActionOutcome.InvalidTarget };
            }

            var ctx = new ExecContext(side, actor, state.ActiveUnit(Side.Other(side)));
            ActionRecord rec = ActionPipeline.Execute(state, new ActionRequest
            {
                Kind = ActionKind.UseSkill,
                ActionLayer = skill.SkillLayer,
                SourceSide = side,
                SourceUnit = actor,
                TargetSide = Side.Other(side),
                TargetUnit = state.ActiveUnit(Side.Other(side)),
                Skill = skill
            }, ctx, false);

            ActionPipeline.FlushPendingEnter(state, ctx);
            IsBattleEnded(state);
            FlushExtraActions(state, false);
            return rec;
        }

        public static void FlushExtraActions(BattleState state, bool atActionPhaseEnd)
        {
            if (state == null || state.ExtraActions.Count == 0) return;
            int maxExtra = state.Policy != null ? state.Policy.MaxExtraActionsPerTurn : 16;
            int guard = 0;
            bool drained = false;
            while (guard < maxExtra && !IsInteractionStopped(state))
            {
                int idx = -1;
                if (atActionPhaseEnd)
                {
                    // KB-10：行动阶段末额外行动期间若触发即时额外行动（AtActionPhaseEnd == false），优先内联消费，共享 guard 上限
                    for (int i = 0; i < state.ExtraActions.Count; i++)
                    {
                        if (!state.ExtraActions[i].AtActionPhaseEnd)
                        {
                            idx = i;
                            break;
                        }
                    }
                }
                if (idx < 0)
                {
                    for (int i = 0; i < state.ExtraActions.Count; i++)
                    {
                        if (state.ExtraActions[i].AtActionPhaseEnd == atActionPhaseEnd)
                        {
                            idx = i;
                            break;
                        }
                    }
                }
                if (idx < 0)
                {
                    drained = true;
                    break;
                }

                guard++;
                ExtraActionEntry entry = state.ExtraActions[idx];
                state.ExtraActions.RemoveAt(idx);
                if (entry == null || entry.Skill == null || !state.IsUnitOnField(entry.Actor)) continue;

                int side = entry.Actor.Side;
                var ctx = new ExecContext(side, entry.Actor, state.ActiveUnit(Side.Other(side)), "ExtraAction", "extra:" + entry.Skill.Id);
                ActionPipeline.Execute(state, new ActionRequest
                {
                    Kind = ActionKind.UseSkill,
                    ActionLayer = entry.Skill.SkillLayer,
                    SourceSide = side,
                    SourceUnit = entry.Actor,
                    TargetSide = Side.Other(side),
                    TargetUnit = state.ActiveUnit(Side.Other(side)),
                    Skill = entry.Skill,
                    IsExtraAction = true
                }, ctx, false);

                ActionPipeline.FlushPendingEnter(state, ctx);
                IsBattleEnded(state);
            }
            if (!drained && guard >= maxExtra && !IsInteractionStopped(state) && state.ExtraActions.Count > 0)
            {
                state.RecordCausalDiagnostic(
                    "MaxExtraActionsPerTurn",
                    string.Format("Turn={0} Executed={1}/{2} Remaining={3} PhaseEnd={4}",
                        state.Turn, guard, maxExtra, state.ExtraActions.Count, atActionPhaseEnd));
            }
        }

        private static ActionRecord FireSwitch(BattleState state, int side, UnitState target, SwitchReason reason)
        {
            if (target == null)
                return new ActionRecord { Turn = state.Turn, Kind = ActionKind.SwitchUnit, Outcome = ActionOutcome.InvalidTarget };
            var ctx = new ExecContext(side, state.ActiveUnit(side), state.ActiveUnit(Side.Other(side)));
            ActionRecord rec = ActionPipeline.Execute(state, new ActionRequest
            {
                Kind = ActionKind.SwitchUnit,
                SourceSide = side,
                SourceUnit = state.ActiveUnit(side),
                TargetSide = side,
                TargetUnit = target,
                SwitchReason = reason
            }, ctx, false);
            ActionPipeline.FlushPendingEnter(state, ctx);
            return rec;
        }

        private static void DispatchTeamBattleStart(BattleState state, int side)
        {
            TeamState team = state.Teams[side];
            UnitState active = team.ActiveUnit;
            if (active != null && active.CurrentHp > 0)
            {
                DispatchUnitTiming(state, active, null, RuleTiming.OnBattleStart);
                if (IsInteractionStopped(state)) return;
            }
            for (int i = 0; i < team.Units.Count; i++)
            {
                UnitState u = team.Units[i];
                if (u == null || u == active || u.CurrentHp <= 0) continue;
                DispatchUnitTiming(state, u, null, RuleTiming.OnBattleStart);
                if (IsInteractionStopped(state)) return;
            }
            for (int i = 0; i < team.Companions.Count; i++)
            {
                UnitState c = team.Companions[i];
                if (c == null || c.CurrentHp <= 0) continue;
                DispatchUnitTiming(state, c, null, RuleTiming.OnBattleStart);
                if (IsInteractionStopped(state)) return;
            }
        }

        private static void DispatchSideTiming(BattleState state, int side, RuleTiming timing, SkillState selectedSkill = null)
        {
            var units = new List<UnitState>(4);
            state.GetFieldUnits(side, units);
            UnitState active = state.ActiveUnit(side);
            for (int i = 0; i < units.Count; i++)
            {
                UnitState u = units[i];
                if (u == null || u.CurrentHp <= 0 || !state.IsUnitOnField(u)) continue;
                SkillState sk = u == active ? selectedSkill : null;
                DispatchUnitTiming(state, u, sk, timing);
                if (IsInteractionStopped(state)) return;
            }
        }

        private static void DispatchUnitTiming(BattleState state, UnitState u, SkillState selectedSkill, RuleTiming timing)
        {
            var ctx = new ExecContext(u.Side, u, state.ActiveUnit(Side.Other(u.Side)));
            ctx.CurrentSkill = selectedSkill;
            ActionPipeline.DispatchTimingRules(state, u, selectedSkill, timing, ctx);
            ActionPipeline.FlushPendingEnter(state, ctx);
        }

        private static int ReadSkillPriority(BattleState state, int side, SkillState skill, List<Overlay> matchedOut = null)
        {
            if (skill == null) return 0;
            var ctx = new ExecContext(side, state.ActiveUnit(side), state.ActiveUnit(Side.Other(side)));
            ctx.CurrentSkill = skill;
            return RuleEngine.ProjectSkillInt(state, skill, ProjField.SkillPriority, skill.Priority, ctx, matchedOut);
        }

        private static int DecideSpeedOrder(BattleState state)
        {
            int cmp = CompareUnitSpeed(state, state.ActiveUnit(Side.Self), state.ActiveUnit(Side.Opp));
            if (cmp != 0) return cmp > 0 ? Side.Self : Side.Opp;
            return state.Rng != null && state.Rng.RollPercent(50) ? Side.Self : Side.Opp;
        }

        private static int CompareUnitSpeed(BattleState state, UnitState a, UnitState b)
        {
            int spdA = ReadUnitEffectiveSpeed(state, a);
            int spdB = ReadUnitEffectiveSpeed(state, b);
            return spdA.CompareTo(spdB);
        }

        private static int ReadUnitEffectiveSpeed(BattleState state, UnitState u)
        {
            if (u == null) return 0;
            var ctx = new ExecContext(u.Side, u, state.ActiveUnit(Side.Other(u.Side)));
            int baseSpd = RuleEngine.ToInt(RuleEngine.ReadProp(state, u, "stat", (int)StatKind.Speed, ctx));
            int stage = RuleEngine.ToInt(RuleEngine.ReadProp(state, u, "stage", (int)StatKind.Speed, ctx));
            double mul = stage >= 0 ? (2.0 + stage) / 2.0 : 2.0 / (2.0 - stage);
            return (int)Math.Floor(baseSpd * mul);
        }
    }
}
