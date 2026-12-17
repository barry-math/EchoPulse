using System;
using System.Collections.Generic;
using Seer.Battle.Next.Core;
using Seer.Battle.Next.Domain;

namespace Seer.Battle.Next.Buffs
{
    public static class OverlayEngine
    {
        public static Overlay Mount(BattleState state, Overlay overlay)
        {
            if (state == null || overlay == null) return null;
            if (overlay.MergePolicy == OverlayMergePolicy.Refresh && !string.IsNullOrEmpty(overlay.SourceKey))
            {
                for (int i = state.Overlays.Count - 1; i >= 0; i--)
                {
                    Overlay existing = state.Overlays[i];
                    if (existing != null &&
                        string.Equals(existing.SourceKey, overlay.SourceKey, StringComparison.Ordinal) &&
                        SameScopeOwner(existing, overlay))
                    {
                        state.Overlays.RemoveAt(i);
                    }
                }
            }
            if (overlay.Kind == OverlayKind.ActionHook)
                overlay.HookSlot = ResolveHookSlot(overlay);
            overlay.MountSeq = ++state.NextOverlaySeq;
            if (string.IsNullOrEmpty(overlay.SourceRuleId))
                overlay.SourceRuleId = "ov:" + overlay.MountSeq;
            state.Overlays.Add(overlay);
            return overlay;
        }

        /// <summary>
        /// 统一阶段槽位解析入口（同时覆盖 DSL/IrJsonLoader、TurnClock 原生异常层与单测手写层）。
        /// 显式非 Auto 槽位原样保留；Auto(0) 按旧阶段标签向后兼容映射，同时完整保留 Tags 供驱散/忽略使用。
        /// </summary>
        public static HookSlot ResolveHookSlot(Overlay ov)
        {
            if (ov == null || ov.Kind != OverlayKind.ActionHook) return HookSlot.General;
            if (ov.HookSlot != HookSlot.Auto) return ov.HookSlot;
            if (ov.HookPhase == HookPhase.Before)
            {
                if (ov.HookAction == ActionKind.UseSkill)
                {
                    if (ov.HasTag("invalidate_skill")) return HookSlot.SkillInvalidation;
                    if (ov.HasTag("suppress_hit_effects")) return HookSlot.HitEffectSuppression;
                    if (ov.HasTag("dodge")) return HookSlot.Dodge;
                    if (ov.HasTag("attack_immune")) return HookSlot.AttackImmunity;
                    if (ov.HasTag("before_being_hit")) return HookSlot.BeforeBeingHit;
                }
                else if (ov.HookAction == ActionKind.ChangeHp)
                {
                    if (ov.HasTag("endure")) return HookSlot.LethalGuard;
                }
            }
            return HookSlot.General;
        }

        private static bool SameScopeOwner(Overlay a, Overlay b)
        {
            if (a.Scope != b.Scope) return false;
            if (a.Scope == OverlayScope.Field) return true;
            if (a.Scope == OverlayScope.Side) return a.OwnerSide == b.OwnerSide;
            return a.OwnerUnitInstanceId == b.OwnerUnitInstanceId;
        }

        public static int StripByTag(BattleState state, int targetSide, UnitState targetUnit, string requiredTag)
        {
            if (state == null || string.IsNullOrEmpty(requiredTag)) return 0;
            int removed = 0;
            for (int i = state.Overlays.Count - 1; i >= 0; i--)
            {
                Overlay ov = state.Overlays[i];
                if (!ov.HasTag(requiredTag)) continue;
                bool match = targetUnit != null ? ov.AppliesToUnit(targetUnit) : ov.AppliesToSide(targetSide);
                if (match)
                {
                    state.Overlays.RemoveAt(i);
                    removed++;
                }
            }
            return removed;
        }

        public static bool IsStatusProxyOverlay(Overlay ov)
        {
            if (ov == null) return false;
            if (ov.BoundStatusId >= 0) return true;
            if (ov.Tags == null) return false;
            for (int i = 0; i < ov.Tags.Count; i++)
            {
                if (ov.Tags[i] != null && ov.Tags[i].StartsWith("status:", StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static int ResolveBoundStatusId(Overlay ov)
        {
            if (ov == null) return -1;
            if (ov.BoundStatusId >= 0) return ov.BoundStatusId;
            if (ov.Tags == null) return -1;
            for (int i = 0; i < ov.Tags.Count; i++)
            {
                string tag = ov.Tags[i];
                if (tag != null && tag.StartsWith("status:", StringComparison.Ordinal))
                {
                    int sid;
                    if (int.TryParse(tag.Substring(7), out sid)) return sid;
                }
            }
            return -1;
        }

        private static UnitState FindOwnerUnitForReconcile(BattleState state, Overlay ov)
        {
            if (state == null || ov == null) return null;
            if (ov.Scope != OverlayScope.Unit) return state.ActiveUnit(ov.OwnerSide);
            for (int side = 0; side < Side.Count; side++)
            {
                var team = state.Teams[side];
                if (team == null) continue;
                for (int i = 0; i < team.Units.Count; i++)
                {
                    if (team.Units[i].InstanceId == ov.OwnerUnitInstanceId) return team.Units[i];
                }
                for (int i = 0; i < team.Companions.Count; i++)
                {
                    if (team.Companions[i].InstanceId == ov.OwnerUnitInstanceId) return team.Companions[i];
                }
            }
            return null;
        }

        /// <summary>
        /// V1.1.0 Stage 4：以 UnitState.Statuses 为唯一权威源，清理失去宿主或异常条目已消失的孤立异常代理 Overlay。
        /// </summary>
        public static int ReconcileStatusProxies(BattleState state)
        {
            if (state == null) return 0;
            int removed = 0;
            for (int i = state.Overlays.Count - 1; i >= 0; i--)
            {
                Overlay ov = state.Overlays[i];
                if (!IsStatusProxyOverlay(ov)) continue;
                int sid = ResolveBoundStatusId(ov);
                UnitState owner = FindOwnerUnitForReconcile(state, ov);
                bool aliveEntry = false;
                if (owner != null && sid >= 0)
                {
                    for (int s = 0; s < owner.Statuses.Count; s++)
                    {
                        if (owner.Statuses[s].StatusId == sid && owner.Statuses[s].RemainingTurns > 0)
                        {
                            aliveEntry = true;
                            break;
                        }
                    }
                }
                if (!aliveEntry)
                {
                    state.Overlays.RemoveAt(i);
                    removed++;
                }
            }
            return removed;
        }

        public static int StripByTagNonStatus(BattleState state, int targetSide, UnitState targetUnit, string requiredTag)
        {
            if (state == null || string.IsNullOrEmpty(requiredTag)) return 0;
            if (requiredTag.StartsWith("status:", StringComparison.Ordinal)) return 0;
            int removed = 0;
            for (int i = state.Overlays.Count - 1; i >= 0; i--)
            {
                Overlay ov = state.Overlays[i];
                if (IsStatusProxyOverlay(ov)) continue;
                if (!ov.HasTag(requiredTag)) continue;
                bool match = targetUnit != null ? ov.AppliesToUnit(targetUnit) : ov.AppliesToSide(targetSide);
                if (match)
                {
                    state.Overlays.RemoveAt(i);
                    removed++;
                }
            }
            return removed;
        }

        public static int ModifyLifetimeByTag(
            BattleState state,
            int targetSide,
            UnitState targetUnit,
            string requiredTag,
            OverlayLifetimeMode mode,
            int amount)
        {
            if (state == null || string.IsNullOrEmpty(requiredTag)) return 0;
            if (requiredTag.StartsWith("status:", StringComparison.Ordinal)) return 0;
            int changed = 0;
            for (int i = state.Overlays.Count - 1; i >= 0; i--)
            {
                Overlay ov = state.Overlays[i];
                if (IsStatusProxyOverlay(ov)) continue;
                if (!ov.HasTag(requiredTag)) continue;
                bool match = targetUnit != null ? ov.AppliesToUnit(targetUnit) : ov.AppliesToSide(targetSide);
                if (!match) continue;

                if (mode == OverlayLifetimeMode.SetTurns || mode == OverlayLifetimeMode.DeltaTurns)
                {
                    if (!ov.RemainingTurns.HasValue) continue;
                    int next = mode == OverlayLifetimeMode.SetTurns ? amount : (ov.RemainingTurns.Value + amount);
                    if (next < 1) next = 1;
                    if (ov.RemainingTurns.Value != next)
                    {
                        ov.RemainingTurns = next;
                        changed++;
                    }
                }
                else
                {
                    if (!ov.RemainingCharges.HasValue) continue;
                    int next = mode == OverlayLifetimeMode.SetCharges ? amount : (ov.RemainingCharges.Value + amount);
                    if (next <= 0)
                    {
                        state.Overlays.RemoveAt(i);
                        changed++;
                    }
                    else if (ov.RemainingCharges.Value != next)
                    {
                        ov.RemainingCharges = next;
                        changed++;
                    }
                }
            }
            return changed;
        }

        public static void OnActionEnd(BattleState state, int actorSide = -1)
        {
            if (state == null) return;
            for (int i = state.Overlays.Count - 1; i >= 0; i--)
            {
                Overlay ov = state.Overlays[i];
                if (ov.RemoveOnActionEnd && (actorSide < 0 || ov.CasterSide < 0 || ov.CasterSide == actorSide))
                    state.Overlays.RemoveAt(i);
            }
        }

        public static void OnUnitLeave(BattleState state, UnitState leavingUnit)
        {
            if (state == null || leavingUnit == null) return;
            for (int i = state.Overlays.Count - 1; i >= 0; i--)
            {
                Overlay ov = state.Overlays[i];
                if (ov.Scope == OverlayScope.Unit &&
                    ov.OwnerUnitInstanceId == leavingUnit.InstanceId &&
                    ov.RemoveOnLeave)
                {
                    state.Overlays.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// 规范 Phase 7.2：当回合生效的叠加层剩余回合 -1（到期收集未触发回调）；
        /// 标有 PendingNextTurn 的“下N回合”叠加层翻正为下回合生效，不减回合数。
        /// </summary>
        public static List<Overlay> TickTurnEnd(BattleState state)
        {
            var expiredUnused = new List<Overlay>();
            if (state == null) return expiredUnused;

            for (int i = state.Overlays.Count - 1; i >= 0; i--)
            {
                Overlay ov = state.Overlays[i];
                // V1.1.0 Stage 4：异常状态代理 Overlay 生命周期完全绑定至 StatusEntry，不再独立倒计时
                if (IsStatusProxyOverlay(ov)) continue;
                if (ov.PendingNextTurn)
                {
                    ov.PendingNextTurn = false;
                    continue;
                }
                if (!ov.RemainingTurns.HasValue) continue;
                ov.RemainingTurns = ov.RemainingTurns.Value - 1;
                if (ov.RemainingTurns.Value <= 0)
                {
                    state.Overlays.RemoveAt(i);
                    if (!ov.EverTriggered && ov.OnExpired != null && ov.OnExpired.Count > 0)
                    {
                        expiredUnused.Add(ov);
                    }
                }
            }
            ReconcileStatusProxies(state);
            return expiredUnused;
        }

        public static bool ConsumeCharge(BattleState state, Overlay ov)
        {
            if (state == null || ov == null) return false;
            ov.EverTriggered = true;
            if (!ov.RemainingCharges.HasValue) return false;
            ov.RemainingCharges = ov.RemainingCharges.Value - 1;
            if (ov.RemainingCharges.Value <= 0)
            {
                state.Overlays.Remove(ov);
                return true;
            }
            return false;
        }

        /// <summary>
        /// V1.1.0 Stage 3：在裁决提交点显式消费参与投影求值的 Overlay 次数。
        /// </summary>
        public static void ConsumeProjectionCharges(BattleState state, IReadOnlyList<Overlay> matched)
        {
            if (state == null || matched == null || matched.Count == 0) return;
            for (int i = 0; i < matched.Count; i++)
            {
                Overlay ov = matched[i];
                if (ov == null || !state.Overlays.Contains(ov)) continue;
                ConsumeCharge(state, ov);
            }
        }

        public static void SortByPriority(BattleState state, List<Overlay> list)
        {
            if (state == null || list == null || list.Count <= 1) return;
            int firstSide = state.FirstSide;
            SameLayerOrderPolicy sameOrder = state.Policy != null ? state.Policy.SameLayerOrder : SameLayerOrderPolicy.FirstMoverThenMountSeq;

            list.Sort((a, b) =>
            {
                int layerCmp = ((int)b.Layer).CompareTo((int)a.Layer);
                if (layerCmp != 0) return layerCmp;
                if (sameOrder == SameLayerOrderPolicy.FirstMoverThenMountSeq)
                {
                    int aFirst = a.OwnerSide == firstSide ? 0 : 1;
                    int bFirst = b.OwnerSide == firstSide ? 0 : 1;
                    int sideCmp = aFirst.CompareTo(bFirst);
                    if (sideCmp != 0) return sideCmp;
                }
                return a.MountSeq.CompareTo(b.MountSeq);
            });
        }

        /// <summary>
        /// 纯只读数值投影求值器（Query 语义，不消费 RemainingCharges，不修改任何 Overlay 状态）：
        /// - 严格区分 HookRole（secondaryUnit 非空时，AsSource 只匹配 primary/攻方，AsTarget 只匹配 secondary/守方），杜绝攻守串台；
        /// - 遵守 Policy.SameLayerOrder 与 Policy.ProjectionOrder；
        /// - 若传入 matchedOut，则记录实际参与计算的投影层，供裁决提交点显式调用 ConsumeProjectionCharges。
        /// </summary>
        public static int EvaluateProjectedInt(
            BattleState state,
            UnitState primaryUnit,
            ProjField field,
            StatKind stat,
            int baseValue,
            Func<Overlay, bool> condEval,
            Func<Overlay, int> valueEval,
            UnitState secondaryUnit = null,
            List<Overlay> matchedOut = null)
        {
            if (state == null || state.Overlays.Count == 0 || valueEval == null) return baseValue;

            var snapshot = new List<Overlay>(state.Overlays.Count);
            for (int i = 0; i < state.Overlays.Count; i++) snapshot.Add(state.Overlays[i]);

            var matched = new List<Overlay>();
            for (int i = 0; i < snapshot.Count; i++)
            {
                Overlay ov = snapshot[i];
                if (!state.Overlays.Contains(ov)) continue;
                if (ov.IsEvaluating) continue;
                if (ov.PendingNextTurn) continue;
                if (ov.Kind != OverlayKind.Projection) continue;
                if (ov.ProjField != field) continue;
                if ((field == ProjField.UnitStat || field == ProjField.UnitStage) && ov.ProjStat != stat) continue;

                if (secondaryUnit != null)
                {
                    bool hit;
                    if (ov.Scope == OverlayScope.Field) hit = true;
                    else if (ov.HookRole == HookMatchRole.AsSource) hit = primaryUnit != null && ov.AppliesToUnit(primaryUnit);
                    else if (ov.HookRole == HookMatchRole.AsTarget) hit = ov.AppliesToUnit(secondaryUnit);
                    else hit = (primaryUnit != null && ov.AppliesToUnit(primaryUnit)) || ov.AppliesToUnit(secondaryUnit);
                    if (!hit) continue;
                }
                else if (primaryUnit != null && !ov.AppliesToUnit(primaryUnit))
                {
                    continue;
                }

                if (condEval != null && !EvalCondGuarded(ov, condEval)) continue;
                matched.Add(ov);
            }

            if (matched.Count == 0) return baseValue;

            int firstSide = state.FirstSide;
            SameLayerOrderPolicy sameOrder = state.Policy != null ? state.Policy.SameLayerOrder : SameLayerOrderPolicy.FirstMoverThenMountSeq;
            // 低层先算、高层后覆写；同层按 Policy 顺序
            matched.Sort((a, b) =>
            {
                int layerCmp = ((int)a.Layer).CompareTo((int)b.Layer);
                if (layerCmp != 0) return layerCmp;
                if (sameOrder == SameLayerOrderPolicy.FirstMoverThenMountSeq)
                {
                    int aFirst = a.OwnerSide == firstSide ? 0 : 1;
                    int bFirst = b.OwnerSide == firstSide ? 0 : 1;
                    int sideCmp = aFirst.CompareTo(bFirst);
                    if (sideCmp != 0) return sideCmp;
                }
                return a.MountSeq.CompareTo(b.MountSeq);
            });

            ProjectionOrderPolicy order = state.Policy != null ? state.Policy.ProjectionOrder : ProjectionOrderPolicy.BaseMulAddOverrideClamp;
            int result;
            if (order == ProjectionOrderPolicy.MountOrderSequential)
            {
                int v = baseValue;
                for (int i = 0; i < matched.Count; i++)
                {
                    v = ApplySingleOp(v, matched[i].ProjOp, EvalValueGuarded(matched[i], valueEval));
                }
                result = v;
            }
            else
            {
                int current = baseValue;
                int idx = 0;
                while (idx < matched.Count)
                {
                    PriorityLayer curLayer = matched[idx].Layer;
                    int mulPct = 100;
                    int addSum = 0;
                    bool hasOverride = false;
                    int overrideVal = 0;
                    bool hasMin = false;
                    int minVal = int.MinValue;
                    bool hasMax = false;
                    int maxVal = int.MaxValue;

                    while (idx < matched.Count && matched[idx].Layer == curLayer)
                    {
                        Overlay ov = matched[idx];
                        int arg = EvalValueGuarded(ov, valueEval);
                        switch (ov.ProjOp)
                        {
                            case ProjectionOp.MulPct: mulPct = (int)((long)mulPct * arg / 100L); break;
                            case ProjectionOp.Add: addSum += arg; break;
                            case ProjectionOp.Override: hasOverride = true; overrideVal = arg; break;
                            case ProjectionOp.ClampMin: hasMin = true; if (arg > minVal) minVal = arg; break;
                            case ProjectionOp.ClampMax: hasMax = true; if (arg < maxVal) maxVal = arg; break;
                        }
                        idx++;
                    }

                    if (order == ProjectionOrderPolicy.BaseMulAddOverrideClamp)
                        current = (int)((long)current * mulPct / 100L) + addSum;
                    else
                        current = (int)((long)(current + addSum) * mulPct / 100L);

                    if (hasOverride) current = overrideVal;
                    if (hasMin && current < minVal) current = minVal;
                    if (hasMax && current > maxVal) current = maxVal;
                }
                result = current;
            }

            if (matchedOut != null)
            {
                for (int i = 0; i < matched.Count; i++)
                {
                    matchedOut.Add(matched[i]);
                }
            }

            return result;
        }

        private static bool EvalCondGuarded(Overlay ov, Func<Overlay, bool> condEval)
        {
            ov.IsEvaluating = true;
            try { return condEval(ov); }
            finally { ov.IsEvaluating = false; }
        }

        private static int EvalValueGuarded(Overlay ov, Func<Overlay, int> valueEval)
        {
            ov.IsEvaluating = true;
            try { return valueEval(ov); }
            finally { ov.IsEvaluating = false; }
        }

        private static int ApplySingleOp(int current, ProjectionOp op, int arg)
        {
            switch (op)
            {
                case ProjectionOp.MulPct: return (int)((long)current * arg / 100L);
                case ProjectionOp.Add: return current + arg;
                case ProjectionOp.Override: return arg;
                case ProjectionOp.ClampMin: return current < arg ? arg : current;
                case ProjectionOp.ClampMax: return current > arg ? arg : current;
                default: return current;
            }
        }
    }
}
