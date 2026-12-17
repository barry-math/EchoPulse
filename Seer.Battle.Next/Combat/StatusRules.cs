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
    /// <summary>
    /// 赛尔号官方 0~32 号异常状态全量规则（做到凝滞，严格对齐 StatusCatalog）。
    /// </summary>
    public static class StatusRules
    {
        public const int ElementGrass = 1;
        public const int ElementFire = 3;

        public static bool HasBaseElement(BattleState state, int elemId, int targetBaseElem)
        {
            if (elemId <= 0) return false;
            if (elemId == targetBaseElem) return true;
            if (state != null && state.TypeChart != null)
            {
                int[] bases = state.TypeChart.GetBaseElements(elemId);
                if (bases != null)
                {
                    for (int i = 0; i < bases.Length; i++)
                    {
                        if (bases[i] == targetBaseElem) return true;
                    }
                }
            }
            return false;
        }

        public static bool IsImmuneByElement(BattleState state, UnitState u, int statusId, ExecContext ctx)
        {
            if (u == null) return false;
            if (statusId != StatusSlot.Drained && statusId != StatusSlot.Flammable) return false;
            int elemId = RuleEngine.ProjectInt(state, u, ProjField.UnitElement, StatKind.Atk, u.BaseElementId, ctx);
            if (statusId == StatusSlot.Drained) return HasBaseElement(state, elemId, ElementGrass);
            if (statusId == StatusSlot.Flammable) return HasBaseElement(state, elemId, ElementFire);
            return false;
        }

        public static bool BlocksAction(int statusId)
        {
            switch (statusId)
            {
                case StatusSlot.Paralysis:
                case StatusSlot.Fear:
                case StatusSlot.Fatigue:
                case StatusSlot.Sleep:
                case StatusSlot.Petrify:
                case StatusSlot.Ice:
                case StatusSlot.Paralyzed:
                case StatusSlot.Ember:
                case StatusSlot.Curse:
                case StatusSlot.Infection:
                    return true;
                default:
                    return false;
            }
        }

        public static bool BlocksSwitch(int statusId)
        {
            return statusId == StatusSlot.Paralyzed || statusId == StatusSlot.Stagnation;
        }

        public static void SyncStatusOverlays(BattleState state, UnitState u, int statusId, int turns)
        {
            if (state == null || u == null) return;
            string tag = "status:" + statusId;
            OverlayEngine.StripByTag(state, u.Side, u, tag);

            if (BlocksAction(statusId))
            {
                MountStatusHook(state, u, tag, turns, ActionKind.UseSkill, HookMatchRole.AsSource, null, null);
            }

            if (BlocksSwitch(statusId))
            {
                var cond = new IrExpr
                {
                    Op = "binOp",
                    BinOp = "==",
                    Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "action" }, PropName = "switchReason" },
                    Right = new IrExpr { Op = "const", ConstValue = (int)SwitchReason.Manual }
                };
                MountStatusHook(state, u, tag, turns, ActionKind.SwitchUnit, HookMatchRole.AsSource, cond, null);
            }

            // 失神(29)：属性技能 50% 几率在 Step 2 失效
            if (statusId == StatusSlot.Trance)
            {
                var statusSkillCond = new IrExpr
                {
                    Op = "binOp",
                    BinOp = "==",
                    Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "currentSkill" }, PropName = "category" },
                    Right = new IrExpr { Op = "const", ConstValue = (int)SkillCategory.Status }
                };
                MountStatusHook(state, u, tag, turns, ActionKind.UseSkill, HookMatchRole.AsSource, statusSkillCond, "invalidate_skill", 50);
            }

            // 沉默(30)：第五技能 100% 几率在 Step 2 失效（回合末 1/8 扣血另见 AccumulateEndOfActionDot）
            if (statusId == StatusSlot.Silence)
            {
                var isFifthCond = new IrExpr
                {
                    Op = "prop",
                    Source = new IrExpr { Op = "var", VarName = "currentSkill" },
                    PropName = "isFifth"
                };
                MountStatusHook(state, u, tag, turns, ActionKind.UseSkill, HookMatchRole.AsSource, isFifthCond, "invalidate_skill", 100);
            }

            // 臣服(31)：阻断攻方全部非治疗伤害输出（含主红伤与附加伤），绝不拦截普通回血或药剂回血
            if (statusId == StatusSlot.Submission)
            {
                var notHealCond = new IrExpr
                {
                    Op = "binOp",
                    BinOp = "&&",
                    Left = new IrExpr
                    {
                        Op = "binOp",
                        BinOp = "!=",
                        Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "action" }, PropName = "subKind" },
                        Right = new IrExpr { Op = "const", ConstValue = (int)HpChangeKind.Heal }
                    },
                    Right = new IrExpr
                    {
                        Op = "binOp",
                        BinOp = "!=",
                        Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "action" }, PropName = "subKind" },
                        Right = new IrExpr { Op = "const", ConstValue = (int)HpChangeKind.ItemHeal }
                    }
                };
                MountStatusHook(state, u, tag, turns, ActionKind.ChangeHp, HookMatchRole.AsSource, notHealCond, null);
            }

            // 凝滞(32)：仅免疫控场类异常
            if (statusId == StatusSlot.Stagnation)
            {
                var ctrlList = new List<IrExpr>();
                int[] ctrls = new int[10];
                ctrls[0] = StatusSlot.Paralysis; ctrls[1] = StatusSlot.Fear; ctrls[2] = StatusSlot.Fatigue;
                ctrls[3] = StatusSlot.Sleep; ctrls[4] = StatusSlot.Petrify; ctrls[5] = StatusSlot.Ice;
                ctrls[6] = StatusSlot.Paralyzed; ctrls[7] = StatusSlot.Ember; ctrls[8] = StatusSlot.Curse;
                ctrls[9] = StatusSlot.Infection;
                for (int k = 0; k < ctrls.Length; k++) ctrlList.Add(new IrExpr { Op = "const", ConstValue = ctrls[k] });

                var cond = new IrExpr
                {
                    Op = "binOp",
                    BinOp = "&&",
                    Left = new IrExpr
                    {
                        Op = "binOp",
                        BinOp = "==",
                        Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "action" }, PropName = "subKind" },
                        Right = new IrExpr { Op = "const", ConstValue = (int)StatusOp.Inflict }
                    },
                    Right = new IrExpr
                    {
                        Op = "in",
                        Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "action" }, PropName = "amount" },
                        Right = new IrExpr { Op = "list", Items = ctrlList }
                    }
                };
                MountStatusHook(state, u, tag, turns, ActionKind.ChangeStatus, HookMatchRole.AsTarget, cond, null);
            }

            // 束缚(28)：正先制压制为 0
            if (statusId == StatusSlot.Bind)
            {
                MountStatusProj(state, u, tag, turns, ProjField.SkillPriority, ProjectionOp.ClampMax, 0, HookMatchRole.AsSource, null);
            }

            // 命中惩罚（仅作用于攻击技能，不误伤属性技能；HookRole=AsSource 严格限定攻击方自身）
            if (statusId == StatusSlot.Blind || statusId == StatusSlot.Confusion)
            {
                var atkSkillCond = MakeAttackSkillCond();
                int accMul = statusId == StatusSlot.Blind ? 50 : 20;
                MountStatusProj(state, u, tag, turns, ProjField.SessionAccuracyPct, ProjectionOp.MulPct, accMul, HookMatchRole.AsSource, atkSkillCond);
            }

            // 混乱(10)：使用攻击技能后 5% 几率受到 50 固定伤害（复用 After(UseSkill) Overlay）
            if (statusId == StatusSlot.Confusion)
            {
                MountStatusAfterHook(state, u, tag, turns, ActionKind.UseSkill, HookMatchRole.AsSource, MakeAttackSkillCond(), new List<IrStmt>
                {
                    new IrStmt
                    {
                        Op = "action",
                        ActionKind = ActionKind.ChangeHp,
                        TargetExpr = new IrExpr { Op = "var", VarName = "self" },
                        IntParam = (int)HpChangeKind.FixedDamage,
                        AmountExpr = new IrExpr { Op = "const", ConstValue = 50 },
                        ChanceExpr = new IrExpr { Op = "const", ConstValue = 5 },
                        Tag = "confusion_self_dmg"
                    }
                });
            }

            // 睡眠(8)：受到攻击技能命中后解除睡眠（复用 After(UseSkill) Overlay）
            if (statusId == StatusSlot.Sleep)
            {
                MountStatusAfterHook(state, u, tag, turns, ActionKind.UseSkill, HookMatchRole.AsTarget, MakeAttackHitCond(), new List<IrStmt>
                {
                    new IrStmt
                    {
                        Op = "action",
                        ActionKind = ActionKind.ChangeStatus,
                        TargetExpr = new IrExpr { Op = "var", VarName = "self" },
                        IntParam = (int)StatusOp.Cure,
                        AmountExpr = new IrExpr { Op = "const", ConstValue = StatusSlot.Sleep },
                        Tag = "sleep_wakeup"
                    }
                });
            }

            // 易燃(13)：受到火系攻击命中后进入烧伤（复用 After(UseSkill) Overlay）
            if (statusId == StatusSlot.Flammable)
            {
                var fireHitCond = new IrExpr
                {
                    Op = "binOp",
                    BinOp = "&&",
                    Left = MakeAttackHitCond(),
                    Right = new IrExpr
                    {
                        Op = "in",
                        Left = new IrExpr { Op = "const", ConstValue = ElementFire },
                        Right = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "currentSkill" }, PropName = "elements" }
                    }
                };
                MountStatusAfterHook(state, u, tag, turns, ActionKind.UseSkill, HookMatchRole.AsTarget, fireHitCond, new List<IrStmt>
                {
                    new IrStmt
                    {
                        Op = "action",
                        ActionKind = ActionKind.ChangeStatus,
                        TargetExpr = new IrExpr { Op = "var", VarName = "self" },
                        IntParam = (int)StatusOp.Inflict,
                        AmountExpr = new IrExpr { Op = "const", ConstValue = StatusSlot.Burn },
                        TurnsExpr = new IrExpr { Op = "randRange", Left = new IrExpr { Op = "const", ConstValue = 2 }, Right = new IrExpr { Op = "const", ConstValue = 3 } },
                        Tag = "flammable_burn"
                    }
                });
            }

            // 攻方伤害倍率（HookRole=AsSource 严格限定仅作用于攻击方自身，绝不串台守方）
            if (statusId == StatusSlot.Burn)
            {
                // 赛尔号烧伤：所有攻击技能（物攻与特攻）造成伤害减半
                MountStatusProj(state, u, tag, turns, ProjField.SessionDamage, ProjectionOp.MulPct, 50, HookMatchRole.AsSource, MakeAttackSkillCond());
            }
            if (statusId == StatusSlot.Rampage)
                MountStatusProj(state, u, tag, turns, ProjField.SessionDamage, ProjectionOp.MulPct, 200, HookMatchRole.AsSource, null);
            if (statusId == StatusSlot.WeakCurse)
                MountStatusProj(state, u, tag, turns, ProjField.SessionDamage, ProjectionOp.MulPct, 50, HookMatchRole.AsSource, null);
        }

        public static bool CheckBlindMustHitFail(UnitState attacker, SkillState skill, bool isMustHit, IRng rng)
        {
            if (!isMustHit || attacker == null || skill == null || skill.Category == SkillCategory.Status) return false;
            for (int i = 0; i < attacker.Statuses.Count; i++)
            {
                if (attacker.Statuses[i].StatusId == StatusSlot.Blind)
                    return rng != null && rng.RollPercent(50);
            }
            return false;
        }



        public static void OnOpponentSwitchedOut(BattleState state, int remainingSide)
        {
            if (state == null || remainingSide < 0 || remainingSide >= Side.Count) return;
            UnitState active = state.ActiveUnit(remainingSide);
            if (active == null || active.Statuses.Count == 0) return;
            for (int i = active.Statuses.Count - 1; i >= 0; i--)
            {
                if (active.Statuses[i].StatusId == StatusSlot.Drained)
                {
                    active.Statuses.RemoveAt(i);
                    OverlayEngine.StripByTag(state, active.Side, active, "status:" + StatusSlot.Drained);
                }
            }
        }

        public static bool BlocksAllOutgoingDamage(UnitState attacker)
        {
            if (attacker == null) return false;
            for (int i = 0; i < attacker.Statuses.Count; i++)
                if (attacker.Statuses[i].StatusId == StatusSlot.Submission) return true;
            return false;
        }

        public static double GetDefenderStatusDamageMul(UnitState defender)
        {
            if (defender == null || defender.Statuses.Count == 0) return 1.0;
            double mul = 1.0;
            for (int i = 0; i < defender.Statuses.Count; i++)
            {
                int sid = defender.Statuses[i].StatusId;
                if (sid == StatusSlot.Weaken)
                {
                    int r = defender.Statuses[i].RemainingTurns;
                    if (r == 1) mul *= 1.25;
                    else if (r == 2) mul *= 1.50;
                    else if (r == 3) mul *= 2.00;
                    else if (r == 4) mul *= 3.50;
                    else if (r > 4) mul *= 6.00;
                }
                else if (sid == StatusSlot.MountainGuard) mul *= 0.2;
                else if (sid == StatusSlot.FatalCurse) mul *= 1.5;
            }
            return mul;
        }

        public static void OnStatusExpired(BattleState state, UnitState u, int expiredSid, ExecContext ctx)
        {
            if (state == null || u == null || u.CurrentHp <= 0) return;

            if (expiredSid == StatusSlot.Bind)
            {
                int maxHp = RuleEngine.ProjectInt(state, u, ProjField.UnitMaxHp, StatKind.MaxHp, u.MaxHp, ctx);
                int amt = maxHp / 8;
                if (amt > 0) FireDot(state, u, HpChangeKind.WhiteTrueDamage, amt, "bind_expire", ctx);
                return;
            }

            int derived = -1;
            int stat1 = -1;
            int stat2 = -1;
            if (expiredSid == StatusSlot.Ice)
            {
                derived = StatusSlot.Frostbite;
                stat1 = (int)StatKind.Speed;
            }
            else if (expiredSid == StatusSlot.Ember)
            {
                derived = StatusSlot.Burn;
                stat1 = (int)StatKind.Hit;
            }
            else if (expiredSid == StatusSlot.Curse)
            {
                int pick = state.Rng != null ? state.Rng.NextInt(3) : 0;
                derived = pick == 0 ? StatusSlot.FlameCurse : (pick == 1 ? StatusSlot.FatalCurse : StatusSlot.WeakCurse);
            }
            else if (expiredSid == StatusSlot.Infection)
            {
                derived = StatusSlot.Poison;
                stat1 = (int)StatKind.Atk;
                stat2 = (int)StatKind.SpAtk;
            }

            if (derived >= 0)
            {
                ActionPipeline.Execute(state, new ActionRequest
                {
                    Kind = ActionKind.ChangeStatus,
                    SourceSide = Side.Other(u.Side),
                    SourceUnit = state.ActiveUnit(Side.Other(u.Side)),
                    TargetSide = u.Side,
                    TargetUnit = u,
                    IntParam = (int)StatusOp.Inflict,
                    Amount = derived,
                    IntParam2 = 2
                }, ctx, false);
            }
            if (stat1 >= 0)
            {
                ActionPipeline.Execute(state, new ActionRequest
                {
                    Kind = ActionKind.ChangeStage,
                    SourceSide = Side.Other(u.Side),
                    SourceUnit = state.ActiveUnit(Side.Other(u.Side)),
                    TargetSide = u.Side,
                    TargetUnit = u,
                    IntParam = (int)StageOp.Delta,
                    IntParam2 = stat1,
                    Amount = -1
                }, ctx, false);
            }
            if (stat2 >= 0)
            {
                ActionPipeline.Execute(state, new ActionRequest
                {
                    Kind = ActionKind.ChangeStage,
                    SourceSide = Side.Other(u.Side),
                    SourceUnit = state.ActiveUnit(Side.Other(u.Side)),
                    TargetSide = u.Side,
                    TargetUnit = u,
                    IntParam = (int)StageOp.Delta,
                    IntParam2 = stat2,
                    Amount = -1
                }, ctx, false);
            }
        }

        public static void AccumulateEndOfActionDot(BattleState state, UnitState u, ExecContext ctx)
        {
            if (state == null || u == null || u.CurrentHp <= 0 || u.Statuses.Count == 0) return;

            // 先拷贝异常 ID 快照，防止回调修改 Statuses 导致漏遍历，且每次循环前判存活
            var statusIds = new List<int>(u.Statuses.Count);
            for (int i = 0; i < u.Statuses.Count; i++) statusIds.Add(u.Statuses[i].StatusId);

            int maxHp = RuleEngine.ProjectInt(state, u, ProjField.UnitMaxHp, StatKind.MaxHp, u.MaxHp, ctx);
            int eighth = maxHp / 8;

            for (int i = 0; i < statusIds.Count; i++)
            {
                if (u.CurrentHp <= 0) break;
                int sid = statusIds[i];
                if (sid == StatusSlot.Poison || sid == StatusSlot.Burn ||
                    sid == StatusSlot.Frostbite || sid == StatusSlot.FlameCurse)
                {
                    if (eighth > 0) FireDot(state, u, HpChangeKind.WhiteTrueDamage, eighth, "status_dot:" + sid, ctx);
                }
                else if (sid == StatusSlot.Bleed)
                {
                    FireDot(state, u, HpChangeKind.WhiteTrueDamage, 80, "status_dot:16", ctx);
                }
                else if (sid == StatusSlot.Silence)
                {
                    if (eighth > 0) FireDot(state, u, HpChangeKind.FixedDamage, eighth, "status_dot:30", ctx);
                }
                else if (sid == StatusSlot.Drain || sid == StatusSlot.Drained)
                {
                    if (eighth <= 0) continue;
                    ActionRecord r = FireDot(state, u, HpChangeKind.WhiteTrueDamage, eighth, "drain_dot", ctx);
                    // 仅在非缓冲期（Phase 6 兜底）立刻按实扣回血；Step 6 缓冲期交由 Step 7 实扣后精确回血
                    bool isBuffering = state.Session != null && state.Session.IsBufferingDamage;
                    UnitState opp = state.ActiveUnit(Side.Other(u.Side));
                    if (!isBuffering && r.ActualDelta > 0 && opp != null && opp.CurrentHp > 0)
                    {
                        ActionPipeline.Execute(state, new ActionRequest
                        {
                            Kind = ActionKind.ChangeHp,
                            SourceSide = opp.Side,
                            SourceUnit = opp,
                            TargetSide = opp.Side,
                            TargetUnit = opp,
                            IntParam = (int)HpChangeKind.Heal,
                            Amount = r.ActualDelta,
                            Tag = "drain_dot_heal"
                        }, ctx, false);
                    }
                }
            }
        }

        private static IrExpr MakeAttackSkillCond()
        {
            return new IrExpr
            {
                Op = "binOp",
                BinOp = "!=",
                Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "currentSkill" }, PropName = "category" },
                Right = new IrExpr { Op = "const", ConstValue = (int)SkillCategory.Status }
            };
        }

        private static IrExpr MakeAttackHitCond()
        {
            var hitAndValid = new IrExpr
            {
                Op = "binOp",
                BinOp = "&&",
                Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "result" }, PropName = "isHit" },
                Right = new IrExpr
                {
                    Op = "not",
                    Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "result" }, PropName = "skillInvalidated" }
                }
            };
            return new IrExpr
            {
                Op = "binOp",
                BinOp = "&&",
                Left = hitAndValid,
                Right = MakeAttackSkillCond()
            };
        }

        private static int ParseBoundStatusId(string tag)
        {
            if (string.IsNullOrEmpty(tag) || !tag.StartsWith("status:", StringComparison.Ordinal)) return -1;
            int sid;
            return int.TryParse(tag.Substring(7), out sid) ? sid : -1;
        }

        private static void MountStatusAfterHook(
            BattleState state,
            UnitState u,
            string tag,
            int turns,
            ActionKind act,
            HookMatchRole role,
            IrExpr cond,
            List<IrStmt> onSuccess)
        {
            var tags = new List<string>();
            tags.Add(tag);
            tags.Add("status");
            OverlayEngine.Mount(state, new Overlay
            {
                Scope = OverlayScope.Unit,
                OwnerSide = u.Side,
                OwnerUnitInstanceId = u.InstanceId,
                RemainingTurns = null,
                BoundStatusId = ParseBoundStatusId(tag),
                RemoveOnLeave = true,
                Kind = OverlayKind.ActionHook,
                HookPhase = HookPhase.After,
                HookRole = role,
                HookAction = act,
                CancelAction = false,
                Layer = PriorityLayer.L1_Normal,
                ActiveCond = cond,
                OnSuccess = onSuccess,
                Tags = tags
            });
        }

        private static void MountStatusHook(
            BattleState state,
            UnitState u,
            string tag,
            int turns,
            ActionKind act,
            HookMatchRole role,
            IrExpr cond,
            string extraTag,
            int chancePct = 100)
        {
            var tags = new List<string>();
            tags.Add(tag);
            tags.Add("status");
            if (!string.IsNullOrEmpty(extraTag)) tags.Add(extraTag);
            OverlayEngine.Mount(state, new Overlay
            {
                Scope = OverlayScope.Unit,
                OwnerSide = u.Side,
                OwnerUnitInstanceId = u.InstanceId,
                RemainingTurns = null,
                BoundStatusId = ParseBoundStatusId(tag),
                RemoveOnLeave = true,
                Kind = OverlayKind.ActionHook,
                HookPhase = HookPhase.Before,
                HookRole = role,
                HookAction = act,
                CancelAction = true,
                Layer = PriorityLayer.L1_Normal,
                ChanceExpr = chancePct < 100 ? new IrExpr { Op = "const", ConstValue = chancePct } : null,
                ActiveCond = cond,
                Tags = tags
            });
        }

        private static void MountStatusProj(
            BattleState state,
            UnitState u,
            string tag,
            int turns,
            ProjField field,
            ProjectionOp op,
            int val,
            HookMatchRole role,
            IrExpr cond)
        {
            var tags = new List<string>();
            tags.Add(tag);
            tags.Add("status");
            OverlayEngine.Mount(state, new Overlay
            {
                Scope = OverlayScope.Unit,
                OwnerSide = u.Side,
                OwnerUnitInstanceId = u.InstanceId,
                RemainingTurns = null,
                BoundStatusId = ParseBoundStatusId(tag),
                RemoveOnLeave = true,
                Kind = OverlayKind.Projection,
                HookRole = role,
                ProjField = field,
                ProjOp = op,
                ProjValueExpr = new IrExpr { Op = "const", ConstValue = val },
                Layer = PriorityLayer.L1_Normal,
                ActiveCond = cond,
                Tags = tags
            });
        }

        private static ActionRecord FireDot(BattleState state, UnitState target, HpChangeKind kind, int amount, string tag, ExecContext ctx)
        {
            return ActionPipeline.Execute(state, new ActionRequest
            {
                Kind = ActionKind.ChangeHp,
                ActionLayer = PriorityLayer.L1_Normal,
                SourceSide = -1,
                SourceUnit = null,
                TargetSide = target.Side,
                TargetUnit = target,
                IntParam = (int)kind,
                Amount = amount,
                Tag = tag
            }, ctx, false);
        }
    }
}
