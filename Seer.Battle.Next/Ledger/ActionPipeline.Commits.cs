using System;
using System.Collections.Generic;
using Seer.Battle.Next.Buffs;
using Seer.Battle.Next.Combat;
using Seer.Battle.Next.Domain;
using Seer.Battle.Next.Events;
using Seer.Battle.Next.Rules;

namespace Seer.Battle.Next.Ledger
{
    /// <summary>ActionPipeline 领域状态提交器：血量治疗、伴灵、护盾、能力等级、异常、PP、换宠/离场阵亡清理、复活、印记与规则触发。</summary>
    public static partial class ActionPipeline
    {
        private static void CommitChangeHp(BattleState state, ActionRequest req, ActionRecord rec, ExecContext ctx)
        {
            // 非回复类伤害已在 Execute() 统一走 SettleDamageBatch；此处仅负责 Heal / ItemHeal
            UnitState u = req.TargetUnit;
            if (u == null || u.CurrentHp <= 0)
            {
                rec.Outcome = ActionOutcome.InvalidTarget;
                return;
            }

            int maxHp = RuleEngine.ProjectInt(state, u, ProjField.UnitMaxHp, StatKind.MaxHp, u.MaxHp, ctx);
            int heal = req.Amount < 0 ? 0 : req.Amount;
            int before = u.CurrentHp;
            u.CurrentHp = before + heal > maxHp ? maxHp : before + heal;
            rec.ActualDelta = u.CurrentHp - before;
        }

        private static void CommitSpawnCompanion(BattleState state, ActionRequest req, ActionRecord rec, ExecContext ctx)
        {
            UnitState owner = req.TargetUnit;
            var comp = new UnitState
            {
                InstanceId = ++state.NextCompanionInstanceId,
                Side = req.TargetSide,
                IsCompanion = true,
                CompanionKey = req.Tag,
                OwnerUnitInstanceId = owner != null ? owner.InstanceId : 0,
                PetId = req.IntParam > 0 ? req.IntParam : 0,
                SoulIconId = req.IntParam2 > 0 ? req.IntParam2 : 0,
                MaxHp = req.Amount,
                CurrentHp = req.Amount,
                BaseElementId = req.ElementId > 0 ? req.ElementId : (owner != null ? owner.BaseElementId : 0),
                Level = owner != null ? owner.Level : 100
            };

            if (owner != null)
            {
                for (int i = 0; i < comp.BaseStats.Length && i < owner.BaseStats.Length; i++)
                    comp.BaseStats[i] = owner.BaseStats[i];
            }
            comp.BaseStats[(int)StatKind.MaxHp] = req.Amount;

            state.Teams[req.TargetSide].Companions.Add(comp);
            rec.ResultObject = comp;
            rec.ActualDelta = comp.MaxHp;

            if (comp.SoulIconId > 0 || comp.SoulId > 0)
            {
                ExecContext spawnCtx = ctx != null
                    ? ctx.ChildScope(comp.Side, comp, state.ActiveUnit(Side.Other(comp.Side)), null, rec, null)
                    : new ExecContext(comp.Side, comp, state.ActiveUnit(Side.Other(comp.Side)));
                DispatchTimingRules(state, comp, null, RuleTiming.OnBattleStart, spawnCtx);
            }
        }

        private static void CommitSwapWithCompanion(BattleState state, ActionRequest req, ActionRecord rec)
        {
            TeamState team = state.Teams[req.TargetSide];
            UnitState oldMain = team.ActiveUnit;
            UnitState newMain = req.TargetUnit;
            int compIdx = team.Companions.IndexOf(newMain);
            if (oldMain == null || compIdx < 0)
            {
                rec.Outcome = ActionOutcome.InvalidTarget;
                return;
            }

            team.Units[team.ActiveIndex] = newMain;
            team.Companions[compIdx] = oldMain;

            newMain.IsCompanion = false;
            newMain.OwnerUnitInstanceId = 0;
            oldMain.IsCompanion = true;
            oldMain.OwnerUnitInstanceId = newMain.InstanceId;

            rec.ResultObject = newMain;
            rec.ActualDelta = 1;
        }

        private static void CommitQueueExtraAction(BattleState state, ActionRequest req, ActionRecord rec)
        {
            UnitState actor = req.TargetUnit ?? req.SourceUnit;
            if (actor == null || req.Skill == null)
            {
                rec.Outcome = ActionOutcome.InvalidTarget;
                return;
            }

            var entry = new ExtraActionEntry
            {
                Actor = actor,
                Skill = req.Skill,
                AtActionPhaseEnd = req.IntParam != 0
            };
            state.ExtraActions.Add(entry);
            rec.ResultObject = entry;
            rec.ActualDelta = 1;
        }

        private static void CommitChangeShield(BattleState state, ActionRequest req, ActionRecord rec)
        {
            UnitState u = req.TargetUnit;
            if (u == null)
            {
                rec.Outcome = ActionOutcome.InvalidTarget;
                return;
            }

            ShieldSlot slot = (ShieldSlot)req.IntParam;
            ShieldOp op = (ShieldOp)req.IntParam2;
            List<ShieldEntry> slots = slot == ShieldSlot.Shield ? u.ShieldSlots : u.BarrierSlots;
            int before = slot == ShieldSlot.Shield ? u.Shield : u.Barrier;

            if (op == ShieldOp.Clear || (op == ShieldOp.Set && req.Amount <= 0))
            {
                if (string.IsNullOrEmpty(req.Tag)) slots.Clear();
                else RemoveShieldBySource(slots, req.Tag);
            }
            else if (op == ShieldOp.Delta && req.Amount < 0)
            {
                // 受击扣盾：严格按 MountSeq 时间线顺序（先进先出）逐槽扣减，归零移除
                int rem = -req.Amount;
                for (int i = 0; i < slots.Count && rem > 0; )
                {
                    int take = rem < slots[i].Current ? rem : slots[i].Current;
                    slots[i].Current -= take;
                    rem -= take;
                    if (slots[i].Current <= 0) slots.RemoveAt(i);
                    else i++;
                }
            }
            else if (req.Amount > 0)
            {
                // 同源覆盖 + 新时间线追加队尾（与 OverlayEngine.Mount 同构）；异源独立共存
                string srcKey = !string.IsNullOrEmpty(req.Tag) ? req.Tag : "default";
                int prevVal = RemoveShieldBySource(slots, srcKey);
                int val = (op == ShieldOp.TakeMax && prevVal > req.Amount) ? prevVal : req.Amount;
                slots.Add(new ShieldEntry
                {
                    SourceKey = srcKey,
                    Current = val,
                    MountSeq = state != null ? ++state.NextShieldSeq : 0
                });
            }

            int after = slot == ShieldSlot.Shield ? u.Shield : u.Barrier;
            rec.ActualDelta = after - before;
        }

        private static int RemoveShieldBySource(List<ShieldEntry> slots, string sourceKey)
        {
            int maxRemoved = 0;
            for (int i = slots.Count - 1; i >= 0; i--)
            {
                if (string.Equals(slots[i].SourceKey, sourceKey, StringComparison.Ordinal))
                {
                    if (slots[i].Current > maxRemoved) maxRemoved = slots[i].Current;
                    slots.RemoveAt(i);
                }
            }
            return maxRemoved;
        }

        private static void CommitChangeStage(ActionRequest req, ActionRecord rec)
        {
            UnitState u = req.TargetUnit;
            if (u == null || u.CurrentHp <= 0)
            {
                rec.Outcome = ActionOutcome.InvalidTarget;
                return;
            }

            StageOp op = (StageOp)req.IntParam;
            int statIdx = req.IntParam2; // -1 = 全部6维战斗能力（自动跳过MaxHp=5）; 0..6(!=5) = 单维索引
            if (statIdx < -1 || statIdx >= u.Stages.Length || statIdx == (int)StatKind.MaxHp)
            {
                rec.Outcome = ActionOutcome.InvalidTarget;
                return;
            }

            int totalDelta = 0;
            int start = statIdx == -1 ? 0 : statIdx;
            int end = statIdx == -1 ? u.Stages.Length - 1 : statIdx;

            for (int i = start; i <= end; i++)
            {
                if (i == (int)StatKind.MaxHp) continue;
                int before = u.Stages[i];
                int after = before;
                switch (op)
                {
                    case StageOp.Delta: after = before + req.Amount; break;
                    case StageOp.Clear: after = 0; break;
                    case StageOp.Invert: after = -before; break;
                    case StageOp.Set: after = req.Amount; break;
                }
                if (after > 6) after = 6;
                if (after < -6) after = -6;
                u.Stages[i] = after;
                totalDelta += Math.Abs(after - before);
            }

            rec.ActualDelta = totalDelta;
        }

        private static void CommitChangeStatus(BattleState state, ActionRequest req, ActionRecord rec, ExecContext ctx)
        {
            UnitState u = req.TargetUnit;
            if (u == null || u.CurrentHp <= 0)
            {
                rec.Outcome = ActionOutcome.InvalidTarget;
                return;
            }

            StatusOp op = (StatusOp)req.IntParam;
            int statusId = req.Amount;

            if (op == StatusOp.Inflict)
            {
                if (StatusRules.IsImmuneByElement(state, u, statusId, ctx))
                {
                    rec.Outcome = ActionOutcome.InvalidTarget;
                    rec.ActualDelta = 0;
                    return;
                }

                // 2018 异常抗性与状态 ID 21（异常免疫）：
                // 1) 已处于状态 21 时直接免疫新异常，不再重复触发异常抗性；
                // 2) 否则若目标对该 statusId 配置了 >0% 抗性，立即额外 roll 一次抗性，触发后抵挡本次异常并赋予 2 回合状态 21。
                if (statusId != StatusSlot.AbnormalImmune && req.ActionLayer < PriorityLayer.L3_Absolute)
                {
                    bool hasAbnormalImmune = false;
                    for (int i = 0; i < u.Statuses.Count; i++)
                    {
                        if (u.Statuses[i].StatusId == StatusSlot.AbnormalImmune && u.Statuses[i].RemainingTurns > 0)
                        {
                            hasAbnormalImmune = true;
                            break;
                        }
                    }
                    if (hasAbnormalImmune)
                    {
                        rec.Outcome = ActionOutcome.Pierced;
                        rec.ActualDelta = 0;
                        return;
                    }

                    int resistPct = u.Resistance != null ? u.Resistance.GetStatusResistPct(statusId) : 0;
                    if (resistPct > 0)
                    {
                        bool resisted = resistPct >= 100 || (state.Rng != null && state.Rng.RollPercent(resistPct));
                        if (resisted)
                        {
                            bool updatedImmune = false;
                            for (int i = 0; i < u.Statuses.Count; i++)
                            {
                                if (u.Statuses[i].StatusId == StatusSlot.AbnormalImmune)
                                {
                                    u.Statuses[i].RemainingTurns = 2;
                                    updatedImmune = true;
                                    break;
                                }
                            }
                            if (!updatedImmune)
                            {
                                u.Statuses.Add(new StatusEntry { StatusId = StatusSlot.AbnormalImmune, RemainingTurns = 2 });
                            }
                            StatusRules.SyncStatusOverlays(state, u, StatusSlot.AbnormalImmune, 2);
                            rec.Outcome = ActionOutcome.Pierced;
                            rec.ActualDelta = 0;
                            return;
                        }
                    }
                }

                // 未传入 >0 持续回合数时，默认随机 2~3 回合（置于免疫/抗性校验之后，避免被拦截白耗 RNG）
                int turns = req.IntParam2 > 0 ? req.IntParam2 : (state.Rng != null ? 2 + state.Rng.NextInt(2) : 2);
                int effectiveTurns = statusId == StatusSlot.Weaken && turns > 5 ? 5 : turns;
                bool updated = false;
                for (int i = 0; i < u.Statuses.Count; i++)
                {
                    if (u.Statuses[i].StatusId == statusId)
                    {
                        if (statusId == StatusSlot.Weaken)
                        {
                            int stacked = u.Statuses[i].RemainingTurns + turns;
                            effectiveTurns = stacked > 5 ? 5 : stacked;
                        }
                        u.Statuses[i].RemainingTurns = effectiveTurns;
                        updated = true;
                        break;
                    }
                }
                if (!updated)
                {
                    u.Statuses.Add(new StatusEntry { StatusId = statusId, RemainingTurns = effectiveTurns });
                }

                StatusRules.SyncStatusOverlays(state, u, statusId, effectiveTurns);
                rec.ResultObject = statusId;
                rec.ActualDelta = 1;
            }
            else if (op == StatusOp.SetTurns)
            {
                int turns = req.IntParam2 > 0 ? req.IntParam2 : (state.Rng != null ? 2 + state.Rng.NextInt(2) : 2);
                bool found = false;
                for (int i = 0; i < u.Statuses.Count; i++)
                {
                    if (u.Statuses[i].StatusId == statusId)
                    {
                        u.Statuses[i].RemainingTurns = turns;
                        found = true;
                        break;
                    }
                }
                if (!found)
                {
                    rec.Outcome = ActionOutcome.InvalidTarget;
                    return;
                }
                StatusRules.SyncStatusOverlays(state, u, statusId, turns);
                rec.ResultObject = statusId;
                rec.ActualDelta = 1;
            }
            else
            {
                // statusId < 0 (-1) 清空全部异常；statusId == 0 精确只解除麻痹(Paralysis=0)
                int removed = 0;
                for (int i = u.Statuses.Count - 1; i >= 0; i--)
                {
                    int curId = u.Statuses[i].StatusId;
                    if (statusId < 0 || curId == statusId)
                    {
                        u.Statuses.RemoveAt(i);
                        OverlayEngine.StripByTag(state, u.Side, u, "status:" + curId);
                        removed++;
                    }
                }
                rec.ActualDelta = removed;
                rec.ResultObject = statusId;
            }
        }

        private static void CommitChangePp(ActionRequest req, ActionRecord rec)
        {
            SkillState sk = req.Skill;
            if (sk == null)
            {
                rec.Outcome = ActionOutcome.InvalidTarget;
                return;
            }
            PpOp op = (PpOp)req.IntParam;
            int before = sk.CurrentPp;
            int after = op == PpOp.Set ? req.Amount : before + req.Amount;
            if (after < 0) after = 0;
            if (after > sk.MaxPp) after = sk.MaxPp;
            sk.CurrentPp = after;
            rec.SettledAmount = after;
            rec.ActualDelta = after - before;
        }

        private static void CommitSwitchUnit(BattleState state, ActionRequest req, ActionRecord rec)
        {
            if (req.TargetSide < 0 || req.TargetSide >= Side.Count)
            {
                rec.Outcome = ActionOutcome.InvalidTarget;
                return;
            }

            TeamState team = state.Teams[req.TargetSide];
            UnitState nextUnit = req.TargetUnit;
            if (team == null || nextUnit == null || nextUnit.CurrentHp <= 0)
            {
                rec.Outcome = ActionOutcome.InvalidTarget;
                return;
            }

            int nextIdx = team.Units.IndexOf(nextUnit);
            if (nextIdx < 0)
            {
                rec.Outcome = ActionOutcome.InvalidTarget;
                return;
            }

            // 规范 Phase 2.1：离场清空旧宠全部临时状态（能力等级、异常状态、护盾、护罩与离场销毁叠加层）
            UnitState oldUnit = team.ActiveUnit;
            if (oldUnit != null && oldUnit != nextUnit)
            {
                CleanupUnitOnLeave(state, oldUnit, Side.Other(req.TargetSide));
            }

            team.ActiveIndex = nextIdx;
            if (req.SwitchReason == SwitchReason.Manual || req.SwitchReason == SwitchReason.ForcedMidTurn)
            {
                state.ActionCancelledThisTurn[req.TargetSide] = true;
            }

            state.PendingEnterUnits.Add(nextUnit);
            rec.ResultObject = nextUnit;
            rec.ActualDelta = 1;
        }

        private static void ClearUnitTransientState(UnitState u)
        {
            for (int i = 0; i < u.Stages.Length; i++) u.Stages[i] = 0;
            u.Statuses.Clear();
            u.Shield = 0;
            u.Barrier = 0;
        }

        private static void CleanupUnitOnLeave(BattleState state, UnitState leavingUnit, int opponentSide)
        {
            if (state == null || leavingUnit == null) return;
            ClearUnitTransientState(leavingUnit);
            OverlayEngine.OnUnitLeave(state, leavingUnit);
            MarkEngine.OnUnitLeave(state, leavingUnit);
            StatusRules.OnOpponentSwitchedOut(state, opponentSide);
        }

        private static void CleanupUnitOnDeath(BattleState state, UnitState victim)
        {
            if (state == null || victim == null) return;
            MarkEngine.OnUnitDeath(state, victim);
            ClearUnitTransientState(victim);
            OverlayEngine.OnUnitLeave(state, victim);
        }

        private static bool IsInFieldSelfRevive(ActionRequest req)
        {
            return req != null && (req.IntParam == 2 || string.Equals(req.Tag, "self_revive", StringComparison.Ordinal));
        }

        private static bool CanReviveTarget(BattleState state, UnitState u, ActionRequest req = null)
        {
            if (state == null || u == null || u.CurrentHp > 0) return false;
            if (u.Side < 0 || u.Side >= Side.Count) return false;
            if (!state.Teams[u.Side].Units.Contains(u)) return false;
            if (IsInFieldSelfRevive(req))
            {
                return u == state.ActiveUnit(u.Side) && state.OnDeathUnitInstanceId > 0 && u.InstanceId == state.OnDeathUnitInstanceId;
            }
            if (state.BattleEnded) return false;
            return u != state.ActiveUnit(u.Side);
        }

        private static void CommitReviveUnit(BattleState state, ActionRequest req, ActionRecord rec, ExecContext ctx)
        {
            UnitState u = req.TargetUnit;
            if (!CanReviveTarget(state, u, req))
            {
                rec.Outcome = ActionOutcome.InvalidTarget;
                return;
            }

            int maxHp = RuleEngine.ProjectInt(state, u, ProjField.UnitMaxHp, StatKind.MaxHp, u.MaxHp, ctx);
            if (maxHp < 1) maxHp = 1;
            u.CurrentHp = req.Amount > 0 ? (req.Amount > maxHp ? maxHp : req.Amount) : maxHp;

            if (IsInFieldSelfRevive(req))
            {
                // 在场自救复活：恢复至指定 HP，保留原 PP 与场上状态（不调用 ClearUnitTransientState）
                rec.ActualDelta = u.CurrentHp;
                rec.ResultObject = u;
                return;
            }

            if (req.IntParam == 0)
            {
                for (int i = 0; i < u.Skills.Count; i++)
                    u.Skills[i].CurrentPp = u.Skills[i].MaxPp;
            }

            ClearUnitTransientState(u);
            rec.ActualDelta = u.CurrentHp;
            rec.ResultObject = u;
        }

        private static void ActivateMarkRules(BattleState state, MarkEntry mark, MarkDef def, ExecContext ctx)
        {
            if (def == null || def.Rules == null || def.Rules.Count == 0) return;
            int hostSide = mark.Scope == OverlayScope.Field ? (ctx != null ? ctx.SelfSide : Side.Self) : mark.OwnerSide;
            UnitState hostUnit = mark.Scope == OverlayScope.Unit
                ? RuleEngine.FindUnitById(state, mark.OwnerUnitInstanceId)
                : state.ActiveUnit(hostSide);
            UnitState oppUnit = state.ActiveUnit(Side.Other(hostSide));
            ExecContext mCtx = ctx != null
                ? ctx.ChildScope(hostSide, hostUnit, oppUnit, null, null, null)
                : new ExecContext(hostSide, hostUnit, oppUnit);

            for (int i = 0; i < def.Rules.Count; i++)
            {
                IrRule rule = def.Rules[i];
                if (rule == null) continue;
                if (rule.Condition != null && !RuleEngine.ToBool(RuleEngine.Eval(state, rule.Condition, mCtx)))
                    continue;
                string prevPrefix = mCtx.CurrentSourcePrefix;
                int prevSlot = mCtx.MountSlotCounter;
                mCtx.CurrentSourcePrefix = MarkEngine.BuildSourcePrefix(mark) + ":" + (string.IsNullOrEmpty(rule.RuleId) ? i.ToString() : rule.RuleId);
                mCtx.MountSlotCounter = 0;
                try { RuleEngine.ExecuteBlock(state, rule.Body, mCtx); }
                finally
                {
                    mCtx.CurrentSourcePrefix = prevPrefix;
                    mCtx.MountSlotCounter = prevSlot;
                }
            }
        }

        private static bool CanChangeMarkTarget(BattleState state, ActionRequest req, out MarkDef def, out OverlayScope scope)
        {
            def = null;
            scope = OverlayScope.Unit;
            if (state == null || req == null || string.IsNullOrEmpty(req.Tag)) return false;
            def = state.Rules != null ? state.Rules.GetMarkDef(req.Tag) : null;
            scope = def != null ? def.Scope : OverlayScope.Unit;
            if (scope == OverlayScope.Field) return true;
            if (scope == OverlayScope.Side) return req.TargetSide >= 0 && req.TargetSide < Side.Count;
            return req.TargetUnit != null && req.TargetUnit.CurrentHp > 0;
        }

        private static void CommitChangeMark(BattleState state, ActionRequest req, ActionRecord rec, ExecContext ctx)
        {
            MarkDef def;
            OverlayScope scope;
            if (!CanChangeMarkTarget(state, req, out def, out scope))
            {
                rec.Outcome = ActionOutcome.InvalidTarget;
                return;
            }

            string key = req.Tag;
            int ownerSide = scope == OverlayScope.Field ? -1 : req.TargetSide;
            int ownerUnitId = scope == OverlayScope.Unit && req.TargetUnit != null ? req.TargetUnit.InstanceId : -1;

            MarkOp op = (MarkOp)req.IntParam;
            int maxStacks = def != null ? def.MaxStacks : 0;
            int maxTurns = def != null ? def.MaxTurns : 0;
            int maxCharges = def != null ? def.MaxCharges : 0;
            MarkEntry m = MarkEngine.Find(state, key, scope, ownerSide, ownerUnitId);
            bool existed = m != null;

            if (op == MarkOp.Clear)
            {
                if (!existed)
                {
                    rec.ActualDelta = 0;
                    rec.SettledAmount = 0;
                    return;
                }
                int before = m.Stacks;
                MarkEngine.Remove(state, m);
                rec.ActualDelta = -before;
                rec.SettledAmount = 0;
                return;
            }

            bool isTurnOp = op == MarkOp.AddTurns || op == MarkOp.RefreshTurns;
            bool isChargeOp = op == MarkOp.AddCharges || op == MarkOp.SetCharges || op == MarkOp.RefreshCharges;
            int beforeVal = existed
                ? (isTurnOp ? (m.RemainingTurns < 0 ? 0 : m.RemainingTurns)
                    : (isChargeOp ? (m.RemainingCharges < 0 ? 0 : m.RemainingCharges) : m.Stacks))
                : 0;

            if (!existed)
            {
                if (req.Amount <= 0)
                {
                    rec.ActualDelta = 0;
                    rec.SettledAmount = 0;
                    return;
                }
                m = new MarkEntry
                {
                    Key = key,
                    Scope = scope,
                    OwnerSide = ownerSide,
                    OwnerUnitInstanceId = ownerUnitId,
                    Stacks = (isTurnOp || isChargeOp) ? 1 : 0,
                    MaxStacks = maxStacks,
                    RemainingTurns = isTurnOp ? 0 : -1,
                    MaxTurns = maxTurns,
                    RemainingCharges = isChargeOp ? 0 : (maxCharges > 0 ? maxCharges : -1),
                    MaxCharges = maxCharges,
                    RemoveOnLeave = def != null ? def.RemoveOnLeave : true,
                    ClearOnDeath = def != null ? def.ClearOnDeath : false
                };
                state.Marks.Add(m);
            }

            if (op == MarkOp.AddStacks || op == MarkOp.SetStacks)
            {
                int next = op == MarkOp.AddStacks ? m.Stacks + req.Amount : req.Amount;
                if (next < 0) next = 0;
                if (m.MaxStacks > 0 && next > m.MaxStacks) next = m.MaxStacks;
                m.Stacks = next;
                rec.ActualDelta = next - beforeVal;
                rec.SettledAmount = next;
            }
            else if (isTurnOp)
            {
                if (m.RemainingTurns < 0 && req.Amount <= 0)
                {
                    rec.ActualDelta = 0;
                    rec.SettledAmount = -1;
                    rec.ResultObject = m;
                    return;
                }
                int curT = m.RemainingTurns < 0 ? 0 : m.RemainingTurns;
                int nextT = op == MarkOp.AddTurns ? curT + req.Amount : (req.Amount > curT ? req.Amount : curT);
                if (nextT < 0) nextT = 0;
                if (m.MaxTurns > 0 && nextT > m.MaxTurns) nextT = m.MaxTurns;
                m.RemainingTurns = nextT;
                rec.ActualDelta = nextT - beforeVal;
                rec.SettledAmount = nextT;
            }
            else
            {
                // 第三可选生命周期维度「次数」（-1 表示不限次；>0 按需递减，归零移除并连带卸载衍生叠加层）
                if (op == MarkOp.AddCharges && m.RemainingCharges < 0 && req.Amount <= 0)
                {
                    rec.ActualDelta = 0;
                    rec.SettledAmount = -1;
                    rec.ResultObject = m;
                    return;
                }
                if (op == MarkOp.SetCharges && req.Amount < 0)
                {
                    m.RemainingCharges = -1;
                    rec.ActualDelta = 0;
                    rec.SettledAmount = -1;
                    rec.ResultObject = m;
                    return;
                }
                int curC = m.RemainingCharges < 0 ? 0 : m.RemainingCharges;
                int nextC = op == MarkOp.AddCharges
                    ? curC + req.Amount
                    : (op == MarkOp.SetCharges ? req.Amount : (req.Amount > curC ? req.Amount : curC));
                if (nextC < 0) nextC = 0;
                if (m.MaxCharges > 0 && nextC > m.MaxCharges) nextC = m.MaxCharges;
                m.RemainingCharges = nextC;
                rec.ActualDelta = nextC - beforeVal;
                rec.SettledAmount = nextC;
            }

            bool aliveAfter = m.Stacks > 0 && m.RemainingTurns != 0 && m.RemainingCharges != 0;
            if (!aliveAfter)
            {
                MarkEngine.Remove(state, m);
            }
            else if (!existed)
            {
                ActivateMarkRules(state, m, def, ctx);
            }
            rec.ResultObject = aliveAfter ? m : null;
        }

        private static void CommitChangeOverlay(BattleState state, ActionRequest req, ActionRecord rec)
        {
            OverlayOp op = (OverlayOp)req.IntParam;
            if (op == OverlayOp.Mount)
            {
                if (req.OverlayToMount == null)
                {
                    rec.Outcome = ActionOutcome.InvalidTarget;
                    return;
                }
                if (req.OverlayToMount.CasterSide < 0 && req.SourceSide >= 0 && req.SourceSide < Side.Count)
                    req.OverlayToMount.CasterSide = req.SourceSide;
                OverlayEngine.Mount(state, req.OverlayToMount);
                rec.ResultObject = req.OverlayToMount;
                rec.ActualDelta = 1;
            }
            else if (op == OverlayOp.ModifyLifetime)
            {
                OverlayLifetimeMode mode = (OverlayLifetimeMode)req.IntParam2;
                rec.ActualDelta = OverlayEngine.ModifyLifetimeByTag(state, req.TargetSide, req.TargetUnit, req.Tag, mode, req.Amount);
            }
            else
            {
                rec.ActualDelta = OverlayEngine.StripByTagNonStatus(state, req.TargetSide, req.TargetUnit, req.Tag);
            }
        }

        private static void CommitTriggerRule(BattleState state, ActionRequest req, ActionRecord rec, ExecContext ctx)
        {
            IrRule rule = req.RuleToTrigger;
            if (rule == null)
            {
                rec.Outcome = ActionOutcome.InvalidTarget;
                return;
            }

            // 绑定 Unit.InstanceId 防止镜像对局误伤
            int ownerId = req.SourceUnit != null ? req.SourceUnit.InstanceId : 0;
            string ruleKey = string.IsNullOrEmpty(rule.RuleId) ? null : (ownerId + ":" + rule.RuleId);

            bool allowReentry = rule.AllowReentry && (state.Policy == null || state.Policy.Reentry != Core.ReentryPolicy.StrictRuleNoReentry);
            if (!allowReentry && ruleKey != null && ctx.ActiveRuleIds.Contains(ruleKey))
            {
                rec.Outcome = ActionOutcome.InvalidTarget;
                return;
            }
            if (rule.Condition != null && !RuleEngine.ToBool(RuleEngine.Eval(state, rule.Condition, ctx)))
            {
                rec.Outcome = ActionOutcome.InvalidTarget;
                return;
            }

            bool added = ruleKey != null && ctx.ActiveRuleIds.Add(ruleKey);
            string prevSrcPrefix = ctx.CurrentSourcePrefix;
            int prevMountSlot = ctx.MountSlotCounter;
            string ns = rule.Source == RuleSource.Soul ? "soul:" : (rule.Source == RuleSource.System ? "sys:" : (rule.Source == RuleSource.Mark ? "mark:" : "skill:"));
            ctx.CurrentSourcePrefix = ns + (string.IsNullOrEmpty(rule.RuleId) ? "anon" : rule.RuleId);
            ctx.MountSlotCounter = 0;
            try
            {
                RuleEngine.ExecuteBlock(state, rule.Body, ctx);
                rec.ActualDelta = 1;
            }
            finally
            {
                ctx.CurrentSourcePrefix = prevSrcPrefix;
                ctx.MountSlotCounter = prevMountSlot;
                if (added) ctx.ActiveRuleIds.Remove(ruleKey);
            }

            // 严禁在 Step 6 伤害缓冲期间提前 Flush 登场效果
            if (ctx.Depth <= 1 && (state.Session == null || !state.Session.IsBufferingDamage))
            {
                FlushPendingEnter(state, ctx);
            }
        }

    }
}
