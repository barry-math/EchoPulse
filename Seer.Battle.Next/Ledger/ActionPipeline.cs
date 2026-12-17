using System;
using System.Collections.Generic;
using Seer.Battle.Next.Buffs;
using Seer.Battle.Next.Combat;
using Seer.Battle.Next.Domain;
using Seer.Battle.Next.Events;
using Seer.Battle.Next.Rules;

namespace Seer.Battle.Next.Ledger
{
    public sealed class ActionRequest
    {
        public ActionKind Kind;
        public PriorityLayer ActionLayer = PriorityLayer.L1_Normal;
        public int ChancePct = 100;

        public int SourceSide;
        public UnitState SourceUnit;
        public int TargetSide;
        public UnitState TargetUnit;

        public SkillState Skill;
        public bool IsExtraAction;
        public bool IsCrit;
        public int Amount;
        public int ElementId;
        public int IntParam;
        public int IntParam2;
        public HealSource HealSource;
        public string Tag;

        public SwitchReason SwitchReason;
        public Overlay OverlayToMount;
        public IrRule RuleToTrigger;
    }

    public static partial class ActionPipeline
    {
        public static bool CanExecute(BattleState state, ActionRequest req, ExecContext ctx)
        {
            ActionRecord rec = Execute(state, req, ctx, true);
            return rec.Success;
        }

        public static ActionRecord Execute(BattleState state, ActionRequest req, ExecContext ctx, bool dryRun)
        {
            var rec = new ActionRecord
            {
                Turn = state != null ? state.Turn : 0,
                Kind = req != null ? req.Kind : ActionKind.ChangeHp,
                Outcome = ActionOutcome.InvalidTarget
            };
            if (state == null || req == null) return rec;

            rec.SourceSide = req.SourceSide;
            rec.SourceUnit = req.SourceUnit;
            rec.TargetSide = req.TargetSide;
            rec.TargetUnit = req.TargetUnit;
            rec.Skill = req.Skill;
            rec.Tag = req.Tag;
            if (req.Kind == ActionKind.ChangeHp && req.HealSource == HealSource.None)
            {
                HpChangeKind hpKind = (HpChangeKind)req.IntParam;
                if (hpKind == HpChangeKind.ItemHeal)
                {
                    req.HealSource = HealSource.Item;
                }
                else if (hpKind == HpChangeKind.Heal && ctx != null && !string.IsNullOrEmpty(ctx.CurrentSourcePrefix))
                {
                    if (ctx.CurrentSourcePrefix.StartsWith("soul:", StringComparison.Ordinal))
                        req.HealSource = HealSource.Soul;
                    else if (ctx.CurrentSourcePrefix.StartsWith("skill:", StringComparison.Ordinal))
                        req.HealSource = HealSource.Skill;
                }
            }
            rec.IntParam = req.IntParam;
            rec.HealSource = req.HealSource;
            rec.SwitchReason = req.SwitchReason;
            rec.ResultObject = req.Kind == ActionKind.ChangeStatus ? (object)req.Amount : null;
            rec.Outcome = ActionOutcome.Succeeded;

            if (req.RuleToTrigger != null)
            {
                rec.RuleSource = req.RuleToTrigger.Source;
                rec.RuleTiming = req.RuleToTrigger.Timing;
            }

            if (ctx == null)
            {
                ctx = new ExecContext(req.SourceSide, req.SourceUnit, state.ActiveUnit(Side.Other(req.SourceSide)));
            }

            int maxDepth = state.Policy != null ? state.Policy.MaxCausalDepth : 16;
            if (ctx.Depth >= maxDepth)
            {
                state.RecordCausalDiagnostic(
                    "MaxCausalDepth",
                    string.Format("Depth={0}/{1} Action={2} Chain=[{3}]", ctx.Depth, maxDepth, req.Kind, ctx.FormatCausalChain()));
                rec.Outcome = ActionOutcome.InvalidTarget;
                return rec;
            }

            // 规范 Phase 1.2：UI 技能按钮置灰只看 PP > 0 与存活，绝不因控场/封属/闪避在 Dry-Run 锁按钮
            if (dryRun && req.Kind == ActionKind.UseSkill)
            {
                rec.Outcome = ValidateTarget(state, req, true) ? ActionOutcome.Succeeded : ActionOutcome.InvalidTarget;
                return rec;
            }

            // 规范 Step 6 伤害缓存：先做存活与概率判定，再归入四通道（红伤/固伤/百分比/白字真伤）留到 Step 7 唯一一次走管线
            if (!dryRun && req.Kind == ActionKind.ChangeHp &&
                state.Session != null && state.Session.IsBufferingDamage &&
                req.TargetUnit == state.Session.Defender &&
                (HpChangeKind)req.IntParam != HpChangeKind.Heal && (HpChangeKind)req.IntParam != HpChangeKind.ItemHeal)
            {
                if (req.TargetUnit == null || req.TargetUnit.CurrentHp <= 0)
                {
                    rec.Outcome = ActionOutcome.InvalidTarget;
                    state.History.Add(rec);
                    return rec;
                }
                if (req.ChancePct < 100 && state.Rng != null && !state.Rng.RollPercent(req.ChancePct))
                {
                    rec.Outcome = ActionOutcome.RollFailed;
                    state.History.Add(rec);
                    return rec;
                }
                BufferDamageToSession(state, req, rec, ctx);
                return rec;
            }

            // 先校验目标合法性，避免无效目标提前白耗 RNG 或 Before Hook 次数
            // 注：已选定的 UseSkill 在执行期（!dryRun）不再因中途被降成 0 PP 而跳过出招；仅选招/dryRun 校验 PP > 0，特例由规则（如 #39）显式挂载 Before(UseSkill) 拦截
            if (!ValidateTarget(state, req, dryRun))
            {
                rec.Outcome = ActionOutcome.InvalidTarget;
                if (!dryRun) state.History.Add(rec);
                return rec;
            }

            if (!dryRun && req.ChancePct < 100 && state.Rng != null && !state.Rng.RollPercent(req.ChancePct))
            {
                rec.Outcome = ActionOutcome.RollFailed;
                state.History.Add(rec);
                return rec;
            }

            // 统一伤害批次入口：所有非回复类 ChangeHp 均视为单通道伤害批次，与 Step 7 四通道共享同一套裁决、扣血、免死与唯一死亡出口
            if (!dryRun && req.Kind == ActionKind.ChangeHp &&
                (HpChangeKind)req.IntParam != HpChangeKind.Heal &&
                (HpChangeKind)req.IntParam != HpChangeKind.ItemHeal)
            {
                var singleBatch = new List<DamageBatchChannel>(1)
                {
                    new DamageBatchChannel { Req = req, Rec = rec }
                };
                SettleDamageBatch(state, req.TargetUnit, singleBatch, ctx, null, null);
                return rec;
            }

            // 1. Before 阶段（对 UseSkill 严格只对应规范 Step 1 行动权/控场检查）
            if (RunGeneralBeforeHooks(state, req, rec, ctx, dryRun))
            {
                return rec;
            }

            if (dryRun)
            {
                rec.Outcome = ActionOutcome.Succeeded;
                return rec;
            }

            // 2. 落地执行与记账
            int seqBeforeCommit = state.NextOverlaySeq;
            CommitAction(state, req, rec, ctx);
            state.History.Add(rec);

            // 3. After 阶段（带叠加层存活检查 + 压制重检 + 同招挂载保护 + 因果栈防重入）
            if (rec.Success)
            {
                RunAfterHooks(state, req, rec, ctx, seqBeforeCommit);
            }

            return rec;
        }

        private static void DispatchUnitDeath(BattleState state, UnitState victim, ActionRequest req, ActionRecord rec, ExecContext ctx)
        {
            UnitState killer = req.SourceUnit;
            UnitState oppOfVictim = (killer != null && killer.Side != victim.Side) ? killer : state.ActiveUnit(Side.Other(victim.Side));
            ExecContext deathCtx = ctx.ChildScope(victim.Side, victim, oppOfVictim, req.Skill, rec, null, currentPhase: "OnDeath");

            if (victim.IsCompanion)
            {
                DispatchTimingRules(state, victim, null, RuleTiming.OnDeath, deathCtx);
                CleanupUnitOnDeath(state, victim);

                if (victim.OwnerUnitInstanceId > 0)
                {
                    UnitState owner = RuleEngine.FindUnitById(state, victim.OwnerUnitInstanceId);
                    if (owner != null && owner.CurrentHp > 0)
                    {
                        ExecContext ownerCtx = ctx.ChildScope(owner.Side, owner, oppOfVictim, req.Skill, rec, null, currentPhase: "OnCompanionDeath");
                        DispatchTimingRules(state, owner, null, RuleTiming.OnCompanionDeath, ownerCtx);
                    }
                }
                return;
            }

            if (!state.HasAliveUnit(Side.Self) || !state.HasAliveUnit(Side.Opp))
                state.BattleEnded = true;

            int prevOnDeathId = state.OnDeathUnitInstanceId;
            state.OnDeathUnitInstanceId = victim.InstanceId;
            try
            {
                DispatchTimingRules(state, victim, null, RuleTiming.OnDeath, deathCtx);
            }
            finally
            {
                state.OnDeathUnitInstanceId = prevOnDeathId;
            }

            // KB-03：若在场单位在 OnDeath 期间通过显式在场自救复活（ReviveUnit IntParam=2 或 Tag="self_revive"）恢复存活，
            // 跳过阵亡印记清理与 OnKill，并按最新存活态重新计算 BattleEnded
            if (victim.CurrentHp > 0)
            {
                state.BattleEnded = !state.HasAliveUnit(Side.Self) || !state.HasAliveUnit(Side.Opp);
                return;
            }

            if (killer != null && killer.Side != victim.Side && killer.CurrentHp > 0)
            {
                ExecContext killCtx = ctx.ChildScope(killer.Side, killer, victim, req.Skill, rec, null, currentPhase: "OnKill");
                DispatchTimingRules(state, killer, req.Skill, RuleTiming.OnKill, killCtx);
            }

            CleanupUnitOnDeath(state, victim);
            state.BattleEnded = !state.HasAliveUnit(Side.Self) || !state.HasAliveUnit(Side.Opp);
        }

        public static void FlushPendingEnter(BattleState state, ExecContext ctx)
        {
            if (state == null || state.PendingEnterUnits.Count == 0) return;
            while (state.PendingEnterUnits.Count > 0)
            {
                UnitState entered = state.PendingEnterUnits[0];
                state.PendingEnterUnits.RemoveAt(0);
                if (entered == null || entered.CurrentHp <= 0 || state.ActiveUnit(entered.Side) != entered) continue;
                var fieldUnits = new List<UnitState>(4);
                state.GetFieldUnits(entered.Side, fieldUnits);
                for (int i = 0; i < fieldUnits.Count; i++)
                {
                    UnitState fu = fieldUnits[i];
                    if (fu == null || fu.CurrentHp <= 0 || !state.IsUnitOnField(fu)) continue;
                    ExecContext enterCtx = ctx != null
                        ? ctx.ChildScope(fu.Side, fu, state.ActiveUnit(Side.Other(fu.Side)), null, null, null)
                        : new ExecContext(fu.Side, fu, state.ActiveUnit(Side.Other(fu.Side)));
                    DispatchTimingRules(state, fu, null, RuleTiming.OnSwitchIn, enterCtx);
                }
            }
        }

        private static bool ValidateTarget(BattleState state, ActionRequest req, bool checkSkillPp = true)
        {
            if (req.Kind == ActionKind.SwitchUnit)
            {
                if (req.TargetSide < 0 || req.TargetSide >= Side.Count) return false;
                if (req.TargetUnit == null || req.TargetUnit.CurrentHp <= 0) return false;
                if (req.SwitchReason == SwitchReason.BattleStart) return true;
                return req.TargetUnit != state.ActiveUnit(req.TargetSide);
            }
            if (req.Kind == ActionKind.UseSkill)
            {
                return req.SourceUnit != null && req.SourceUnit.CurrentHp > 0 &&
                       req.Skill != null && (!checkSkillPp || req.IsExtraAction || req.Skill.CurrentPp > 0);
            }
            if (req.Kind == ActionKind.ReviveUnit)
            {
                return CanReviveTarget(state, req.TargetUnit, req);
            }
            if (req.Kind == ActionKind.ChangeMark)
            {
                MarkDef _unusedDef;
                OverlayScope _unusedScope;
                return CanChangeMarkTarget(state, req, out _unusedDef, out _unusedScope);
            }
            if (req.Kind == ActionKind.ChangeOverlay && (OverlayOp)req.IntParam == OverlayOp.Mount)
            {
                return req.OverlayToMount != null && (req.TargetSide >= 0 || req.OverlayToMount.Scope == OverlayScope.Field);
            }
            if (req.Kind == ActionKind.SpawnCompanion)
            {
                return req.TargetSide >= 0 && req.TargetSide < Side.Count &&
                       !string.IsNullOrEmpty(req.Tag) && req.Amount > 0;
            }
            if (req.Kind == ActionKind.SwapWithCompanion)
            {
                return req.TargetSide >= 0 && req.TargetSide < Side.Count &&
                       req.TargetUnit != null && req.TargetUnit.CurrentHp > 0 && req.TargetUnit.IsCompanion &&
                       state.ActiveUnit(req.TargetSide) != null &&
                       state.Teams[req.TargetSide].Companions.Contains(req.TargetUnit);
            }
            if (req.Kind == ActionKind.QueueExtraAction)
            {
                UnitState actor = req.TargetUnit ?? req.SourceUnit;
                return actor != null && req.Skill != null;
            }
            return true;
        }

        private static void CommitAction(BattleState state, ActionRequest req, ActionRecord rec, ExecContext ctx)
        {
            switch (req.Kind)
            {
                case ActionKind.ChangeHp: CommitChangeHp(state, req, rec, ctx); return;
                case ActionKind.ChangeShield: CommitChangeShield(state, req, rec); return;
                case ActionKind.ChangeStage: CommitChangeStage(req, rec); return;
                case ActionKind.ChangeStatus: CommitChangeStatus(state, req, rec, ctx); return;
                case ActionKind.ChangePp: CommitChangePp(req, rec); return;
                case ActionKind.UseSkill: CommitUseSkill(state, req, rec, ctx); return;
                case ActionKind.SwitchUnit: CommitSwitchUnit(state, req, rec); return;
                case ActionKind.ChangeOverlay: CommitChangeOverlay(state, req, rec); return;
                case ActionKind.TriggerRule: CommitTriggerRule(state, req, rec, ctx); return;
                case ActionKind.ReviveUnit: CommitReviveUnit(state, req, rec, ctx); return;
                case ActionKind.ChangeMark: CommitChangeMark(state, req, rec, ctx); return;
                case ActionKind.SpawnCompanion: CommitSpawnCompanion(state, req, rec, ctx); return;
                case ActionKind.SwapWithCompanion: CommitSwapWithCompanion(state, req, rec); return;
                case ActionKind.QueueExtraAction: CommitQueueExtraAction(state, req, rec); return;
            }
        }

    }
}
