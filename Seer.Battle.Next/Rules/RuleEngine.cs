using System;
using System.Collections;
using System.Collections.Generic;
using Seer.Battle.Next.Buffs;
using Seer.Battle.Next.Core;
using Seer.Battle.Next.Domain;
using Seer.Battle.Next.Events;
using Seer.Battle.Next.Ledger;

namespace Seer.Battle.Next.Rules
{
    public static class RuleEngine
    {
        public static void ExecuteBlock(BattleState state, List<IrStmt> stmts, ExecContext ctx)
        {
            if (state == null || stmts == null || stmts.Count == 0) return;
            if (ctx == null) ctx = new ExecContext(Side.Self, state.ActiveUnit(Side.Self), state.ActiveUnit(Side.Opp));
            for (int i = 0; i < stmts.Count; i++)
            {
                ExecuteStmt(state, stmts[i], ctx);
            }
        }

        public static void ExecuteStmt(BattleState state, IrStmt stmt, ExecContext ctx)
        {
            if (state == null || stmt == null) return;
            if (ctx == null) ctx = new ExecContext(Side.Self, state.ActiveUnit(Side.Self), state.ActiveUnit(Side.Opp));

            switch (stmt.Op)
            {
                case "if":
                    if (ToBool(Eval(state, stmt.Cond, ctx)))
                        ExecuteBlock(state, stmt.ThenBlock, ctx);
                    else
                        ExecuteBlock(state, stmt.ElseBlock, ctx);
                    return;

                case "let":
                    if (!string.IsNullOrEmpty(stmt.VarName))
                        ctx.Locals[stmt.VarName] = Eval(state, stmt.ValueExpr, ctx);
                    return;

                case "forEach":
                {
                    object colObj = Eval(state, stmt.CollectionExpr, ctx);
                    IList list = colObj as IList;
                    if (list == null || list.Count == 0) return;

                    // 先拷贝快照再遍历，彻底杜绝遍历 History / Statuses 期间修改集合导致死循环或漏遍历
                    var snapshot = new List<object>(list.Count);
                    for (int i = 0; i < list.Count; i++) snapshot.Add(list[i]);

                    string iterName = string.IsNullOrEmpty(stmt.IterVar) ? "it" : stmt.IterVar;
                    object prevVal;
                    bool hadPrev = ctx.Locals.TryGetValue(iterName, out prevVal);
                    for (int i = 0; i < snapshot.Count; i++)
                    {
                        ctx.Locals[iterName] = snapshot[i];
                        ExecuteBlock(state, stmt.Body, ctx);
                    }
                    if (hadPrev) ctx.Locals[iterName] = prevVal;
                    else ctx.Locals.Remove(iterName);
                    return;
                }

                case "action":
                {
                    ActionRequest req = BuildRequest(state, stmt, ctx);
                    ActionRecord rec = ActionPipeline.Execute(state, req, ctx, false);
                    ctx.LastRecord = rec;
                    if (!string.IsNullOrEmpty(stmt.SaveAs))
                        ctx.Locals[stmt.SaveAs] = rec;
                    return;
                }
            }
        }

        private static ActionRequest BuildRequest(BattleState state, IrStmt stmt, ExecContext ctx)
        {
            var req = new ActionRequest();
            req.Kind = stmt.ActionKind;
            req.ActionLayer = stmt.ActionLayer;
            req.SwitchReason = stmt.SwitchReason;
            req.SourceSide = ctx.SelfSide;
            req.SourceUnit = ctx.SelfUnit;
            req.Tag = stmt.Tag;
            req.IntParam = stmt.IntParam;
            req.IntParam2 = stmt.IntParam2;
            req.ChancePct = stmt.ChanceExpr != null ? ToInt(Eval(state, stmt.ChanceExpr, ctx)) : 100;
            req.Amount = stmt.AmountExpr != null ? ToInt(Eval(state, stmt.AmountExpr, ctx)) : 0;
            req.ElementId = stmt.ElementExpr != null ? ToInt(Eval(state, stmt.ElementExpr, ctx)) : 0;
            if (stmt.SubKindExpr != null)
                req.IntParam = ToInt(Eval(state, stmt.SubKindExpr, ctx));
            if (stmt.StatExpr != null)
                req.IntParam2 = ToInt(Eval(state, stmt.StatExpr, ctx));
            else if (stmt.TurnsExpr != null)
                req.IntParam2 = ToInt(Eval(state, stmt.TurnsExpr, ctx));

            if (stmt.TargetExpr != null)
            {
                object t = Eval(state, stmt.TargetExpr, ctx);
                if (t == null)
                {
                    // 显式置为无效阵营 -1，绝不静默落回 Side.Self 误扫己方 Hook
                    req.TargetSide = -1;
                    req.TargetUnit = null;
                }
                else if (t is UnitState u)
                {
                    req.TargetUnit = u;
                    req.TargetSide = u.Side;
                }
                else if (t is TeamState team)
                {
                    req.TargetSide = team.Side;
                    req.TargetUnit = stmt.ActionKind == ActionKind.SpawnCompanion ? null : team.ActiveUnit;
                }
                else if (t is SkillState sk)
                {
                    req.Skill = sk;
                    UnitState owner = FindSkillOwner(state, sk);
                    req.TargetUnit = owner;
                    req.TargetSide = owner != null ? owner.Side : -1;
                }
                else if (t is int sideInt)
                {
                    req.TargetSide = sideInt;
                    req.TargetUnit = stmt.ActionKind == ActionKind.SpawnCompanion ? null : state.ActiveUnit(sideInt);
                }
                else
                {
                    req.TargetSide = -1;
                    req.TargetUnit = null;
                }
            }
            else
            {
                req.TargetUnit = ctx.OppUnit;
                req.TargetSide = ctx.OppUnit != null ? ctx.OppUnit.Side : Side.Other(ctx.SelfSide);
            }

            if (stmt.SkillExpr != null)
            {
                object skObj = Eval(state, stmt.SkillExpr, ctx);
                if (skObj is SkillState sk) req.Skill = sk;
            }

            if (stmt.ActionKind == ActionKind.ChangeShield && string.IsNullOrEmpty(req.Tag))
            {
                ShieldOp shOp = (ShieldOp)req.IntParam2;
                bool isGrantOrRefresh = req.Amount > 0
                    && (shOp == ShieldOp.Delta || shOp == ShieldOp.Set || shOp == ShieldOp.TakeMax);
                if (isGrantOrRefresh && ctx != null && !string.IsNullOrEmpty(ctx.CurrentSourcePrefix))
                {
                    req.Tag = ctx.CurrentSourcePrefix;
                }
            }

            if (stmt.ActionKind == ActionKind.ChangeHp)
            {
                HpChangeKind hpKind = (HpChangeKind)req.IntParam;
                if (hpKind == HpChangeKind.ItemHeal)
                {
                    req.HealSource = HealSource.Item;
                }
                else if (hpKind == HpChangeKind.Heal)
                {
                    if (ctx != null && !string.IsNullOrEmpty(ctx.CurrentSourcePrefix))
                    {
                        if (ctx.CurrentSourcePrefix.StartsWith("soul:", StringComparison.Ordinal))
                            req.HealSource = HealSource.Soul;
                        else if (ctx.CurrentSourcePrefix.StartsWith("skill:", StringComparison.Ordinal))
                            req.HealSource = HealSource.Skill;
                    }
                    if (req.HealSource == HealSource.None && ctx != null && ctx.CurrentSkill != null)
                    {
                        req.HealSource = HealSource.Skill;
                    }
                }
            }

            if (stmt.ActionKind == ActionKind.ChangeOverlay && stmt.OverlaySpec != null)
            {
                req.OverlayToMount = MaterializeOverlay(state, stmt.OverlaySpec, req.TargetSide, req.TargetUnit, ctx);
            }

            return req;
        }

        private static Overlay MaterializeOverlay(
            BattleState state,
            IrOverlaySpec spec,
            int ownerSide,
            UnitState ownerUnit,
            ExecContext ctx)
        {
            var ov = new Overlay();
            ov.Scope = spec.Scope;
            ov.OwnerSide = (spec.Scope == OverlayScope.Field && ownerSide < 0)
                ? (ctx != null && ctx.SelfSide >= 0 && ctx.SelfSide < Side.Count ? ctx.SelfSide : Side.Self)
                : ownerSide;
            ov.OwnerUnitInstanceId = ownerUnit != null ? ownerUnit.InstanceId : 0;
            ov.CasterSide = (ctx != null && ctx.SelfSide >= 0 && ctx.SelfSide < Side.Count) ? ctx.SelfSide : ov.OwnerSide;
            ov.CasterUnitInstanceId = (ctx != null && ctx.SelfUnit != null) ? ctx.SelfUnit.InstanceId : 0;
            if (spec.TurnsExpr != null)
            {
                int dynTurns = ToInt(Eval(state, spec.TurnsExpr, ctx));
                ov.RemainingTurns = dynTurns < 1 ? 1 : dynTurns;
            }
            else
            {
                ov.RemainingTurns = spec.Turns;
            }
            if (spec.ChargesExpr != null)
            {
                int dynCharges = ToInt(Eval(state, spec.ChargesExpr, ctx));
                ov.RemainingCharges = dynCharges < 1 ? 1 : dynCharges;
            }
            else
            {
                ov.RemainingCharges = spec.Charges;
            }
            ov.MergePolicy = spec.MergePolicy;
            if (!string.IsNullOrEmpty(spec.SourceKey))
            {
                ov.SourceKey = spec.SourceKey;
            }
            else if (ctx != null && !string.IsNullOrEmpty(ctx.CurrentSourcePrefix))
            {
                ov.SourceKey = ctx.CurrentSourcePrefix + "#" + (ctx.MountSlotCounter++);
            }
            ov.RemoveOnLeave = spec.RemoveOnLeave;
            ov.RemoveOnActionEnd = spec.RemoveOnActionEnd;
            ov.PendingNextTurn = spec.PendingNextTurn;
            ov.Kind = spec.Kind;
            ov.SuppressMask = spec.SuppressMask;
            ov.HookPhase = spec.HookPhase;
            ov.HookSlot = spec.HookSlot;
            ov.HookRole = spec.HookRole;
            ov.HookAction = spec.HookAction;
            ov.CancelAction = spec.CancelAction;
            ov.RewriteAmountExpr = spec.RewriteAmountExpr;
            ov.ProjField = spec.ProjField;
            ov.ProjStat = spec.ProjStat;
            ov.ProjOp = spec.ProjOp;
            ov.ProjValueExpr = spec.ProjValueExpr;
            ov.Layer = spec.Layer;
            ov.ChanceExpr = spec.ChanceExpr;
            ov.ActiveCond = spec.ActiveCond;
            ov.OnSuccess = spec.OnSuccess;
            ov.OnFail = spec.OnFail;
            ov.OnExpired = spec.OnExpired;
            ov.OnTurnEnd = spec.OnTurnEnd;
            ov.IconId = spec.IconId;

            if (spec.Tags != null && spec.Tags.Count > 0)
            {
                ov.Tags = new List<string>(spec.Tags.Count);
                for (int i = 0; i < spec.Tags.Count; i++) ov.Tags.Add(spec.Tags[i]);
            }
            if (spec.IgnoreTags != null && spec.IgnoreTags.Count > 0)
            {
                ov.IgnoreTags = new List<string>(spec.IgnoreTags.Count);
                for (int i = 0; i < spec.IgnoreTags.Count; i++) ov.IgnoreTags.Add(spec.IgnoreTags[i]);
            }

            if (ctx != null && ctx.CurrentArgs != null && ctx.CurrentArgs.Length > 0)
            {
                ov.SnapshotArgs = new int[ctx.CurrentArgs.Length];
                Array.Copy(ctx.CurrentArgs, ov.SnapshotArgs, ctx.CurrentArgs.Length);
            }

            if (spec.SnapshotVarNames != null && spec.SnapshotVarNames.Count > 0)
            {
                ov.SnapshotVars = new Dictionary<string, object>();
                for (int i = 0; i < spec.SnapshotVarNames.Count; i++)
                {
                    string name = spec.SnapshotVarNames[i];
                    object val;
                    if (ctx.Locals.TryGetValue(name, out val))
                        ov.SnapshotVars[name] = val;
                }
            }

            if (spec.IconParamExprs != null && spec.IconParamExprs.Count > 0)
            {
                ov.IconParams = new int[spec.IconParamExprs.Count];
                for (int i = 0; i < spec.IconParamExprs.Count; i++)
                    ov.IconParams[i] = ToInt(Eval(state, spec.IconParamExprs[i], ctx));
            }

            return ov;
        }

        public static object Eval(BattleState state, IrExpr expr, ExecContext ctx)
        {
            if (state == null || expr == null) return null;
            if (ctx == null) ctx = new ExecContext(Side.Self, state.ActiveUnit(Side.Self), state.ActiveUnit(Side.Opp));

            switch (expr.Op)
            {
                case "const":
                    return expr.ConstValue;

                case "arg":
                {
                    int idx = expr.IntArg;
                    if (ctx != null && ctx.CurrentArgs != null && idx >= 0 && idx < ctx.CurrentArgs.Length)
                        return ctx.CurrentArgs[idx];
                    return expr.ConstValue != null ? ToInt(expr.ConstValue) : 0;
                }

                case "argCount":
                    return (ctx != null && ctx.CurrentArgs != null) ? ctx.CurrentArgs.Length : 0;

                case "randRange":
                {
                    int lo = ToInt(Eval(state, expr.Left, ctx));
                    int hi = ToInt(Eval(state, expr.Right, ctx));
                    if (hi < lo) { int tmp = lo; lo = hi; hi = tmp; }
                    if (lo == hi || state.Rng == null) return lo;
                    long span = (long)hi - (long)lo + 1L;
                    if (span <= 1L || span > int.MaxValue) return lo;
                    return lo + state.Rng.NextInt((int)span);
                }

                case "var":
                    return ResolveVar(state, expr.VarName, ctx);

                case "prop":
                {
                    object target = Eval(state, expr.Source, ctx);
                    int arg = expr.KeyExpr != null ? ToInt(Eval(state, expr.KeyExpr, ctx)) : expr.IntArg;
                    return ReadProp(state, target, expr.PropName, arg, ctx);
                }

                case "typeMul":
                {
                    int atkElem = ToInt(Eval(state, expr.Left, ctx));
                    int defElem = ToInt(Eval(state, expr.Right, ctx));
                    return state.TypeChart != null ? state.TypeChart.GetMultiplierPct(atkElem, defElem) : 100;
                }

                case "not":
                    return !ToBool(Eval(state, expr.Left, ctx));

                case "binOp":
                    return EvalBinOp(state, expr.BinOp, expr.Left, expr.Right, ctx);

                case "in":
                {
                    object item = Eval(state, expr.Left, ctx);
                    object col = Eval(state, expr.Right, ctx);
                    return EvalContains(item, col);
                }

                case "list":
                {
                    var res = new List<object>();
                    if (expr.Items != null)
                    {
                        for (int i = 0; i < expr.Items.Count; i++)
                            res.Add(Eval(state, expr.Items[i], ctx));
                    }
                    return res;
                }

                case "filter":
                    return EvalFilter(state, expr, ctx);

                case "agg":
                    return EvalAgg(state, expr, ctx);

                case "groupMode":
                    return EvalGroupMode(state, expr, ctx);

                case "randomPick":
                    return EvalRandomPick(state, expr, ctx);

                case "last":
                {
                    IList list = Eval(state, expr.Source, ctx) as IList;
                    if (list == null || list.Count == 0) return null;
                    return list[list.Count - 1];
                }

                case "markStacks":
                    return EvalMarkQuery(state, expr, ctx, false);

                case "markTurns":
                    return EvalMarkQuery(state, expr, ctx, true);

                case "markCharges":
                    return EvalMarkCharges(state, expr, ctx);

                default:
                    return null;
            }
        }

        private static int EvalMarkQuery(BattleState state, IrExpr expr, ExecContext ctx, bool queryTurns)
        {
            if (state == null || expr == null) return 0;
            string key = Eval(state, expr.KeyExpr, ctx) as string;
            object src = expr.Source != null ? Eval(state, expr.Source, ctx) : state;
            return MarkEngine.Query(state, src, key, queryTurns);
        }

        private static int EvalMarkCharges(BattleState state, IrExpr expr, ExecContext ctx)
        {
            if (state == null || expr == null) return 0;
            string key = Eval(state, expr.KeyExpr, ctx) as string;
            object src = expr.Source != null ? Eval(state, expr.Source, ctx) : state;
            return MarkEngine.QueryCharges(state, src, key);
        }

        private static object ResolveVar(BattleState state, string name, ExecContext ctx)
        {
            if (string.IsNullOrEmpty(name)) return null;
            object local;
            if (ctx != null && ctx.Locals.TryGetValue(name, out local)) return local;

            switch (name)
            {
                case "self": return ctx != null ? ctx.SelfUnit : state.ActiveUnit(Side.Self);
                case "opp": return ctx != null ? ctx.OppUnit : state.ActiveUnit(Side.Opp);
                case "selfTeam":
                {
                    int s = ctx != null ? ctx.SelfSide : Side.Self;
                    return (s >= 0 && s < Side.Count) ? state.Teams[s] : null;
                }
                case "oppTeam":
                {
                    int s = ctx != null ? Side.Other(ctx.SelfSide) : Side.Opp;
                    return (s >= 0 && s < Side.Count) ? state.Teams[s] : null;
                }
                case "battle": return state;
                case "session": return state.Session;
                case "history": return state.History;
                case "currentSkill": return ctx != null && ctx.CurrentSkill != null ? ctx.CurrentSkill : (state.Session != null ? state.Session.Skill : null);
                case "result": return ctx != null ? ctx.LastRecord : null;
                case "action": return ctx != null ? ctx.CurrentRequest : null;
                default: return null;
            }
        }

        public static object ReadProp(BattleState state, object target, string prop, int intArg, ExecContext ctx)
        {
            if (state == null || target == null || string.IsNullOrEmpty(prop)) return null;

            if (target is UnitState u)
            {
                switch (prop)
                {
                    case "currentHp": return u.CurrentHp;
                    case "maxHp": return ProjectInt(state, u, ProjField.UnitMaxHp, StatKind.MaxHp, u.MaxHp, ctx);
                    case "shield": return u.Shield;
                    case "barrier": return u.Barrier;
                    case "stat":
                    {
                        StatKind sk = (StatKind)intArg;
                        int baseVal = (intArg >= 0 && intArg < u.BaseStats.Length) ? u.BaseStats[intArg] : 0;
                        return ProjectInt(state, u, ProjField.UnitStat, sk, baseVal, ctx);
                    }
                    case "stage":
                    {
                        StatKind sk = (StatKind)intArg;
                        int baseVal = (intArg >= 0 && intArg < u.Stages.Length) ? u.Stages[intArg] : 0;
                        return ProjectInt(state, u, ProjField.UnitStage, sk, baseVal, ctx);
                    }
                    case "elementId":
                        return ProjectInt(state, u, ProjField.UnitElement, StatKind.Atk, u.BaseElementId, ctx);
                    case "elements":
                    {
                        int elemId = ProjectInt(state, u, ProjField.UnitElement, StatKind.Atk, u.BaseElementId, ctx);
                        if (state.TypeChart != null) return state.TypeChart.GetBaseElements(elemId);
                        var single = new int[1];
                        single[0] = elemId;
                        return single;
                    }
                    case "statuses": return u.Statuses;
                    case "skills": return u.Skills;
                    case "selectedSkill": return state.SelectedSkill(u);
                    case "overlays":
                    {
                        var list = new List<Overlay>();
                        for (int i = 0; i < state.Overlays.Count; i++)
                        {
                            if (state.Overlays[i].AppliesToUnit(u)) list.Add(state.Overlays[i]);
                        }
                        return list;
                    }
                    case "side": return u.Side;
                    case "team": return (u.Side >= 0 && u.Side < Side.Count) ? state.Teams[u.Side] : null;
                    case "petId": return u.PetId;
                    case "soulId": return u.SoulId;
                    case "soulIconId": return u.SoulIconId;
                    case "level": return u.Level;
                    case "gender": return u.Gender;
                    case "dv": return u.Dv;
                    case "instanceId": return u.InstanceId;
                    case "isCompanion": return u.IsCompanion;
                    case "companionKey": return u.CompanionKey ?? "";
                    case "isActive": return state != null && state.ActiveUnit(u.Side) == u;
                    case "companion": return state != null ? state.FindBoundCompanion(u) : null;
                    case "owner": return (state != null && u.OwnerUnitInstanceId > 0) ? FindUnitById(state, u.OwnerUnitInstanceId) : null;
                    default: return null;
                }
            }

            if (target is SkillState skState)
            {
                // 查技能真实所属精灵，绝不硬编码 ctx.SelfUnit 误把己方投影套到对手技能上
                UnitState owner = FindSkillOwner(state, skState);
                if (owner == null && ctx != null) owner = ctx.SelfUnit;
                switch (prop)
                {
                    case "id": return skState.Id;
                    case "currentPp": return skState.CurrentPp;
                    case "maxPp": return skState.MaxPp;
                    case "baseAccuracyPct": return skState.BaseAccuracyPct;
                    case "power": return ProjectInt(state, owner, ProjField.SkillPower, StatKind.Atk, skState.Power, ctx);
                    case "priority": return ProjectInt(state, owner, ProjField.SkillPriority, StatKind.Atk, skState.Priority, ctx);
                    case "elementId": return ProjectInt(state, owner, ProjField.SkillElement, StatKind.Atk, skState.ElementId, ctx);
                    case "elements":
                    {
                        int elemId = ProjectInt(state, owner, ProjField.SkillElement, StatKind.Atk, skState.ElementId, ctx);
                        if (state != null && state.TypeChart != null) return state.TypeChart.GetBaseElements(elemId);
                        var single = new int[1];
                        single[0] = elemId;
                        return single;
                    }
                    case "category": return (int)skState.Category;
                    case "isFifth": return skState.IsFifth;
                    case "isGuaranteedHit":
                        return ProjectInt(state, owner, ProjField.SkillGuaranteedHit, StatKind.Atk, skState.IsGuaranteedHit ? 1 : 0, ctx) != 0;
                    default: return null;
                }
            }

            if (target is TeamState team)
            {
                switch (prop)
                {
                    case "activeUnit": return team.ActiveUnit;
                    case "units": return team.Units;
                    case "companions": return team.Companions;
                    case "fieldUnits":
                    {
                        var buf = new List<UnitState>(4);
                        if (state != null) state.GetFieldUnits(team.Side, buf);
                        return buf;
                    }
                    case "side": return team.Side;
                    case "titleId": return team.TitleId;
                    case "clothIds": return team.ClothIds;
                    default: return null;
                }
            }

            if (target is BattleState b)
            {
                switch (prop)
                {
                    case "turn": return b.Turn;
                    case "firstSide": return b.FirstSide;
                    case "noOrderThisTurn": return b.NoOrderThisTurn;
                    case "selfTeam": return b.Teams[Side.Self];
                    case "oppTeam": return b.Teams[Side.Opp];
                    case "history": return b.History;
                    default: return null;
                }
            }

            if (target is AttackSession ses)
            {
                switch (prop)
                {
                    case "attacker": return ses.Attacker;
                    case "defender": return ses.Defender;
                    case "skill": return ses.Skill;
                    case "typeMulPct": return ProjectInt(state, ses.Attacker, ProjField.SessionTypeMulPct, StatKind.Atk, ses.TypeMulPct, ctx, ses.Defender);
                    case "accuracyPct": return ProjectInt(state, ses.Attacker, ProjField.SessionAccuracyPct, StatKind.Atk, ses.AccuracyPct, ctx, ses.Defender);
                    case "critRatePct": return ProjectCritRateBps(state, ses.Attacker, ses.CritRateBps, ctx, ses.Defender) / 100;
                    case "critRateBps": return ProjectCritRateBps(state, ses.Attacker, ses.CritRateBps, ctx, ses.Defender);
                    case "isHit": return ses.IsHit;
                    case "isCrit": return ses.IsCrit;
                    case "damage": return ProjectInt(state, ses.Attacker, ProjField.SessionDamage, StatKind.Atk, ses.ComputedDamage, ctx, ses.Defender);
                    case "actualRedDamage": return ses.ActualRedDamage;
                    case "actualElementDamage": return ses.ActualElementDamage;
                    case "actualPinkDamage": return ses.ActualPinkDamage;
                    case "actualWhiteDamage": return ses.ActualWhiteDamage;
                    case "totalDealtDamage": return ses.TotalDealtDamage;
                    case "isMiss": return !ses.SkillInvalidated && !ses.IsHit;
                    case "skillInvalidated": return ses.SkillInvalidated;
                    case "attackImmuned": return ses.AttackImmuned;
                    case "hitEffectsSuppressed": return ses.HitEffectsSuppressed;
                    default: return null;
                }
            }

            if (target is ActionRecord rec)
            {
                switch (prop)
                {
                    case "turn": return rec.Turn;
                    case "kind": return (int)rec.Kind;
                    case "sourceSide": return rec.SourceSide;
                    case "sourceUnit": return rec.SourceUnit;
                    case "targetSide": return rec.TargetSide;
                    case "targetUnit": return rec.TargetUnit;
                    case "skill": return rec.Skill;
                    case "tag": return rec.Tag;
                    case "intParam": return rec.IntParam;
                    case "healSource": return (int)rec.HealSource;
                    case "switchReason": return (int)rec.SwitchReason;
                    case "ruleSource": return (int)rec.RuleSource;
                    case "ruleTiming": return (int)rec.RuleTiming;
                    case "success": return rec.Success;
                    case "outcome": return (int)rec.Outcome;
                    case "actualDelta": return rec.ActualDelta;
                    case "settledAmount": return rec.SettledAmount;
                    case "resultObject": return rec.ResultObject;
                    case "isHit": return rec.HitFlag;
                    case "isMiss": return !rec.SkillInvalidated && !rec.HitFlag;
                    case "isCrit": return rec.CritFlag;
                    case "skillInvalidated": return rec.SkillInvalidated;
                    case "attackImmuned": return rec.AttackImmuned;
                    case "hitEffectsSuppressed": return rec.HitEffectsSuppressed;
                    default: return null;
                }
            }

            if (target is ActionRequest req)
            {
                switch (prop)
                {
                    case "kind": return (int)req.Kind;
                    case "subKind": return req.IntParam;
                    case "intParam": return req.IntParam;
                    case "intParam2": return req.IntParam2;
                    case "healSource": return (int)req.HealSource;
                    case "stat": return req.IntParam2;
                    case "amount": return req.Amount;
                    case "tag": return req.Tag;
                    case "sourceSide": return req.SourceSide;
                    case "sourceUnit": return req.SourceUnit;
                    case "targetSide": return req.TargetSide;
                    case "targetUnit": return req.TargetUnit;
                    case "skill": return req.Skill;
                    case "switchReason": return (int)req.SwitchReason;
                    case "ruleSource": return req.RuleToTrigger != null ? (int)req.RuleToTrigger.Source : -1;
                    case "ruleTiming": return req.RuleToTrigger != null ? (int)req.RuleToTrigger.Timing : -1;
                    default: return null;
                }
            }

            if (target is Overlay ovProp)
            {
                switch (prop)
                {
                    case "remainingTurns": return ovProp.RemainingTurns ?? -1;
                    case "remainingCharges": return ovProp.RemainingCharges ?? -1;
                    case "pendingNextTurn": return ovProp.PendingNextTurn;
                    case "iconId": return ovProp.IconId;
                    case "casterSide": return ovProp.CasterSide;
                    case "ownerSide": return ovProp.OwnerSide;
                    case "sourceKey": return ovProp.SourceKey;
                    case "tags": return ovProp.Tags;
                    default: return null;
                }
            }

            if (target is StatusEntry st)
            {
                switch (prop)
                {
                    case "statusId": return st.StatusId;
                    case "remainingTurns": return st.RemainingTurns;
                    default: return null;
                }
            }

            return null;
        }

        public static UnitState FindUnitById(BattleState state, int instanceId)
        {
            if (state == null || instanceId <= 0) return null;
            for (int s = 0; s < Side.Count; s++)
            {
                UnitState hit = FindUnitInList(state.Teams[s].Units, instanceId)
                             ?? FindUnitInList(state.Teams[s].Companions, instanceId);
                if (hit != null) return hit;
            }
            return null;
        }

        private static UnitState FindUnitInList(List<UnitState> list, int instanceId)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].InstanceId == instanceId) return list[i];
            }
            return null;
        }

        private static UnitState FindSkillOwner(BattleState state, SkillState skill)
        {
            if (state == null || skill == null) return null;
            for (int s = 0; s < Side.Count; s++)
            {
                UnitState hit = FindSkillOwnerInList(state.Teams[s].Units, skill)
                             ?? FindSkillOwnerInList(state.Teams[s].Companions, skill);
                if (hit != null) return hit;
            }
            return null;
        }

        private static UnitState FindSkillOwnerInList(List<UnitState> list, SkillState skill)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var skills = list[i].Skills;
                for (int k = 0; k < skills.Count; k++)
                {
                    if (ReferenceEquals(skills[k], skill)) return list[i];
                }
            }
            return null;
        }

        public static int ProjectSkillInt(
            BattleState state,
            SkillState skState,
            ProjField field,
            int baseValue,
            ExecContext ctx,
            List<Overlay> matchedOut = null)
        {
            UnitState owner = skState != null ? FindSkillOwner(state, skState) : null;
            if (owner == null && ctx != null) owner = ctx.SelfUnit;
            return ProjectInt(state, owner, field, StatKind.Atk, baseValue, ctx, null, matchedOut);
        }

        /// <summary>
        /// 万分比暴击率投影（基础默认 625 = 1/16 = 6.25%）：
        /// 兼容既有 SessionCritRatePct 百分比投影（Add/Override/Clamp 按 *100 换算为万分比，MulPct 保持比例倍率）。
        /// </summary>
        public static int ProjectCritRateBps(
            BattleState state,
            UnitState unit,
            int baseBps,
            ExecContext ctx,
            UnitState secondaryUnit = null,
            List<Overlay> matchedOut = null)
        {
            UnitState effectiveSecondary = secondaryUnit;
            if (effectiveSecondary == null && state != null && unit != null && state.ActiveUnit(unit.Side) == unit)
            {
                effectiveSecondary = state.ActiveUnit(Side.Other(unit.Side));
            }
            return OverlayEngine.EvaluateProjectedInt(
                state,
                unit,
                ProjField.SessionCritRatePct,
                StatKind.Atk,
                baseBps,
                ov =>
                {
                    if (IsOverlaySuppressed(state, ov, SuppressFlags.Projections, ctx))
                        return false;
                    if (state != null && state.Session != null && state.Session.Attacker != null &&
                        IsIgnoredByAttacker(state, state.Session.Attacker, ov, ctx))
                        return false;
                    if (ov.ActiveCond == null) return true;
                    ExecContext ovCtx = BuildProjContext(state, ov, unit, ctx);
                    return ToBool(Eval(state, ov.ActiveCond, ovCtx));
                },
                ov =>
                {
                    if (ov.ProjValueExpr == null) return 0;
                    ExecContext ovCtx = BuildProjContext(state, ov, unit, ctx);
                    int v = ToInt(Eval(state, ov.ProjValueExpr, ovCtx));
                    return ov.ProjOp == ProjectionOp.MulPct ? v : v * 100;
                },
                effectiveSecondary,
                matchedOut);
        }

        public static int ProjectInt(
            BattleState state,
            UnitState unit,
            ProjField field,
            StatKind stat,
            int baseValue,
            ExecContext ctx,
            UnitState secondaryUnit = null,
            List<Overlay> matchedOut = null)
        {
            UnitState effectiveSecondary = secondaryUnit;
            if (effectiveSecondary == null && state != null && unit != null && state.ActiveUnit(unit.Side) == unit)
            {
                effectiveSecondary = state.ActiveUnit(Side.Other(unit.Side));
            }
            return OverlayEngine.EvaluateProjectedInt(
                state,
                unit,
                field,
                stat,
                baseValue,
                ov =>
                {
                    if (IsOverlaySuppressed(state, ov, SuppressFlags.Projections, ctx))
                        return false;
                    if (state != null && state.Session != null && state.Session.Attacker != null &&
                        IsIgnoredByAttacker(state, state.Session.Attacker, ov, ctx))
                        return false;
                    if (ov.ActiveCond == null) return true;
                    ExecContext ovCtx = BuildProjContext(state, ov, unit, ctx);
                    return ToBool(Eval(state, ov.ActiveCond, ovCtx));
                },
                ov =>
                {
                    if (ov.ProjValueExpr == null) return 0;
                    ExecContext ovCtx = BuildProjContext(state, ov, unit, ctx);
                    return ToInt(Eval(state, ov.ProjValueExpr, ovCtx));
                },
                effectiveSecondary,
                matchedOut);
        }

        public static bool IsOverlaySuppressed(BattleState state, Overlay targetOv, SuppressFlags flag, ExecContext ctx)
        {
            if (state == null || targetOv == null || flag == SuppressFlags.None) return false;
            if (targetOv.Kind == OverlayKind.Suppress) return false;
            int casterId = targetOv.CasterUnitInstanceId;
            if (casterId <= 0) return false;

            for (int i = 0; i < state.Overlays.Count; i++)
            {
                Overlay sup = state.Overlays[i];
                if (sup == null || sup.PendingNextTurn || sup.IsEvaluating) continue;
                if (sup.Kind != OverlayKind.Suppress) continue;
                if ((sup.SuppressMask & flag) == 0) continue;
                if (sup.Scope == OverlayScope.Unit)
                {
                    if (sup.OwnerUnitInstanceId != casterId) continue;
                }
                else if (sup.Scope == OverlayScope.Side)
                {
                    if (targetOv.CasterSide != sup.OwnerSide) continue;
                }

                if (sup.ActiveCond == null) return true;
                sup.IsEvaluating = true;
                try
                {
                    UnitState host = sup.Scope == OverlayScope.Unit ? FindUnitById(state, sup.OwnerUnitInstanceId) : state.ActiveUnit(sup.OwnerSide);
                    ExecContext supCtx = BuildProjContext(state, sup, host, ctx);
                    if (ToBool(Eval(state, sup.ActiveCond, supCtx))) return true;
                }
                finally
                {
                    sup.IsEvaluating = false;
                }
            }
            return false;
        }

        public static bool IsUnitSuppressed(BattleState state, UnitState unit, SuppressFlags flag, ExecContext ctx)
        {
            if (state == null || unit == null || flag == SuppressFlags.None) return false;
            for (int i = 0; i < state.Overlays.Count; i++)
            {
                Overlay sup = state.Overlays[i];
                if (sup == null || sup.PendingNextTurn || sup.IsEvaluating) continue;
                if (sup.Kind != OverlayKind.Suppress) continue;
                if ((sup.SuppressMask & flag) == 0) continue;
                if (!sup.AppliesToUnit(unit)) continue;

                if (sup.ActiveCond == null) return true;
                sup.IsEvaluating = true;
                try
                {
                    ExecContext supCtx = BuildProjContext(state, sup, unit, ctx);
                    if (ToBool(Eval(state, sup.ActiveCond, supCtx))) return true;
                }
                finally
                {
                    sup.IsEvaluating = false;
                }
            }
            return false;
        }

        public static bool IsIgnoredByAttacker(BattleState state, UnitState attacker, Overlay targetOv, ExecContext ctx)
        {
            if (state == null || attacker == null || targetOv == null) return false;
            bool hasTags = targetOv.Tags != null && targetOv.Tags.Count > 0;
            bool isAttackImmunitySlot = targetOv.HookSlot == HookSlot.AttackImmunity;
            if (!hasTags && !isAttackImmunitySlot) return false;
            if (targetOv.Layer >= PriorityLayer.L3_Absolute) return false;

            for (int i = 0; i < state.Overlays.Count; i++)
            {
                Overlay ig = state.Overlays[i];
                if (ig == null || ig == targetOv || ig.PendingNextTurn || ig.IsEvaluating) continue;
                if (ig.IgnoreTags == null || ig.IgnoreTags.Count == 0) continue;
                if (ig.Layer < targetOv.Layer) continue;
                if (!ig.AppliesToUnit(attacker)) continue;

                bool matched = false;
                for (int a = 0; a < ig.IgnoreTags.Count && !matched; a++)
                {
                    string igTag = ig.IgnoreTags[a];
                    if (hasTags && targetOv.HasTag(igTag)) matched = true;
                    else if (isAttackImmunitySlot && string.Equals(igTag, "attack_immune", StringComparison.Ordinal)) matched = true;
                }
                if (!matched) continue;

                if (ig.ActiveCond == null) return true;
                ig.IsEvaluating = true;
                try
                {
                    ExecContext igCtx = BuildProjContext(state, ig, attacker, ctx);
                    if (ToBool(Eval(state, ig.ActiveCond, igCtx))) return true;
                }
                finally
                {
                    ig.IsEvaluating = false;
                }
            }
            return false;
        }

        private static ExecContext BuildProjContext(BattleState state, Overlay ov, UnitState fallbackUnit, ExecContext ctx)
        {
            UnitState ownerUnit = ov.Scope == OverlayScope.Unit ? FindUnitById(state, ov.OwnerUnitInstanceId) : null;
            if (ownerUnit == null) ownerUnit = state.ActiveUnit(ov.OwnerSide);
            if (ownerUnit == null) ownerUnit = fallbackUnit;
            UnitState oppUnit = state.ActiveUnit(Side.Other(ov.OwnerSide));
            if (ctx != null)
                return ctx.ChildScope(ov.OwnerSide, ownerUnit, oppUnit, ctx.CurrentSkill, ctx.LastRecord, ov.SnapshotVars, ov.SnapshotArgs);
            var fresh = new ExecContext(ov.OwnerSide, ownerUnit, oppUnit);
            fresh.CurrentArgs = ov.SnapshotArgs;
            if (ov.SnapshotVars != null)
            {
                foreach (var kv in ov.SnapshotVars) fresh.Locals[kv.Key] = kv.Value;
            }
            return fresh;
        }

        private static List<object> EvalFilter(BattleState state, IrExpr expr, ExecContext ctx)
        {
            var res = new List<object>();
            IList list = Eval(state, expr.Source, ctx) as IList;
            if (list == null) return res;
            string iterName = string.IsNullOrEmpty(expr.IterVar) ? "it" : expr.IterVar;
            object prevVal;
            bool hadPrev = ctx.Locals.TryGetValue(iterName, out prevVal);

            for (int i = 0; i < list.Count; i++)
            {
                ctx.Locals[iterName] = list[i];
                if (expr.Predicate == null || ToBool(Eval(state, expr.Predicate, ctx)))
                    res.Add(list[i]);
            }

            if (hadPrev) ctx.Locals[iterName] = prevVal;
            else ctx.Locals.Remove(iterName);
            return res;
        }

        private static int EvalAgg(BattleState state, IrExpr expr, ExecContext ctx)
        {
            IList list = Eval(state, expr.Source, ctx) as IList;
            if (list == null) return 0;
            if (expr.AggKind == "count") return list.Count;
            if (list.Count == 0) return 0;

            string iterName = string.IsNullOrEmpty(expr.IterVar) ? "it" : expr.IterVar;
            object prevVal;
            bool hadPrev = ctx.Locals.TryGetValue(iterName, out prevVal);

            int acc = expr.AggKind == "min" ? int.MaxValue : (expr.AggKind == "max" ? int.MinValue : 0);
            for (int i = 0; i < list.Count; i++)
            {
                ctx.Locals[iterName] = list[i];
                int val = expr.KeyExpr != null ? ToInt(Eval(state, expr.KeyExpr, ctx)) : ToInt(list[i]);
                if (expr.AggKind == "sum") acc += val;
                else if (expr.AggKind == "max" && val > acc) acc = val;
                else if (expr.AggKind == "min" && val < acc) acc = val;
            }

            if (hadPrev) ctx.Locals[iterName] = prevVal;
            else ctx.Locals.Remove(iterName);
            return acc;
        }

        private static List<object> EvalGroupMode(BattleState state, IrExpr expr, ExecContext ctx)
        {
            var result = new List<object>();
            IList list = Eval(state, expr.Source, ctx) as IList;
            if (list == null || list.Count == 0) return result;

            string iterName = string.IsNullOrEmpty(expr.IterVar) ? "it" : expr.IterVar;
            object prevVal;
            bool hadPrev = ctx.Locals.TryGetValue(iterName, out prevVal);

            // 统一规范化数值/枚举键为 long，杜绝装箱类型不同导致分桶错乱
            var counts = new Dictionary<object, int>();
            var keyOrder = new List<object>();
            var rawForKey = new Dictionary<object, object>();
            int maxCount = 0;

            for (int i = 0; i < list.Count; i++)
            {
                ctx.Locals[iterName] = list[i];
                object rawKey = expr.KeyExpr != null ? Eval(state, expr.KeyExpr, ctx) : list[i];
                if (rawKey == null) continue;
                object normKey = NormalizeDictKey(rawKey);
                int c;
                if (!counts.TryGetValue(normKey, out c))
                {
                    c = 0;
                    keyOrder.Add(normKey);
                    rawForKey[normKey] = rawKey;
                }
                c++;
                counts[normKey] = c;
                if (c > maxCount) maxCount = c;
            }

            if (hadPrev) ctx.Locals[iterName] = prevVal;
            else ctx.Locals.Remove(iterName);

            for (int i = 0; i < keyOrder.Count; i++)
            {
                if (counts[keyOrder[i]] == maxCount) result.Add(rawForKey[keyOrder[i]]);
            }

            if (state.Policy != null && state.Policy.GroupModeTieBreak == TieBreakPolicy.RandomOne && result.Count > 1 && state.Rng != null)
            {
                object picked = result[state.Rng.NextInt(result.Count)];
                result.Clear();
                result.Add(picked);
            }

            return result;
        }

        private static object NormalizeDictKey(object key)
        {
            if (IsNumericOrEnum(key)) return (long)ToInt(key);
            return key;
        }

        private static object EvalRandomPick(BattleState state, IrExpr expr, ExecContext ctx)
        {
            IList list = Eval(state, expr.Source, ctx) as IList;
            if (list == null || list.Count == 0 || state.Rng == null) return null;
            int n = expr.PickCount <= 0 ? 1 : expr.PickCount;

            if (n == 1) return list[state.Rng.NextInt(list.Count)];

            var pool = new List<object>(list.Count);
            for (int i = 0; i < list.Count; i++) pool.Add(list[i]);
            var picked = new List<object>();
            int take = n < pool.Count ? n : pool.Count;
            for (int i = 0; i < take; i++)
            {
                int idx = state.Rng.NextInt(pool.Count);
                picked.Add(pool[idx]);
                pool.RemoveAt(idx);
            }
            return picked;
        }

        private static object EvalBinOp(BattleState state, string op, IrExpr leftExpr, IrExpr rightExpr, ExecContext ctx)
        {
            if (op == "&&") return ToBool(Eval(state, leftExpr, ctx)) && ToBool(Eval(state, rightExpr, ctx));
            if (op == "||") return ToBool(Eval(state, leftExpr, ctx)) || ToBool(Eval(state, rightExpr, ctx));

            object l = Eval(state, leftExpr, ctx);
            object r = Eval(state, rightExpr, ctx);

            if (op == "==") return ObjectsEqual(l, r);
            if (op == "!=") return !ObjectsEqual(l, r);

            int li = ToInt(l);
            int ri = ToInt(r);
            switch (op)
            {
                case ">": return li > ri;
                case ">=": return li >= ri;
                case "<": return li < ri;
                case "<=": return li <= ri;
                case "+": return li + ri;
                case "-": return li - ri;
                case "*": return li * ri;
                case "/": return ri == 0 ? 0 : li / ri;
                case "%": return ri == 0 ? 0 : li % ri;
                default: return false;
            }
        }

        private static bool EvalContains(object item, object col)
        {
            if (col == null) return false;
            if (col is int[] intArr)
            {
                if (!IsNumericOrEnum(item)) return false;
                int target = ToInt(item);
                for (int i = 0; i < intArr.Length; i++)
                    if (intArr[i] == target) return true;
                return false;
            }
            if (col is IList list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    object elem = list[i];
                    if (elem is StatusEntry st && IsNumericOrEnum(item))
                    {
                        if (st.StatusId == ToInt(item)) return true;
                    }
                    else if (ObjectsEqual(elem, item))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool IsNumericOrEnum(object v)
        {
            return v is int || v is long || v is double || v is float || v is short || v is byte || v is Enum;
        }

        private static bool ObjectsEqual(object a, object b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null) return false;
            if (IsNumericOrEnum(a) && IsNumericOrEnum(b))
            {
                if (a is double || b is double || a is float || b is float)
                    return Math.Abs(Convert.ToDouble(a) - Convert.ToDouble(b)) < 1e-9;
                return Convert.ToInt64(a) == Convert.ToInt64(b);
            }
            return a.Equals(b);
        }

        public static bool ToBool(object v)
        {
            if (v == null) return false;
            if (v is bool b) return b;
            if (v is int i) return i != 0;
            if (v is long l) return l != 0L;
            if (v is double d) return Math.Abs(d) > 1e-12;
            if (v is float f) return Math.Abs(f) > 1e-6f;
            return true;
        }

        public static int ToInt(object v)
        {
            if (v == null) return 0;
            if (v is int i) return i;
            if (v is bool b) return b ? 1 : 0;
            if (v is Enum e) return Convert.ToInt32(e);
            if (v is long l) return (int)l;
            if (v is short s) return s;
            if (v is byte by) return by;
            if (v is double d) return (int)d;
            if (v is float f) return (int)f;
            return 0;
        }
    }
}
