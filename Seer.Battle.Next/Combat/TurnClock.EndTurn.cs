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
        public static void Phase6And7_EndTurn(BattleState state)
        {
            if (state == null) return;
            try
            {
                ResolveEndTurn(state);
            }
            finally
            {
                state.SetSelectedSkill(Side.Self, null);
                state.SetSelectedSkill(Side.Opp, null);
            }
        }

        private static void ResolveEndTurn(BattleState state)
        {
            if (IsBattleEnded(state)) return;

            // 轨道一：交互结算轨道（受死亡熔断控制，任一方阵亡立即停机）
            RunEndTurnInteractionTrack(state);

            if (IsBattleEnded(state)) return;

            // 轨道二：客观时间轨道（永不被死亡熔断跳过：存活单位回合数 -1、归零移除、PendingNextTurn 翻正）
            int p72First = DecideSpeedOrder(state);
            int p72Second = Side.Other(p72First);
            var expiredStatusFirst = DecrementStatusTurns(state, p72First);
            var expiredStatusSecond = DecrementStatusTurns(state, p72Second);
            var expiredUnused = OverlayEngine.TickTurnEnd(state);
            MarkEngine.TickTurnEnd(state);

            // 若在场存在阵亡单位，交互轨道已停机：不再派发 OnExpired 与异常到期衍生回调
            if (IsInteractionStopped(state)) return;

            for (int i = 0; i < expiredUnused.Count; i++)
            {
                var ov = expiredUnused[i];
                UnitState ownerUnit = ov.Scope == OverlayScope.Unit
                    ? RuleEngine.FindUnitById(state, ov.OwnerUnitInstanceId)
                    : state.ActiveUnit(ov.OwnerSide);
                // Unit 级原宿主已阵亡或查无此人时直接跳过，绝不误派给替补精灵
                if (ownerUnit == null || ownerUnit.CurrentHp <= 0) continue;

                var ovCtx = new ExecContext(ov.OwnerSide, ownerUnit, state.ActiveUnit(Side.Other(ov.OwnerSide)));
                ovCtx.CurrentArgs = ov.SnapshotArgs;
                ovCtx.CurrentSourcePrefix = (!string.IsNullOrEmpty(ov.SourceKey) ? ov.SourceKey : ("ov:" + ov.MountSeq)) + ">exp";
                ovCtx.MountSlotCounter = 0;
                if (ov.SnapshotVars != null)
                {
                    foreach (var kv in ov.SnapshotVars) ovCtx.Locals[kv.Key] = kv.Value;
                }
                ovCtx.Locals["hookOutcome"] = (int)ActionOutcome.Expired;
                string ovKey = ov.OwnerUnitInstanceId + ":" + (string.IsNullOrEmpty(ov.SourceRuleId) ? ("ov:" + ov.MountSeq) : ov.SourceRuleId);
                bool added = ovCtx.ActiveRuleIds.Add(ovKey);
                try
                {
                    RuleEngine.ExecuteBlock(state, ov.OnExpired, ovCtx);
                }
                finally
                {
                    if (added) ovCtx.ActiveRuleIds.Remove(ovKey);
                }
                ActionPipeline.FlushPendingEnter(state, ovCtx);
                if (IsInteractionStopped(state)) return;
            }

            FireExpiredStatuses(state, expiredStatusFirst);
            if (IsInteractionStopped(state)) return;
            FireExpiredStatuses(state, expiredStatusSecond);
            IsBattleEnded(state);
        }

        private static void RunEndTurnInteractionTrack(BattleState state)
        {
            if (IsInteractionStopped(state)) return;

            FlushExtraActions(state, true);
            if (IsInteractionStopped(state)) return;

            // Phase 6.1：OnActionEnd（实时速度定序）
            int p61First = DecideSpeedOrder(state);
            int p61Second = Side.Other(p61First);
            DispatchSideTiming(state, p61First, RuleTiming.OnActionEnd);
            if (IsInteractionStopped(state)) return;
            DispatchSideTiming(state, p61Second, RuleTiming.OnActionEnd);
            if (IsInteractionStopped(state)) return;

            // Phase 6.2：异常 DoT 兜底延续结算（实时速度定序）
            int p62First = DecideSpeedOrder(state);
            int p62Second = Side.Other(p62First);
            RunFallbackDot(state, p62First);
            if (IsInteractionStopped(state)) return;
            RunFallbackDot(state, p62Second);
            if (IsInteractionStopped(state)) return;

            // Phase 7.1：OnTurnEnd（实时速度定序：同侧先静态魂印，再动态叠加层；最后回扫当回合末新挂载的未执行 OnTurnEnd 叠加层）
            var executedTurnEndOverlays = new HashSet<Overlay>();
            int p71First = DecideSpeedOrder(state);
            int p71Second = Side.Other(p71First);
            DispatchSideTiming(state, p71First, RuleTiming.OnTurnEnd);
            if (IsInteractionStopped(state)) return;
            DispatchOverlayTurnEnd(state, p71First, executedTurnEndOverlays);
            if (IsInteractionStopped(state)) return;
            DispatchSideTiming(state, p71Second, RuleTiming.OnTurnEnd);
            if (IsInteractionStopped(state)) return;
            DispatchOverlayTurnEnd(state, p71Second, executedTurnEndOverlays);
            if (IsInteractionStopped(state)) return;

            // KB-06：回扫后手侧回合末触发（如先手侧 endure 挂载的 turns=1 onTurnEnd 层），防 TickTurnEnd 直接销毁
            int maxRescan = state.Policy != null ? state.Policy.MaxTurnEndRescanPasses : 4;
            int rescanGuard = 0;
            bool converged = false;
            while (rescanGuard < maxRescan && !IsInteractionStopped(state))
            {
                rescanGuard++;
                int ran = 0;
                ran += DispatchOverlayTurnEnd(state, p71First, executedTurnEndOverlays);
                if (IsInteractionStopped(state)) return;
                ran += DispatchOverlayTurnEnd(state, p71Second, executedTurnEndOverlays);
                if (ran == 0)
                {
                    converged = true;
                    break;
                }
            }
            if (!converged && rescanGuard >= maxRescan && !IsInteractionStopped(state))
            {
                state.RecordCausalDiagnostic(
                    "MaxTurnEndRescanPasses",
                    string.Format("Turn={0} Passes={1}/{2}", state.Turn, rescanGuard, maxRescan));
            }
            IsBattleEnded(state);
        }

        private static int DispatchOverlayTurnEnd(BattleState state, int side, HashSet<Overlay> executed)
        {
            if (IsInteractionStopped(state)) return 0;
            UnitState activeUnit = state.ActiveUnit(side);
            if (activeUnit == null || activeUnit.CurrentHp <= 0) return 0;

            var snapshot = new List<Overlay>();
            for (int i = 0; i < state.Overlays.Count; i++)
            {
                Overlay ov = state.Overlays[i];
                if (ov == null || ov.OnTurnEnd == null || ov.OnTurnEnd.Count == 0) continue;
                if (executed != null && executed.Contains(ov)) continue;
                if (ov.PendingNextTurn) continue;
                if (RuleEngine.IsOverlaySuppressed(state, ov, SuppressFlags.Hooks, null)) continue;
                if (ov.Scope == OverlayScope.Field)
                {
                    int fieldSide = ov.CasterSide >= 0 ? ov.CasterSide : ov.OwnerSide;
                    if (fieldSide != side) continue;
                }
                else
                {
                    if (ov.OwnerSide != side) continue;
                    if (ov.Scope == OverlayScope.Unit)
                    {
                        UnitState ovOwner = RuleEngine.FindUnitById(state, ov.OwnerUnitInstanceId);
                        if (!state.IsUnitOnField(ovOwner)) continue;
                    }
                    else if (!ov.AppliesToUnit(activeUnit))
                    {
                        continue;
                    }
                }
                snapshot.Add(ov);
            }

            int executedCount = 0;
            for (int i = 0; i < snapshot.Count; i++)
            {
                if (IsInteractionStopped(state)) return executedCount;
                Overlay ov = snapshot[i];
                if (!state.Overlays.Contains(ov)) continue;
                if (executed != null && !executed.Add(ov)) continue;
                if (RuleEngine.IsOverlaySuppressed(state, ov, SuppressFlags.Hooks, null)) continue;

                UnitState ownerUnit = ov.Scope == OverlayScope.Unit
                    ? RuleEngine.FindUnitById(state, ov.OwnerUnitInstanceId)
                    : state.ActiveUnit(side);
                if (ownerUnit == null || ownerUnit.CurrentHp <= 0) continue;
                if (ov.Scope == OverlayScope.Unit && !state.IsUnitOnField(ownerUnit)) continue;

                var ovCtx = new ExecContext(side, ownerUnit, state.ActiveUnit(Side.Other(side)));
                ovCtx.CurrentArgs = ov.SnapshotArgs;
                ovCtx.CurrentSourcePrefix = (!string.IsNullOrEmpty(ov.SourceKey) ? ov.SourceKey : ("ov:" + ov.MountSeq)) + ">te";
                ovCtx.MountSlotCounter = 0;
                if (ov.SnapshotVars != null)
                {
                    foreach (var kv in ov.SnapshotVars) ovCtx.Locals[kv.Key] = kv.Value;
                }

                string ovKey = ov.OwnerUnitInstanceId + ":" + (string.IsNullOrEmpty(ov.SourceRuleId) ? ("ov:" + ov.MountSeq) : ov.SourceRuleId) + ":te";
                bool added = ovCtx.ActiveRuleIds.Add(ovKey);
                try
                {
                    RuleEngine.ExecuteBlock(state, ov.OnTurnEnd, ovCtx);
                }
                finally
                {
                    if (added) ovCtx.ActiveRuleIds.Remove(ovKey);
                }
                executedCount++;
                ActionPipeline.FlushPendingEnter(state, ovCtx);
                if (IsInteractionStopped(state)) return executedCount;
            }
            return executedCount;
        }

        private struct ExpiredStatusEntry
        {
            public UnitState Unit;
            public int StatusId;
        }

        private static void RunFallbackDot(BattleState state, int side)
        {
            if (state.SideDotSettledThisTurn[side]) return;
            var units = new List<UnitState>(4);
            state.GetFieldUnits(side, units);
            if (units.Count == 0) return;
            state.SideDotSettledThisTurn[side] = true;
            for (int i = 0; i < units.Count; i++)
            {
                UnitState u = units[i];
                if (u == null || u.CurrentHp <= 0 || !state.IsUnitOnField(u)) continue;
                var ctx = new ExecContext(side, u, state.ActiveUnit(Side.Other(side)));
                StatusRules.AccumulateEndOfActionDot(state, u, ctx);
                ActionPipeline.FlushPendingEnter(state, ctx);
                if (IsInteractionStopped(state)) return;
            }
        }

        private static List<ExpiredStatusEntry> DecrementStatusTurns(BattleState state, int side)
        {
            var expired = new List<ExpiredStatusEntry>();
            UnitState active = state.ActiveUnit(side);
            if (active != null) DecrementUnitStatusTurns(state, active, expired);

            var fieldUnits = new List<UnitState>(4);
            state.GetFieldUnits(side, fieldUnits);
            for (int i = 0; i < fieldUnits.Count; i++)
            {
                if (fieldUnits[i] != active) DecrementUnitStatusTurns(state, fieldUnits[i], expired);
            }
            return expired;
        }

        private static void DecrementUnitStatusTurns(BattleState state, UnitState u, List<ExpiredStatusEntry> expired)
        {
            if (u == null || u.Statuses.Count == 0) return;
            for (int i = u.Statuses.Count - 1; i >= 0; i--)
            {
                u.Statuses[i].RemainingTurns--;
                if (u.Statuses[i].RemainingTurns <= 0)
                {
                    int sid = u.Statuses[i].StatusId;
                    u.Statuses.RemoveAt(i);
                    OverlayEngine.StripByTag(state, u.Side, u, "status:" + sid);
                    expired.Add(new ExpiredStatusEntry { Unit = u, StatusId = sid });
                }
            }
        }

        private static void FireExpiredStatuses(BattleState state, List<ExpiredStatusEntry> expired)
        {
            if (expired == null || expired.Count == 0) return;
            for (int i = 0; i < expired.Count; i++)
            {
                UnitState u = expired[i].Unit;
                if (u == null || u.CurrentHp <= 0 || !state.IsUnitOnField(u)) continue;
                var ctx = new ExecContext(u.Side, u, state.ActiveUnit(Side.Other(u.Side)));
                StatusRules.OnStatusExpired(state, u, expired[i].StatusId, ctx);
                ActionPipeline.FlushPendingEnter(state, ctx);
                if (IsInteractionStopped(state)) return;
            }
        }
    }
}
