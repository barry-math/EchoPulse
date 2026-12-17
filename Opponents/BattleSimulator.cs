using System;
using System.Collections.Generic;
using Seer.Battle.Next.Combat;
using Seer.Battle.Next.Domain;
using Seer.Battle.Next.Ledger;

namespace Seer.Opponents
{
    /// <summary>
    /// Isolated forward-simulation helper over cloned BattleState instances (V1.0.4).
    /// Supports UseSkill, Switch, Wait, and UseItem (HP/PP potions) via TurnClock.
    /// Never accesses live engine singleton state; all mutations stay inside the detached clone.
    /// </summary>
    public static class BattleSimulator
    {
        public static BattleCommand[] GetLegalCommands(BattleState state, int side, bool replacement)
        {
            var commands = new List<BattleCommand>();
            if (state == null || side < 0 || side >= Side.Count) return commands.ToArray();
            if (state.BattleEnded || !state.HasAliveUnit(side) || !state.HasAliveUnit(Side.Other(side)))
                return commands.ToArray();

            UnitState active = state.ActiveUnit(side);
            if (!replacement && active != null && active.CurrentHp > 0)
            {
                UnitState oppActive = state.ActiveUnit(Side.Other(side));
                for (int i = 0; i < active.Skills.Count; i++)
                {
                    SkillState skill = active.Skills[i];
                    if (skill == null) continue;
                    var req = new ActionRequest
                    {
                        Kind = ActionKind.UseSkill,
                        SourceSide = side,
                        SourceUnit = active,
                        TargetSide = Side.Other(side),
                        TargetUnit = oppActive,
                        Skill = skill
                    };
                    if (ActionPipeline.CanExecute(state, req, null))
                        commands.Add(new BattleCommand(BattleCommandKind.UseSkill, skill.Id));
                }

                List<BattleItemSlot> items = state.Teams[side].Items;
                if (items != null)
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        BattleItemSlot item = items[i];
                        if (item == null || item.ItemId <= 0 || item.Count <= 0) continue;
                        if (item.Kind == BattleItemKind.RestorePpSingle)
                        {
                            for (int s = 0; s < active.Skills.Count; s++)
                            {
                                SkillState sk = active.Skills[s];
                                if (sk != null && sk.Id > 0)
                                    commands.Add(new BattleCommand(BattleCommandKind.UseItem, item.ItemId, sk.Id));
                            }
                        }
                        else if (item.Kind == BattleItemKind.RestorePpAll
                              || item.Kind == BattleItemKind.HealFixed
                              || item.Kind == BattleItemKind.HealPercent)
                        {
                            commands.Add(new BattleCommand(BattleCommandKind.UseItem, item.ItemId, 0));
                        }
                    }
                }
            }

            List<UnitState> units = state.Teams[side].Units;
            for (int i = 0; i < units.Count; i++)
            {
                UnitState unit = units[i];
                if (unit == null || unit == active || unit.CurrentHp <= 0 || unit.IsCompanion) continue;
                if (replacement)
                {
                    commands.Add(new BattleCommand(BattleCommandKind.Switch, unit.CatchTime));
                }
                else
                {
                    var req = new ActionRequest
                    {
                        Kind = ActionKind.SwitchUnit,
                        SourceSide = side,
                        SourceUnit = active,
                        TargetSide = side,
                        TargetUnit = unit,
                        SwitchReason = SwitchReason.Manual
                    };
                    if (ActionPipeline.CanExecute(state, req, null))
                        commands.Add(new BattleCommand(BattleCommandKind.Switch, unit.CatchTime));
                }
            }

            if (!replacement && commands.Count == 0)
                commands.Add(new BattleCommand(BattleCommandKind.Wait, 0));

            return commands.ToArray();
        }

        /// <summary>
        /// Advances a detached BattleState by one full turn (Phase 1-3 -> Phase 4-5 -> Phase 6-7),
        /// supporting skills, voluntary switches, and battle potions (BattleItemCommand).
        /// </summary>
        public static void StepTurn(BattleState state, BattleCommand selfCmd, BattleCommand oppCmd)
        {
            if (state == null || TurnClock.IsBattleEnded(state)) return;

            SkillState selfSkill = ResolveSkill(state, Side.Self, selfCmd);
            SkillState oppSkill = ResolveSkill(state, Side.Opp, oppCmd);
            UnitState selfSwitch = ResolveSwitch(state, Side.Self, selfCmd);
            UnitState oppSwitch = ResolveSwitch(state, Side.Opp, oppCmd);
            BattleItemCommand selfItem = ResolveItem(selfCmd);
            BattleItemCommand oppItem = ResolveItem(oppCmd);

            int firstSide = TurnClock.Phase1To3_BeginTurn(
                state,
                selfSkill,
                oppSkill,
                selfSwitch,
                oppSwitch,
                false,
                selfItem,
                oppItem);
            int secondSide = Side.Other(firstSide);

            if (!TurnClock.IsInteractionStopped(state))
            {
                SkillState firstSkill = firstSide == Side.Self ? selfSkill : oppSkill;
                if (firstSkill != null)
                    TurnClock.Phase4Or5_ExecuteAction(state, firstSide, firstSkill);
            }

            if (!TurnClock.IsInteractionStopped(state))
            {
                SkillState secondSkill = secondSide == Side.Self ? selfSkill : oppSkill;
                if (secondSkill != null)
                    TurnClock.Phase4Or5_ExecuteAction(state, secondSide, secondSkill);
            }

            TurnClock.Phase6And7_EndTurn(state);
        }

        /// <summary>
        /// Resolves death replacements on a detached BattleState without consuming a turn.
        /// </summary>
        public static void StepReplacement(BattleState state, BattleCommand selfCmd, BattleCommand oppCmd)
        {
            if (state == null || TurnClock.IsBattleEnded(state)) return;
            UnitState selfSub = ResolveSwitch(state, Side.Self, selfCmd);
            UnitState oppSub = ResolveSwitch(state, Side.Opp, oppCmd);
            if (selfSub == null && oppSub == null) return;
            TurnClock.Phase1_ResolveDeathSwitch(state, selfSub, oppSub);
        }

        public static BattleState CloneAndStepTurn(BattleState source, BattleCommand selfCmd, BattleCommand oppCmd, int rngSeed)
        {
            BattleState next = BattleStateCloner.Clone(source, rngSeed);
            StepTurn(next, selfCmd, oppCmd);
            return next;
        }

        public static BattleState CloneAndStepReplacement(BattleState source, BattleCommand selfCmd, BattleCommand oppCmd, int rngSeed)
        {
            BattleState next = BattleStateCloner.Clone(source, rngSeed);
            StepReplacement(next, selfCmd, oppCmd);
            return next;
        }

        public static SkillState ResolveSkill(BattleState state, int side, BattleCommand cmd)
        {
            if (state == null || cmd == null || cmd.Kind != BattleCommandKind.UseSkill) return null;
            UnitState active = state.ActiveUnit(side);
            if (active == null || active.CurrentHp <= 0) return null;
            for (int i = 0; i < active.Skills.Count; i++)
            {
                SkillState sk = active.Skills[i];
                if (sk != null && sk.Id == cmd.Value) return sk;
            }
            return null;
        }

        public static UnitState ResolveSwitch(BattleState state, int side, BattleCommand cmd)
        {
            if (state == null || cmd == null || cmd.Kind != BattleCommandKind.Switch) return null;
            UnitState active = state.ActiveUnit(side);
            List<UnitState> units = state.Teams[side].Units;
            for (int i = 0; i < units.Count; i++)
            {
                UnitState u = units[i];
                if (u != null && u != active && u.CurrentHp > 0 && !u.IsCompanion && u.CatchTime == cmd.Value)
                    return u;
            }
            return null;
        }

        public static BattleItemCommand ResolveItem(BattleCommand cmd)
        {
            if (cmd == null || cmd.Kind != BattleCommandKind.UseItem || cmd.Value <= 0) return null;
            return new BattleItemCommand
            {
                ItemId = cmd.Value,
                TargetSkillId = cmd.SecondaryValue
            };
        }

        public static BattleItemSlot FindItemSlot(BattleState state, int side, int itemId)
        {
            if (state == null || side < 0 || side >= Side.Count || itemId <= 0) return null;
            List<BattleItemSlot> items = state.Teams[side].Items;
            if (items == null) return null;
            for (int i = 0; i < items.Count; i++)
            {
                BattleItemSlot slot = items[i];
                if (slot != null && slot.ItemId == itemId) return slot;
            }
            return null;
        }
    }
}
