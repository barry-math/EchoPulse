using System;
using System.Collections.Generic;
using Seer.Battle.Next.Buffs;
using Seer.Battle.Next.Combat;
using Seer.Battle.Next.Domain;
using Seer.Battle.Next.Events;
using Seer.Battle.Next.Rules;

namespace Seer.Battle.Next.Ledger
{
    /// <summary>ActionPipeline 钩子与规则派发子模块：显式 HookSlot 拦截/改写、After 回调与定时规则调度。</summary>
    public static partial class ActionPipeline
    {
        private struct DeferredHookCall
        {
            public string OvKey;
            public List<IrStmt> Effects;
            public ExecContext Ctx;
            public ActionOutcome Outcome;
        }

        private static void RunPreDamageDefenderHooks(
            BattleState state,
            ActionRequest req,
            ActionRecord rec,
            ExecContext ctx)
        {
            var hooks = CollectHooks(state, req, HookPhase.Before, HookSlot.BeforeBeingHit);
            for (int i = 0; i < hooks.Count; i++)
            {
                Overlay ov = hooks[i];
                if (!state.Overlays.Contains(ov)) continue;
                if (RuleEngine.IsOverlaySuppressed(state, ov, SuppressFlags.Hooks, ctx)) continue;
                if (ov.HookRole != HookMatchRole.AsTarget || ov.CancelAction) continue;
                string ovKey = BuildOverlayReentryKey(ov);
                if (ctx.ActiveRuleIds.Contains(ovKey)) continue;

                ExecContext ovCtx = BuildOverlayContext(state, ov, req, rec, ctx);
                if (ov.ActiveCond != null && !RuleEngine.ToBool(RuleEngine.Eval(state, ov.ActiveCond, ovCtx)))
                    continue;

                OverlayEngine.ConsumeCharge(state, ov);
                FireCallbackGuarded(state, ovKey, ov.OnSuccess, ovCtx, ActionOutcome.Succeeded);
            }
        }

        private static bool RunGeneralBeforeHooks(
            BattleState state,
            ActionRequest req,
            ActionRecord rec,
            ExecContext ctx,
            bool dryRun)
        {
            var beforeHooks = CollectHooks(state, req, HookPhase.Before, HookSlot.General);
            for (int i = 0; i < beforeHooks.Count; i++)
            {
                Overlay ov = beforeHooks[i];
                if (!state.Overlays.Contains(ov)) continue;
                if (RuleEngine.IsOverlaySuppressed(state, ov, SuppressFlags.Hooks, ctx)) continue;

                string ovKey = BuildOverlayReentryKey(ov);
                bool alreadyActive = !dryRun && ctx.ActiveRuleIds.Contains(ovKey);
                if (alreadyActive && !ov.CancelAction) continue;

                ExecContext ovCtx = BuildOverlayContext(state, ov, req, rec, ctx);
                if (ov.ActiveCond != null && !RuleEngine.ToBool(RuleEngine.Eval(state, ov.ActiveCond, ovCtx)))
                    continue;

                if (ov.CancelAction)
                {
                    if (req.ActionLayer > ov.Layer || (req.SourceUnit != null && RuleEngine.IsIgnoredByAttacker(state, req.SourceUnit, ov, ctx)))
                    {
                        if (!dryRun && !alreadyActive)
                        {
                            OverlayEngine.ConsumeCharge(state, ov);
                            FireCallbackGuarded(state, ovKey, ov.OnFail, ovCtx, ActionOutcome.Pierced);
                        }
                        continue;
                    }

                    int hookChance = ov.ChanceExpr != null ? RuleEngine.ToInt(RuleEngine.Eval(state, ov.ChanceExpr, ovCtx)) : 100;
                    if (dryRun)
                    {
                        if (hookChance >= 100)
                        {
                            rec.Outcome = ActionOutcome.Pierced;
                            return true;
                        }
                        continue;
                    }

                    bool blocked = state.Rng == null || state.Rng.RollPercent(hookChance);
                    if (!alreadyActive) OverlayEngine.ConsumeCharge(state, ov);
                    if (blocked)
                    {
                        rec.Outcome = ActionOutcome.Pierced;
                        state.History.Add(rec);
                        if (!alreadyActive)
                            FireCallbackGuarded(state, ovKey, ov.OnSuccess, ovCtx, ActionOutcome.Succeeded);
                        return true;
                    }
                    else
                    {
                        if (!alreadyActive)
                            FireCallbackGuarded(state, ovKey, ov.OnFail, ovCtx, ActionOutcome.RollFailed);
                        continue;
                    }
                }
                else if (ov.RewriteAmountExpr != null && !dryRun)
                {
                    if (req.SourceUnit != null && RuleEngine.IsIgnoredByAttacker(state, req.SourceUnit, ov, ctx))
                    {
                        OverlayEngine.ConsumeCharge(state, ov);
                        FireCallbackGuarded(state, ovKey, ov.OnFail, ovCtx, ActionOutcome.Pierced);
                        continue;
                    }
                    ovCtx.Locals["amount"] = req.Amount;
                    req.Amount = RuleEngine.ToInt(RuleEngine.Eval(state, ov.RewriteAmountExpr, ovCtx));
                    OverlayEngine.ConsumeCharge(state, ov);
                }
                else if (!dryRun && ov.OnSuccess != null && ov.OnSuccess.Count > 0)
                {
                    OverlayEngine.ConsumeCharge(state, ov);
                    FireCallbackGuarded(state, ovKey, ov.OnSuccess, ovCtx, ActionOutcome.Succeeded);
                }
            }
            return false;
        }

        private static void RunAfterHooks(
            BattleState state,
            ActionRequest req,
            ActionRecord rec,
            ExecContext ctx,
            int seqBeforeCommit)
        {
            var afterHooks = CollectHooks(state, req, HookPhase.After, HookSlot.General);
            for (int i = 0; i < afterHooks.Count; i++)
            {
                Overlay ov = afterHooks[i];
                if (!state.Overlays.Contains(ov)) continue;
                if (RuleEngine.IsOverlaySuppressed(state, ov, SuppressFlags.Hooks, ctx)) continue;
                if (req.Kind == ActionKind.UseSkill && ov.MountSeq > seqBeforeCommit &&
                    (OverlayEngine.IsStatusProxyOverlay(ov) || ov.HookRole == HookMatchRole.AsTarget))
                    continue;
                string ovKey = BuildOverlayReentryKey(ov);
                if (ctx.ActiveRuleIds.Contains(ovKey)) continue;

                ExecContext ovCtx = BuildOverlayContext(state, ov, req, rec, ctx);
                if (ov.ActiveCond != null && !RuleEngine.ToBool(RuleEngine.Eval(state, ov.ActiveCond, ovCtx)))
                    continue;

                OverlayEngine.ConsumeCharge(state, ov);
                FireCallbackGuarded(state, ovKey, ov.OnSuccess, ovCtx, ActionOutcome.Succeeded);
            }
        }

        private static bool RunSlotBeforeHooks(
            BattleState state,
            ActionRequest req,
            ActionRecord rec,
            ExecContext ctx,
            HookSlot slot,
            PriorityLayer effectiveLayer,
            UnitState clampUnitToOne = null,
            List<DeferredHookCall> deferredCallbacks = null)
        {
            var hooks = CollectHooks(state, req, HookPhase.Before, slot);
            for (int i = 0; i < hooks.Count; i++)
            {
                Overlay ov = hooks[i];
                if (!state.Overlays.Contains(ov)) continue;
                if (RuleEngine.IsOverlaySuppressed(state, ov, SuppressFlags.Hooks, ctx)) continue;
                string ovKey = BuildOverlayReentryKey(ov);
                bool alreadyActive = ctx.ActiveRuleIds.Contains(ovKey);

                ExecContext ovCtx = BuildOverlayContext(state, ov, req, rec, ctx);
                if (ov.ActiveCond != null && !RuleEngine.ToBool(RuleEngine.Eval(state, ov.ActiveCond, ovCtx)))
                    continue;
                if (!ov.CancelAction) continue;

                if (effectiveLayer > ov.Layer || (req.SourceUnit != null && RuleEngine.IsIgnoredByAttacker(state, req.SourceUnit, ov, ctx)))
                {
                    if (!alreadyActive)
                    {
                        OverlayEngine.ConsumeCharge(state, ov);
                        if (deferredCallbacks != null)
                            deferredCallbacks.Add(new DeferredHookCall { OvKey = ovKey, Effects = ov.OnFail, Ctx = ovCtx, Outcome = ActionOutcome.Pierced });
                        else
                            FireCallbackGuarded(state, ovKey, ov.OnFail, ovCtx, ActionOutcome.Pierced);
                    }
                    continue;
                }

                int hookChance = ov.ChanceExpr != null ? RuleEngine.ToInt(RuleEngine.Eval(state, ov.ChanceExpr, ovCtx)) : 100;
                bool blocked = state.Rng == null || state.Rng.RollPercent(hookChance);
                if (!alreadyActive) OverlayEngine.ConsumeCharge(state, ov);
                if (blocked)
                {
                    if (clampUnitToOne != null && clampUnitToOne.CurrentHp > 1) clampUnitToOne.CurrentHp = 1;
                    if (!alreadyActive)
                    {
                        if (deferredCallbacks != null)
                            deferredCallbacks.Add(new DeferredHookCall { OvKey = ovKey, Effects = ov.OnSuccess, Ctx = ovCtx, Outcome = ActionOutcome.Succeeded });
                        else
                            FireCallbackGuarded(state, ovKey, ov.OnSuccess, ovCtx, ActionOutcome.Succeeded);
                    }
                    return true;
                }
                else
                {
                    if (!alreadyActive)
                    {
                        if (deferredCallbacks != null)
                            deferredCallbacks.Add(new DeferredHookCall { OvKey = ovKey, Effects = ov.OnFail, Ctx = ovCtx, Outcome = ActionOutcome.RollFailed });
                        else
                            FireCallbackGuarded(state, ovKey, ov.OnFail, ovCtx, ActionOutcome.RollFailed);
                    }
                }
            }
            return false;
        }

        private struct ScheduledRule
        {
            public IrRule Rule;
            public int SourceRank;
            public int Seq;
            public int[] Args;
        }

        public static void DispatchTimingRules(
            BattleState state,
            UnitState owner,
            SkillState skill,
            RuleTiming timing,
            ExecContext ctx,
            bool skipSkillRules = false,
            bool includeSoulRules = true)
        {
            if (state == null || state.Rules == null || owner == null) return;
            if (RuleEngine.IsUnitSuppressed(state, owner, SuppressFlags.TimingRules, ctx)) return;

            bool soulFirst = state.Policy == null || state.Policy.IsSoulFirstAtTiming((int)timing);
            int soulRank = soulFirst ? 0 : 1;
            int skillRank = soulFirst ? 1 : 0;

            var scheduled = new List<ScheduledRule>();
            int seq = 0;

            // 魂印严格隔离双键空间：优先查 SoulIconRules[SoulIconId]，无则查 SoulRules[SoulId]，绝不跨键串台
            List<IrRule> soulRules = null;
            if (includeSoulRules)
            {
                if (owner.SoulIconId > 0) soulRules = state.Rules.GetSoulIconRules(owner.SoulIconId);
                if (soulRules == null && owner.SoulId > 0) soulRules = state.Rules.GetSoulRules(owner.SoulId);
            }
            if (soulRules != null)
            {
                for (int i = 0; i < soulRules.Count; i++)
                {
                    if (soulRules[i].Timing == timing)
                        scheduled.Add(new ScheduledRule { Rule = soulRules[i], SourceRank = soulRank, Seq = seq++, Args = owner.SoulArgs });
                }
            }

            if (skill != null && !skipSkillRules)
            {
                // 1) 技能挂载的官方侧效果列表（按 effectId 索引并携带切片后的 Args）
                if (skill.Effects != null && skill.Effects.Count > 0)
                {
                    for (int e = 0; e < skill.Effects.Count; e++)
                    {
                        SkillEffectBinding b = skill.Effects[e];
                        if (b == null || b.EffectId <= 0) continue;
                        List<IrRule> effRules = state.Rules.GetEffectRules(b.EffectId);
                        if (effRules == null) continue;
                        for (int i = 0; i < effRules.Count; i++)
                        {
                            if (effRules[i].Timing == timing)
                                scheduled.Add(new ScheduledRule { Rule = effRules[i], SourceRank = skillRank, Seq = seq++, Args = b.Args });
                        }
                    }
                }

                // 2) 直接按 skill.Id 注册的规则（测试或特例技能）
                List<IrRule> directRules = state.Rules.GetSkillRules(skill.Id);
                if (directRules != null)
                {
                    for (int i = 0; i < directRules.Count; i++)
                    {
                        if (directRules[i].Timing == timing)
                            scheduled.Add(new ScheduledRule { Rule = directRules[i], SourceRank = skillRank, Seq = seq++, Args = null });
                    }
                }
            }

            if (scheduled.Count == 0) return;

            // 确定性排序：先按规则显式 Order（默认 0），再按 Policy 决定的同阶段魂印/技能先后，最后按声明顺序
            if (scheduled.Count > 1)
            {
                scheduled.Sort((a, b) =>
                {
                    int ordCmp = a.Rule.Order.CompareTo(b.Rule.Order);
                    if (ordCmp != 0) return ordCmp;
                    int srcCmp = a.SourceRank.CompareTo(b.SourceRank);
                    if (srcCmp != 0) return srcCmp;
                    return a.Seq.CompareTo(b.Seq);
                });
            }

            for (int i = 0; i < scheduled.Count; i++)
            {
                ExecContext ruleCtx = ctx != null
                    ? ctx.ChildScope(owner.Side, owner, state.ActiveUnit(Side.Other(owner.Side)), skill, ctx.LastRecord, null, scheduled[i].Args)
                    : new ExecContext(owner.Side, owner, state.ActiveUnit(Side.Other(owner.Side))) { CurrentSkill = skill, CurrentArgs = scheduled[i].Args };

                Execute(state, new ActionRequest
                {
                    Kind = ActionKind.TriggerRule,
                    SourceSide = owner.Side,
                    SourceUnit = owner,
                    TargetSide = owner.Side,
                    TargetUnit = owner,
                    Skill = skill,
                    RuleToTrigger = scheduled[i].Rule
                }, ruleCtx, false);
            }
        }

        private static List<Overlay> CollectHooks(BattleState state, ActionRequest req, HookPhase phase, HookSlot slot)
        {
            var list = new List<Overlay>();
            for (int i = 0; i < state.Overlays.Count; i++)
            {
                Overlay ov = state.Overlays[i];
                if (ov.PendingNextTurn) continue;
                if (ov.Kind != OverlayKind.ActionHook) continue;
                if (RuleEngine.IsOverlaySuppressed(state, ov, SuppressFlags.Hooks, null)) continue;
                if (ov.HookPhase != phase) continue;
                if (ov.HookAction != req.Kind) continue;
                HookSlot ovSlot = ov.HookSlot == HookSlot.Auto ? OverlayEngine.ResolveHookSlot(ov) : ov.HookSlot;
                if (ovSlot != slot) continue;

                bool applies;
                if (ov.Scope == OverlayScope.Field)
                {
                    applies = true;
                }
                else if (ov.HookRole == HookMatchRole.AsSource)
                {
                    applies = (req.SourceUnit != null && ov.AppliesToUnit(req.SourceUnit))
                        || (req.SourceUnit == null && ov.AppliesToSide(req.SourceSide));
                }
                else if (ov.HookRole == HookMatchRole.AsTarget)
                {
                    applies = (req.TargetUnit != null && ov.AppliesToUnit(req.TargetUnit))
                        || (req.TargetUnit == null && ov.AppliesToSide(req.TargetSide));
                }
                else
                {
                    applies = (req.TargetUnit != null && ov.AppliesToUnit(req.TargetUnit))
                        || (req.SourceUnit != null && ov.AppliesToUnit(req.SourceUnit))
                        || (req.TargetUnit == null && ov.AppliesToSide(req.TargetSide))
                        || (req.SourceUnit == null && ov.AppliesToSide(req.SourceSide));
                }

                if (applies) list.Add(ov);
            }
            OverlayEngine.SortByPriority(state, list);
            return list;
        }

        private static string BuildOverlayReentryKey(Overlay ov)
        {
            return ov.OwnerUnitInstanceId + ":" + (string.IsNullOrEmpty(ov.SourceRuleId) ? ("ov:" + ov.MountSeq) : ov.SourceRuleId);
        }

        private static ExecContext BuildOverlayContext(
            BattleState state,
            Overlay ov,
            ActionRequest req,
            ActionRecord rec,
            ExecContext parent)
        {
            UnitState ownerUnit = ov.Scope == OverlayScope.Unit ? RuleEngine.FindUnitById(state, ov.OwnerUnitInstanceId) : null;
            if (ownerUnit == null) ownerUnit = state.ActiveUnit(ov.OwnerSide);
            UnitState otherUnit = state.ActiveUnit(Side.Other(ov.OwnerSide));
            ExecContext child = parent.ChildScope(ov.OwnerSide, ownerUnit, otherUnit, req.Skill, rec, ov.SnapshotVars, ov.SnapshotArgs, req);
            child.CurrentSourcePrefix = (!string.IsNullOrEmpty(ov.SourceKey) ? ov.SourceKey : ("ov:" + ov.MountSeq)) + ">sub";
            child.MountSlotCounter = 0;
            return child;
        }

        private static void FireCallbackGuarded(
            BattleState state,
            string ovKey,
            List<IrStmt> body,
            ExecContext ovCtx,
            ActionOutcome outcome)
        {
            if (body == null || body.Count == 0) return;
            bool added = ovCtx.ActiveRuleIds.Add(ovKey);
            try
            {
                ovCtx.Locals["hookOutcome"] = (int)outcome;
                RuleEngine.ExecuteBlock(state, body, ovCtx);
            }
            finally
            {
                if (added) ovCtx.ActiveRuleIds.Remove(ovKey);
            }
        }
    }
}
