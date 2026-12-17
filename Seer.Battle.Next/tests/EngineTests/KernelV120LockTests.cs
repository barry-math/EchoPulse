using System;
using System.Collections.Generic;
using Seer.Battle.Next.Buffs;
using Seer.Battle.Next.Combat;
using Seer.Battle.Next.Core;
using Seer.Battle.Next.Domain;
using Seer.Battle.Next.Events;
using Seer.Battle.Next.Ledger;
using Seer.Battle.Next.Rules;

/// <summary>
/// Core regression cases.
/// </summary>
public static class KernelV120LockTests
{
    private sealed class DualElementTypeChart : IV3TypeChart
    {
        public int GetMultiplierPct(int atkElem, int defElem)
        {
            if (atkElem == 99 && defElem == 5) return 200;
            if (atkElem == 88 && defElem == 5) return 0;
            return 100;
        }

        public int[] GetBaseElements(int elementId)
        {
            if (elementId == 100)
            {
                var arr = new int[2];
                arr[0] = 1;
                arr[1] = 2;
                return arr;
            }
            var single = new int[1];
            single[0] = elementId;
            return single;
        }
    }

    private sealed class SequenceRng : IRng
    {
        private readonly Queue<int> _nextInts = new Queue<int>();
        private readonly Queue<bool> _rolls = new Queue<bool>();
        private readonly int _defaultInt;
        private readonly bool _defaultRoll;

        public SequenceRng(int defaultInt = 0, bool defaultRoll = true)
        {
            _defaultInt = defaultInt;
            _defaultRoll = defaultRoll;
        }

        public SequenceRng EnqueueInt(int v) { _nextInts.Enqueue(v); return this; }
        public SequenceRng EnqueueRoll(bool b) { _rolls.Enqueue(b); return this; }

        public int NextInt(int maxExclusive)
        {
            int v = _nextInts.Count > 0 ? _nextInts.Dequeue() : _defaultInt;
            if (maxExclusive <= 0) return 0;
            if (v < 0) v = 0;
            if (v >= maxExclusive) v = maxExclusive - 1;
            return v;
        }

        public bool RollPercent(int chancePct)
        {
            if (chancePct >= 100) return true;
            if (chancePct <= 0) return false;
            return _rolls.Count > 0 ? _rolls.Dequeue() : _defaultRoll;
        }
    }

    private static UnitState MakeUnit(int side, int instId, int petId, int hp, int spd, int elemId = 5)
    {
        var u = new UnitState
        {
            InstanceId = instId,
            CatchTime = instId,
            PetId = petId,
            Side = side,
            CurrentHp = hp,
            MaxHp = hp,
            BaseElementId = elemId
        };
        for (int i = 0; i < u.BaseStats.Length; i++) u.BaseStats[i] = 200;
        u.BaseStats[(int)StatKind.Speed] = spd;
        u.BaseStats[(int)StatKind.MaxHp] = hp;
        return u;
    }

    private static SkillState MakeSkill(int id, SkillCategory cat, int power, int elemId = 5, int effId = 0, bool guaranteed = false)
    {
        var sk = new SkillState
        {
            Id = id,
            Category = cat,
            Power = power,
            ElementId = elemId,
            BaseAccuracyPct = 100,
            MaxPp = 10,
            CurrentPp = 10,
            IsGuaranteedHit = guaranteed
        };
        if (effId > 0) sk.Effects.Add(new SkillEffectBinding { EffectId = effId });
        return sk;
    }

    private static BattleState MakeBattle(UnitState self, UnitState opp, RuleBook rules = null, IRng rng = null)
    {
        var s = new BattleState
        {
            Turn = 1,
            Rules = rules ?? new RuleBook(),
            TypeChart = new DualElementTypeChart(),
            Rng = rng ?? new SequenceRng(0, true)
        };
        s.Teams[Side.Self] = new TeamState { Side = Side.Self, ActiveIndex = 0 };
        s.Teams[Side.Self].Units.Add(self);
        s.Teams[Side.Opp] = new TeamState { Side = Side.Opp, ActiveIndex = 0 };
        s.Teams[Side.Opp].Units.Add(opp);
        return s;
    }

    public static void Run(Action<string, bool, string> check)
    {
        Test01_Step6BufferedElementDamageIndependent(check);
        Test02_WhiteTrueDamageVsStatusDotSplit(check);
        Test03_BaseCritRateExactOneSixteenth(check);
        Test04_RemoveAllUngroundedMinOneClamps(check);
        Test05_DualTypeSingleTypeStab(check);
        Test06_DodgeIndependentAfterHitStageRoll(check);
        Test07_UnspecifiedStatusTurnsRandom2To3(check);
        Test08_SubmissionNeverBlocksAnyHeal(check);
        Test09_HitStageMultiplierFormula(check);

        Test11_MarkChargesLifecycleAndDisplay(check);
    }

    // 1. Step 6 缓冲属性伤独立通道：不吃暴击抗性、不污染 ActualRedDamage、仅过普通护盾不过护罩
    private static void Test01_Step6BufferedElementDamageIndependent(Action<string, bool, string> check)
    {
        var rules = new RuleBook();
        rules.RegisterEffectRule(91001, new IrRule
            {
                RuleId = "v120_elem_buf",
                Source = RuleSource.Skill,
                Timing = RuleTiming.OnActionHit,
                Body = new List<IrStmt>
                {
                    new IrStmt
                    {
                        Op = "action",
                        ActionKind = ActionKind.ChangeHp,
                        TargetExpr = new IrExpr { Op = "var", VarName = "opp" },
                        IntParam = (int)HpChangeKind.ElementDamage,
                        ElementExpr = new IrExpr { Op = "const", ConstValue = 99 }, // 99 vs 5 => 200%
                        AmountExpr = new IrExpr { Op = "const", ConstValue = 100 }
                    }
                }
            });

        var self = MakeUnit(Side.Self, 1, 1001, 1000, 300, 5);
        var opp = MakeUnit(Side.Opp, 2, 1002, 1000, 200, 5);
        opp.Resistance = new ResistanceProfile { Enabled = true, CritResistPct = 50 };
        opp.Barrier = 300;
        var sk = MakeSkill(91001, SkillCategory.Physical, 100, 5, 91001);
        self.Skills.Add(sk);

        var s = MakeBattle(self, opp, rules, new SequenceRng(19, true)); // randPct = 217+19 = 236
        s.ForceCritMode = 1; // 主红伤必定暴击

        int elemActual = -1;
        int redActual = -1;
        int totalDealt = -1;

        ActionRecord useRec = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.UseSkill,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            Skill = sk
        }, new ExecContext(Side.Self, self, opp), false);

        ActionRecord elemRec = null;
        ActionRecord redRec = null;
        for (int i = 0; i < s.History.Count; i++)
        {
            ActionRecord r = s.History[i];
            if (r.Kind == ActionKind.ChangeHp && r.TargetUnit == opp)
            {
                if (r.IntParam == (int)HpChangeKind.ElementDamage) elemRec = r;
                else if (r.IntParam == (int)HpChangeKind.RedDamage) redRec = r;
            }
        }
        redActual = redRec != null ? redRec.ActualDelta : -1;
        elemActual = elemRec != null ? elemRec.ActualDelta : -1;
        totalDealt = 1000 - opp.CurrentHp;

        bool ok = elemRec != null && elemRec.SettledAmount == 200 && elemActual == 200
            && redRec != null && useRec.ActualDelta == redActual
            && totalDealt == redActual + 200
            && opp.Barrier == 300;
        check("v120_01_step6_element_damage_independent", ok,
            "elemSettled=" + (elemRec != null ? elemRec.SettledAmount : -1)
            + ",elemActual=" + elemActual + ",redActual=" + redActual
            + ",useDelta=" + useRec.ActualDelta + ",barrier=" + opp.Barrier);
    }

    // 2. 白字真伤 vs 异常 DoT 彻底拆轨（M2-10）：保留攻方来源/穿透层/allow_mutual_death、计入造成伤害、不被寄生回血误吞
    private static void Test02_WhiteTrueDamageVsStatusDotSplit(Action<string, bool, string> check)
    {
        var rules = new RuleBook();
        rules.RegisterEffectRule(91002, new IrRule
            {
                RuleId = "v120_skill_white",
                Source = RuleSource.Skill,
                Timing = RuleTiming.OnActionHit,
                Body = new List<IrStmt>
                {
                    new IrStmt
                    {
                        Op = "action",
                        ActionKind = ActionKind.ChangeHp,
                        ActionLayer = PriorityLayer.L2_Pierce,
                        TargetExpr = new IrExpr { Op = "var", VarName = "opp" },
                        IntParam = (int)HpChangeKind.WhiteTrueDamage,
                        AmountExpr = new IrExpr { Op = "const", ConstValue = 300 },
                        Tag = "allow_mutual_death"
                    }
                }
            });

        var self = MakeUnit(Side.Self, 1, 1001, 1000, 300, 5);
        self.CurrentHp = 400; // 便于观测寄生回血：只应回 opp.MaxHp/8 = 100，绝不把技能 300 白伤吞进寄生回血
        var opp = MakeUnit(Side.Opp, 2, 1002, 800, 200, 5);
        opp.CurrentHp = 350;
        opp.Statuses.Add(new StatusEntry { StatusId = StatusSlot.Drain, RemainingTurns = 2 }); // DoT = 800/8 = 100

        var sk = MakeSkill(91002, SkillCategory.Status, 0, 5, 91002);
        self.Skills.Add(sk);

        var s = MakeBattle(self, opp, rules);
        // 守方挂 L1_Normal 免死，应被技能白伤的 L2_Pierce 击穿
        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v120_test_endure",
            OwnerSide = Side.Opp,
            CasterSide = Side.Opp,
            OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookSlot = HookSlot.LethalGuard,
            HookRole = HookMatchRole.AsTarget,
            HookAction = ActionKind.ChangeHp,
            CancelAction = true,
            RemainingTurns = 1
        });

        bool onKillFired = false;
        rules.RegisterSoulRule(77702, new IrRule
            {
                RuleId = "v120_on_kill_check",
                Source = RuleSource.Soul,
                Timing = RuleTiming.OnKill,
                Body = new List<IrStmt>
                {
                    new IrStmt
                    {
                        Op = "action",
                        ActionKind = ActionKind.ChangeStage,
                        TargetExpr = new IrExpr { Op = "var", VarName = "self" },
                        IntParam = (int)StageOp.Delta,
                        IntParam2 = (int)StatKind.Atk,
                        AmountExpr = new IrExpr { Op = "const", ConstValue = 1 }
                    }
                }
            });
        self.SoulId = 77702;

        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.UseSkill,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            Skill = sk
        }, new ExecContext(Side.Self, self, opp), false);

        onKillFired = self.Stages[(int)StatKind.Atk] == 1;
        ActionRecord skillWhiteRec = null;
        ActionRecord dotWhiteRec = null;
        for (int i = 0; i < s.History.Count; i++)
        {
            ActionRecord r = s.History[i];
            if (r.Kind == ActionKind.ChangeHp && r.TargetUnit == opp && r.IntParam == (int)HpChangeKind.WhiteTrueDamage)
            {
                if (r.Tag == "allow_mutual_death") skillWhiteRec = r;
                else if (r.Tag == "status_dot_white") dotWhiteRec = r;
            }
        }

        // opp 初始 350 HP：技能白伤 300 先扣 300（剩 50），寄生白伤 100 再实扣 50 -> opp 阵亡（0 HP）
        // 寄生回血只能按寄生实扣 50 回复（self: 400 -> 450），绝不把技能 300 白伤吞进回血！
        bool ok = opp.CurrentHp == 0
            && onKillFired
            && skillWhiteRec != null && skillWhiteRec.SourceUnit == self && skillWhiteRec.ActualDelta == 300
            && dotWhiteRec != null && dotWhiteRec.SourceUnit == null && dotWhiteRec.ActualDelta == 50
            && self.CurrentHp == 450;
        check("v120_02_white_true_damage_split_from_dot", ok,
            "oppHp=" + opp.CurrentHp + ",onKill=" + onKillFired + ",selfHp=" + self.CurrentHp
            + ",skillWhite=" + (skillWhiteRec != null ? skillWhiteRec.ActualDelta : -1)
            + ",dotWhite=" + (dotWhiteRec != null ? dotWhiteRec.ActualDelta : -1));
    }

    // 3. 基础暴击率精确 1/16（M2-03）：625/10000，支持加算与倍率投影
    private static void Test03_BaseCritRateExactOneSixteenth(Action<string, bool, string> check)
    {
        var defaultSes = new AttackSession();
        bool defaultExact = defaultSes.CritRateBps == 625;

        var self = MakeUnit(Side.Self, 1, 1001, 1000, 300, 5);
        var opp = MakeUnit(Side.Opp, 2, 1002, 1000, 200, 5);
        var sk = MakeSkill(91003, SkillCategory.Physical, 80, 5);
        self.Skills.Add(sk);

        // NextInt(10000) == 624 => 暴击；NextInt(10000) == 625 => 不暴击
        var sCrit = MakeBattle(self, opp, null, new SequenceRng(0, true).EnqueueInt(624).EnqueueInt(19));
        ActionRecord r1 = ActionPipeline.Execute(sCrit, new ActionRequest
        {
            Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp, Skill = sk
        }, new ExecContext(Side.Self, self, opp), false);

        var sNoCrit = MakeBattle(self, opp, null, new SequenceRng(0, true).EnqueueInt(625).EnqueueInt(19));
        ActionRecord r2 = ActionPipeline.Execute(sNoCrit, new ActionRequest
        {
            Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp, Skill = sk
        }, new ExecContext(Side.Self, self, opp), false);

        // 加算 +10% => 1625 bps；1624 暴击，1625 不暴击
        var sAdd = MakeBattle(self, opp, null, new SequenceRng(0, true).EnqueueInt(1624).EnqueueInt(19));
        OverlayEngine.Mount(sAdd, new Overlay
        {
            SourceKey = "v120_crit_add10",
            OwnerSide = Side.Self, CasterSide = Side.Self, OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.Projection, HookRole = HookMatchRole.AsSource,
            ProjField = ProjField.SessionCritRatePct, ProjOp = ProjectionOp.Add,
            ProjValueExpr = new IrExpr { Op = "const", ConstValue = 10 },
            RemainingTurns = 2
        });
        int projectedBps = RuleEngine.ProjectCritRateBps(sAdd, self, AttackSession.DefaultCritRateBps, new ExecContext(Side.Self, self, opp), opp);
        ActionRecord r3 = ActionPipeline.Execute(sAdd, new ActionRequest
        {
            Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp, Skill = sk
        }, new ExecContext(Side.Self, self, opp), false);

        bool ok = defaultExact && r1.CritFlag && !r2.CritFlag && projectedBps == 1625 && r3.CritFlag;
        check("v120_03_base_crit_rate_exact_1_16", ok,
            "defaultBps=" + defaultSes.CritRateBps + ",r1Crit=" + r1.CritFlag + ",r2Crit=" + r2.CritFlag
            + ",addBps=" + projectedBps + ",r3Crit=" + r3.CritFlag);
    }

    // 4. 全局移除无中生有的“保底 1 点”加戏（M2-01 / M2-11 / M3-05 / M3-12 / M6-03）且抗性不硬钳 35%
    private static void Test04_RemoveAllUngroundedMinOneClamps(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 1, 1001, 1000, 300, 5);
        var opp = MakeUnit(Side.Opp, 2, 1002, 1000, 200, 5);
        var sk = MakeSkill(91004, SkillCategory.Physical, 100, 88);
        var s = MakeBattle(self, opp);
        var ctx = new ExecContext(Side.Self, self, opp);

        // (a) 红伤公式 0 倍克制 => 0（不保底 1）
        int zeroMulDmg = DamageMath.Compute(s, self, opp, sk, 88, 0, false, ctx);

        // (b) 2018 伤害抗性：1 点固伤遇 50% 固伤抗性 => 0（不保底 1）；100 点固伤遇 60% 固伤抗性 => 40（不硬钳 35%）
        opp.Resistance = new ResistanceProfile { Enabled = true, FixedDamageResistPct = 50 };
        ActionRecord rSmallResist = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp,
            IntParam = (int)HpChangeKind.FixedDamage, Amount = 1
        }, ctx, false);
        opp.Resistance.FixedDamageResistPct = 60;
        ActionRecord rHighResist = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp,
            IntParam = (int)HpChangeKind.FixedDamage, Amount = 100
        }, ctx, false);

        // (c) 束缚到期扣血（MaxHp = 4 => 4/8 = 0，不保底 1）
        var tiny = MakeUnit(Side.Opp, 3, 1003, 4, 100, 5);
        var sTiny = MakeBattle(self, tiny);
        StatusRules.OnStatusExpired(sTiny, tiny, StatusSlot.Bind, new ExecContext(Side.Opp, tiny, self));
        int tinyAfterBind = tiny.CurrentHp;

        // (d) 异常 DoT（MaxHp = 4 => 4/8 = 0，不保底 1）
        tiny.Statuses.Add(new StatusEntry { StatusId = StatusSlot.Poison, RemainingTurns = 2 });
        StatusRules.AccumulateEndOfActionDot(sTiny, tiny, new ExecContext(Side.Opp, tiny, self));
        int tinyAfterDot = tiny.CurrentHp;

        // (e) 药剂百分比回血（MaxHp = 10，5% => 0，不保底 1）
        var tinyHeal = MakeUnit(Side.Self, 4, 1004, 10, 100, 5);
        tinyHeal.CurrentHp = 5;
        var sHeal = MakeBattle(tinyHeal, opp);
        sHeal.Teams[Side.Self].Items.Add(new BattleItemSlot { ItemId = 9901, Kind = BattleItemKind.HealPercent, Amount = 5, Count = 1 });
        TurnClock.FireUseItem(sHeal, Side.Self, new BattleItemCommand { ItemId = 9901 });

        bool ok = zeroMulDmg == 0
            && rSmallResist.SettledAmount == 0 && rSmallResist.ActualDelta == 0
            && rHighResist.SettledAmount == 40 && rHighResist.ActualDelta == 40
            && tinyAfterBind == 4
            && tinyAfterDot == 4
            && tinyHeal.CurrentHp == 5;
        check("v120_04_remove_ungrounded_min1_and_35cap", ok,
            "zeroMul=" + zeroMulDmg + ",smallRes=" + rSmallResist.SettledAmount + ",highRes=" + rHighResist.SettledAmount
            + ",bindHp=" + tinyAfterBind + ",dotHp=" + tinyAfterDot + ",itemHealHp=" + tinyHeal.CurrentHp);
    }

    // 5. 双属性精灵单属性本系 1.5 倍（M2-02）
    private static void Test05_DualTypeSingleTypeStab(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 1, 1001, 1000, 300, 100); // 双属性 100 = [1, 2]
        var opp = MakeUnit(Side.Opp, 2, 1002, 1000, 200, 5);
        var s = MakeBattle(self, opp, null, new SequenceRng(19, true));
        var ctx = new ExecContext(Side.Self, self, opp);

        var skBase1 = MakeSkill(91011, SkillCategory.Physical, 100, 1);
        var skBase2 = MakeSkill(91012, SkillCategory.Physical, 100, 2);
        var skOther = MakeSkill(91013, SkillCategory.Physical, 100, 3);
        var skDual = MakeSkill(91014, SkillCategory.Physical, 100, 100);

        int d1 = DamageMath.Compute(s, self, opp, skBase1, 1, 100, false, ctx);
        int d2 = DamageMath.Compute(s, self, opp, skBase2, 2, 100, false, ctx);
        int dOther = DamageMath.Compute(s, self, opp, skOther, 3, 100, false, ctx);
        int dDual = DamageMath.Compute(s, self, opp, skDual, 100, 100, false, ctx);

        bool ok = d1 == dDual && d2 == dDual && d1 > dOther && dOther > 0;
        check("v120_05_dual_type_single_type_stab", ok,
            "d1=" + d1 + ",d2=" + d2 + ",dDual=" + dDual + ",dOther=" + dOther);
    }

    // 6. 闪避率位于命中等级掷骰之后独立结算（M2-17）
    private static void Test06_DodgeIndependentAfterHitStageRoll(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 1, 1001, 1000, 300, 5);
        var opp = MakeUnit(Side.Opp, 2, 1002, 1000, 200, 5);
        self.Stages[(int)StatKind.Hit] = 6; // +6 命中等级（4.0x），命中掷骰必过
        var sk = MakeSkill(91006, SkillCategory.Physical, 80, 5);
        self.Skills.Add(sk);

        // Case A: +6 命中等级面对 50% 闪避，闪避 roll 成功 => 依然闪避
        var sA = MakeBattle(self, opp, null, new SequenceRng(0, true).EnqueueRoll(true));
        OverlayEngine.Mount(sA, new Overlay
        {
            SourceKey = "v120_dodge50",
            OwnerSide = Side.Opp, CasterSide = Side.Opp, OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before,
            HookSlot = HookSlot.Dodge, HookRole = HookMatchRole.AsTarget,
            HookAction = ActionKind.UseSkill, CancelAction = true,
            ChanceExpr = new IrExpr { Op = "const", ConstValue = 50 },
            RemainingTurns = 2, RemainingCharges = 1
        });
        ActionRecord rA = ActionPipeline.Execute(sA, new ActionRequest
        {
            Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp, Skill = sk
        }, new ExecContext(Side.Self, self, opp), false);

        // Case B: 命中率掷骰先未过（50% 命中 roll=false）=> 直接 MISS，且不白耗守方闪避次数
        self.Stages[(int)StatKind.Hit] = 0;
        sk.BaseAccuracyPct = 50;
        var sB = MakeBattle(self, opp, null, new SequenceRng(0, false));
        var ovDodgeB = new Overlay
        {
            SourceKey = "v120_dodge_keep",
            OwnerSide = Side.Opp, CasterSide = Side.Opp, OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before,
            HookSlot = HookSlot.Dodge, HookRole = HookMatchRole.AsTarget,
            HookAction = ActionKind.UseSkill, CancelAction = true,
            RemainingTurns = 2, RemainingCharges = 1
        };
        OverlayEngine.Mount(sB, ovDodgeB);
        ActionRecord rB = ActionPipeline.Execute(sB, new ActionRequest
        {
            Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp, Skill = sk
        }, new ExecContext(Side.Self, self, opp), false);

        // Case C: 必中仍按 L2_Pierce 穿透 L1_Normal 闪避
        var skMust = MakeSkill(91007, SkillCategory.Physical, 80, 5, 0, true);
        self.Skills.Add(skMust);
        var sC = MakeBattle(self, opp, null, new SequenceRng(0, true));
        OverlayEngine.Mount(sC, new Overlay
        {
            SourceKey = "v120_dodge_pierced",
            OwnerSide = Side.Opp, CasterSide = Side.Opp, OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before,
            HookSlot = HookSlot.Dodge, HookRole = HookMatchRole.AsTarget,
            HookAction = ActionKind.UseSkill, CancelAction = true,
            RemainingTurns = 2, RemainingCharges = 1
        });
        ActionRecord rC = ActionPipeline.Execute(sC, new ActionRequest
        {
            Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp, Skill = skMust
        }, new ExecContext(Side.Self, self, opp), false);

        bool ok = !rA.HitFlag && !rB.HitFlag && ovDodgeB.RemainingCharges == 1 && rC.HitFlag;
        check("v120_06_dodge_independent_after_hit_stage", ok,
            "rAHit=" + rA.HitFlag + ",rBHit=" + rB.HitFlag + ",dodgeBCharges=" + ovDodgeB.RemainingCharges + ",rCHit=" + rC.HitFlag);
    }

    // 7. 未标回合数异常默认随机 2~3 回合（M3-11）
    private static void Test07_UnspecifiedStatusTurnsRandom2To3(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 1, 1001, 1000, 300, 5);
        var opp = MakeUnit(Side.Opp, 2, 1002, 1000, 200, 5);
        var rng = new SequenceRng(0, true).EnqueueInt(0).EnqueueInt(1); // 第一次 2+0=2，第二次 2+1=3
        var s = MakeBattle(self, opp, null, rng);
        var ctx = new ExecContext(Side.Self, self, opp);

        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeStatus, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp,
            IntParam = (int)StatusOp.Inflict, Amount = StatusSlot.Burn, IntParam2 = 0
        }, ctx, false);

        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeStatus, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp,
            IntParam = (int)StatusOp.Inflict, Amount = StatusSlot.Poison, IntParam2 = 0
        }, ctx, false);

        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeStatus, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp,
            IntParam = (int)StatusOp.Inflict, Amount = StatusSlot.Frostbite, IntParam2 = 4
        }, ctx, false);

        int burnT = 0, poisonT = 0, frostT = 0;
        for (int i = 0; i < opp.Statuses.Count; i++)
        {
            if (opp.Statuses[i].StatusId == StatusSlot.Burn) burnT = opp.Statuses[i].RemainingTurns;
            else if (opp.Statuses[i].StatusId == StatusSlot.Poison) poisonT = opp.Statuses[i].RemainingTurns;
            else if (opp.Statuses[i].StatusId == StatusSlot.Frostbite) frostT = opp.Statuses[i].RemainingTurns;
        }

        bool ok = burnT == 2 && poisonT == 3 && frostT == 4;
        check("v120_07_unspecified_status_turns_random_2_to_3", ok,
            "burn=" + burnT + ",poison=" + poisonT + ",frost=" + frostT);
    }

    // 8. 臣服绝不拦截任何回血（M3-04）
    private static void Test08_SubmissionNeverBlocksAnyHeal(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 1, 1001, 1000, 300, 5);
        self.CurrentHp = 400;
        var opp = MakeUnit(Side.Opp, 2, 1002, 1000, 200, 5);
        var s = MakeBattle(self, opp);
        var ctx = new ExecContext(Side.Self, self, opp);

        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeStatus, SourceSide = Side.Opp, SourceUnit = opp,
            TargetSide = Side.Self, TargetUnit = self,
            IntParam = (int)StatusOp.Inflict, Amount = StatusSlot.Submission, IntParam2 = 2
        }, ctx, false);

        // 伤害应被臣服拦截
        ActionRecord dmgRec = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp,
            IntParam = (int)HpChangeKind.FixedDamage, Amount = 150
        }, ctx, false);

        // 普通回血（Heal）不被拦截
        ActionRecord healRec = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Self, TargetUnit = self,
            IntParam = (int)HpChangeKind.Heal, Amount = 120
        }, ctx, false);

        // 药剂回血（ItemHeal）不被拦截
        ActionRecord itemHealRec = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Self, TargetUnit = self,
            IntParam = (int)HpChangeKind.ItemHeal, Amount = 200
        }, ctx, false);

        bool ok = !dmgRec.Success && opp.CurrentHp == 1000
            && healRec.Success && healRec.ActualDelta == 120
            && itemHealRec.Success && itemHealRec.ActualDelta == 200
            && self.CurrentHp == 720;
        check("v120_08_submission_never_blocks_any_heal", ok,
            "dmgOk=" + dmgRec.Success + ",healDelta=" + healRec.ActualDelta + ",itemDelta=" + itemHealRec.ActualDelta + ",selfHp=" + self.CurrentHp);
    }

    // 9. 命中能力等级倍率公式（M4-03）
    private static void Test09_HitStageMultiplierFormula(Action<string, bool, string> check)
    {
        bool ok = Math.Abs(DamageMath.GetHitStageMultiplier(6) - 4.0) < 1e-9
            && Math.Abs(DamageMath.GetHitStageMultiplier(3) - 2.5) < 1e-9
            && Math.Abs(DamageMath.GetHitStageMultiplier(1) - 1.5) < 1e-9
            && Math.Abs(DamageMath.GetHitStageMultiplier(0) - 1.0) < 1e-9
            && Math.Abs(DamageMath.GetHitStageMultiplier(-1) - 0.85) < 1e-9
            && Math.Abs(DamageMath.GetHitStageMultiplier(-2) - 0.70) < 1e-9
            && Math.Abs(DamageMath.GetHitStageMultiplier(-3) - 0.55) < 1e-9
            && Math.Abs(DamageMath.GetHitStageMultiplier(-4) - 0.45) < 1e-9
            && Math.Abs(DamageMath.GetHitStageMultiplier(-5) - 0.35) < 1e-9
            && Math.Abs(DamageMath.GetHitStageMultiplier(-6) - 0.25) < 1e-9;
        check("v120_09_hit_stage_multiplier_formula", ok,
            "p6=" + DamageMath.GetHitStageMultiplier(6) + ",m1=" + DamageMath.GetHitStageMultiplier(-1) + ",m6=" + DamageMath.GetHitStageMultiplier(-6));
    }

    // 10. 先致死保护不篡改伤害值（M5-01）

    // 11. 专属印记补齐第三可选生命周期「次数」（M6-17）
    private static void Test11_MarkChargesLifecycleAndDisplay(Action<string, bool, string> check)
    {
        var rules = new RuleBook();
        rules.RegisterMarkDef(new MarkDef
        {
            Key = "v120_charged_mark",
            Scope = OverlayScope.Unit,
            MaxStacks = 3,
            MaxTurns = 5,
            MaxCharges = 2,
            Rules = new List<IrRule>
            {
                new IrRule
                {
                    RuleId = "mount_derived",
                    Source = RuleSource.Mark,
                    Body = new List<IrStmt>
                    {
                        new IrStmt
                        {
                            Op = "action",
                            ActionKind = ActionKind.ChangeOverlay,
                            TargetExpr = new IrExpr { Op = "var", VarName = "self" },
                            IntParam = (int)OverlayOp.Mount,
                            OverlaySpec = new IrOverlaySpec
                            {
                                Scope = OverlayScope.Unit,
                                Kind = OverlayKind.Projection,
                                ProjField = ProjField.UnitStat,
                                ProjStat = StatKind.Atk,
                                ProjOp = ProjectionOp.Add,
                                ProjValueExpr = new IrExpr { Op = "const", ConstValue = 50 },
                                Tags = new List<string> { "v120_mark_derived" }
                            }
                        }
                    }
                }
            }
        });

        var self = MakeUnit(Side.Self, 1, 1001, 1000, 300, 5);
        var opp = MakeUnit(Side.Opp, 2, 1002, 1000, 200, 5);
        var s = MakeBattle(self, opp, rules);
        var ctx = new ExecContext(Side.Self, self, opp);

        // 挂载带 MaxCharges=2 的印记
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeMark, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Self, TargetUnit = self,
            IntParam = (int)MarkOp.AddStacks, Amount = 1, Tag = "v120_charged_mark"
        }, ctx, false);

        int c0 = RuleEngine.ToInt(RuleEngine.Eval(s, new IrExpr
        {
            Op = "markCharges",
            Source = new IrExpr { Op = "var", VarName = "self" },
            KeyExpr = new IrExpr { Op = "const", ConstValue = "v120_charged_mark" }
        }, ctx));
        int ovCount0 = s.Overlays.Count;

        // 消耗 1 次 -> 剩余 1 次，印记与衍生叠加层仍在
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeMark, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Self, TargetUnit = self,
            IntParam = (int)MarkOp.AddCharges, Amount = -1, Tag = "v120_charged_mark"
        }, ctx, false);
        int c1 = MarkEngine.QueryCharges(s, self, "v120_charged_mark");
        int ovCount1 = s.Overlays.Count;

        // 再消耗 1 次 -> 归零移除并连带卸载衍生叠加层
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeMark, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Self, TargetUnit = self,
            IntParam = (int)MarkOp.AddCharges, Amount = -1, Tag = "v120_charged_mark"
        }, ctx, false);
        int c2 = MarkEngine.QueryCharges(s, self, "v120_charged_mark");
        bool markGone = MarkEngine.Find(s, "v120_charged_mark", OverlayScope.Unit, Side.Self, self.InstanceId) == null;
        int ovCount2 = s.Overlays.Count;

        // 兼容旧印记（未设 MaxCharges => 默认 -1 不限次，AddCharges -1 不误删）
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeMark, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Self, TargetUnit = self,
            IntParam = (int)MarkOp.AddStacks, Amount = 1, Tag = "v120_legacy_mark"
        }, ctx, false);
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeMark, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Self, TargetUnit = self,
            IntParam = (int)MarkOp.AddCharges, Amount = -1, Tag = "v120_legacy_mark"
        }, ctx, false);
        int legacyCharges = MarkEngine.QueryCharges(s, self, "v120_legacy_mark");

        bool ok = c0 == 2 && ovCount0 == 1
            && c1 == 1 && ovCount1 == 1
            && c2 == 0 && markGone && ovCount2 == 0
            && legacyCharges == -1;
        check("v120_11_mark_charges_lifecycle", ok,
            "c0=" + c0 + ",ov0=" + ovCount0 + ",c1=" + c1 + ",ov1=" + ovCount1
            + ",c2=" + c2 + ",gone=" + markGone + ",ov2=" + ovCount2 + ",legacy=" + legacyCharges);
    }
}
