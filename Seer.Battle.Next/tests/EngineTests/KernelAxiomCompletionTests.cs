using System;
using System.Collections.Generic;
using Seer.Battle.Next;
using Seer.Battle.Next.Buffs;
using Seer.Battle.Next.Combat;
using Seer.Battle.Next.Core;
using Seer.Battle.Next.Domain;
using Seer.Battle.Next.Events;
using Seer.Battle.Next.Ledger;
using Seer.Battle.Next.Rules;

internal static class KernelAxiomCompletionTests
{
    private sealed class NeutralTypeChart : IV3TypeChart
    {
        public int GetMultiplierPct(int atk, int def) { return 100; }
        public int[] GetBaseElements(int elementId) { return new[] { elementId }; }
    }

    private sealed class FixedRollRng : IRng
    {
        private readonly bool _rollResult;
        public FixedRollRng(bool rollResult) { _rollResult = rollResult; }
        public int NextInt(int maxExclusive) { return 0; }
        public bool RollPercent(int chancePct) { return chancePct >= 100 ? true : (chancePct <= 0 ? false : _rollResult); }
    }

    private static UnitState MakeUnit(int side, int instId, int petId, int hp, int spd)
    {
        var u = new UnitState
        {
            InstanceId = instId,
            CatchTime = instId,
            PetId = petId,
            Side = side,
            CurrentHp = hp,
            MaxHp = hp,
            BaseElementId = 5
        };
        for (int i = 0; i < u.BaseStats.Length; i++) u.BaseStats[i] = 200;
        u.BaseStats[(int)StatKind.Speed] = spd;
        u.BaseStats[(int)StatKind.MaxHp] = hp;
        return u;
    }

    private static SkillState MakeSkill(int id, SkillCategory cat, int power, int effId, params int[] args)
    {
        var sk = new SkillState
        {
            Id = id,
            Category = cat,
            Power = power,
            ElementId = 5,
            CurrentPp = 10,
            MaxPp = 10,
            IsGuaranteedHit = true
        };
        if (effId > 0)
            sk.Effects.Add(new SkillEffectBinding { EffectId = effId, Args = args });
        return sk;
    }

    private static BattleState NewBattle(UnitState self, UnitState opp, UnitState selfSub = null, UnitState oppSub = null)
    {
        var s = new BattleState();
        s.ForceCritMode = 0;
        s.TypeChart = new NeutralTypeChart();
        s.Teams[Side.Self].Units.Clear();
        s.Teams[Side.Opp].Units.Clear();
        s.Teams[Side.Self].Units.Add(self);
        if (selfSub != null) s.Teams[Side.Self].Units.Add(selfSub);
        s.Teams[Side.Opp].Units.Add(opp);
        if (oppSub != null) s.Teams[Side.Opp].Units.Add(oppSub);
        s.Teams[Side.Self].ActiveIndex = 0;
        s.Teams[Side.Opp].ActiveIndex = 0;
        return s;
    }

    public static void Run(Action<string, bool, string> check)
    {
        TestShieldSlotRefreshStackAndFifoConsume(check);
        TestOnExpiredOffFieldOwnerAndDeadSkip(check);
        TestCrossOwnerSingleSubjectProjection(check);
        TestOverlayCasterSidePreservedAndReadable(check);
        TestDetermineOrderDispatchesSelectedSkillPriority(check);
        TestReadSkillPriorityProvidesCurrentSkillCategory(check);
        TestReviveUnitDefaultFullHpFullPpAndSwitchIn(check);
        TestReviveUnitCustomHpAndPreservePp(check);
        TestReviveUnitBlockedWhenBattleEndedOnLastUnitDeath(check);
        TestReviveUnitRejectsAliveOrActiveUnit(check);
        TestMarkStacksClampClearNegativeDelta(check);
        TestMarkTurnsTickAndImmuneToStripTurnEffect(check);
        TestMarkBeforeHookRewriteAmountAndAfterDetonate(check);
        TestMarkDefAutoActivateAndDetachRules(check);
        TestMarkLeaveAndDeathIsolation(check);
        TestPercentHookDoesNotBlockFixedAndBarrierAbsorbsPercent(check);
        TestCompanionRedirectPreservesPercentDamageChannel(check);
        TestTranceAndSilenceOfficialSemantics(check);
        TestBurnHalvesSpecialAndBlindConfusionScope(check);
        TestSleepWakeupAndFlammableFireTrigger(check);
        TestDrainedGrassImmunitySwitchClearAndWeakenStack(check);
        TestFourAxesOrthogonalAndSoulIsolation(check);
        TestLionHelmetVsInvalidateVsSuppressAfterBeingHitAndSleep(check);
        TestMultiOverlayAllConsumeCharges(check);
        TestIgnoreAttackImmuneBoundaryIsolation(check);
        TestMidTurnPpDrainDoesNotSkipUnlessExplicitHook(check);
        TestDoubleReflectStatusImmunityNoBypass(check);
        TestKb01WhiteDotRespectsEndure(check);
        TestKb02AttackInflictSleepNotWokenBySameMove(check);
        TestKb03InFieldSelfReviveDuringOnDeath(check);
        TestKb05DynamicSuppressSkipsRemainingHooksInSamePhase(check);
        TestKb06Phase71RescansNewlyMountedTurnEndOverlay(check);
        TestKb07CrossSideStripTurnEffectPreservesOwnNegativeOverlay(check);
        TestKb08BeforeBeingHitTimingReducesDamageAndSkipsOnMiss(check);
        TestKb10FlushExtraActionsConsumesImmediateInline(check);
        TestV105DamageResistanceChannels(check);
        TestV105Step7ParallelEndureCounterKillAfterAllChannels(check);
        TestV105Step7ParallelWhiteDotDoesNotBypassEndure(check);
        TestV110Stage1NestedAfterChangeHpNoDoubleDeath(check);
        TestV110Stage1SingleDamageEndureOnSuccessAfterHistory(check);
        TestV110Stage1SingleDamageEndureOnFailDeferredAfterHistory(check);
        TestV110Stage1Step6BufferDoesNotPopulateActualDelta(check);
        TestV110Stage2ExplicitHookSlotLethalGuardWithoutTag(check);
        TestV110Stage2ExplicitHookSlotDodgeAndAttackImmunityNoTags(check);
        TestV110Stage2LegacyTagsAutoResolvedAtMount(check);
        TestV110Stage2ExplicitGeneralOverridesLegacyTagInference(check);
        TestV110Stage3QueryIsPureReadOnlyDoesNotConsumeCharges(check);
        TestV110Stage3SkillPriorityConsumedOnceInTurnOrderAndPreservedInSnapshot(check);
        TestV110Stage3CritAndDamagePreservedOnMissAndAttackImmuned(check);
        TestV110Stage3SkillGuaranteedHitConsumedWithoutStealingAccuracy(check);
        TestV110Stage3BeforeAttackReadPropDoesNotStealSessionCharges(check);
        TestV110Stage4StatusProxyBoundToStatusEntryNoDualCountdownDrift(check);
        TestV110Stage4OrphanStatusProxyCleanedByReconcileStatusProxies(check);
        TestV110Stage4DeathCleanupConvergesTransientStateAndOverlaysWithoutClearingKeepMarks(check);
        TestV110Stage4CausalDepthLimitRecordsFormattedCausalChainDiagnostic(check);
        TestV110Stage4TurnClockLoopGuardAndStrictReentryPolicy(check);
        TestV110Task1AttackImmunitySlotIgnoredByIgnoreTags(check);
        TestV110Task2BarrierIsolatedFromRedAndElementDamage(check);
        TestV110Task4HealSourceAutoTaggedAndFilterable(check);
    }

    private static void TestShieldSlotRefreshStackAndFifoConsume(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 104, 3142, 1000, 300);
        var opp = MakeUnit(Side.Opp, 204, 100, 1000, 200);
        BattleState s = NewBattle(self, opp);
        var ctx = new ExecContext(Side.Self, self, opp);

        // 1) 技能 A 挂 300 护盾
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeShield, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Self, TargetUnit = self,
            IntParam = (int)ShieldSlot.Shield, IntParam2 = (int)ShieldOp.Delta,
            Amount = 300, Tag = "skill:eff_847"
        }, ctx, false);

        // 2) 魂印挂 200 护盾 -> 异源叠加为 500
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeShield, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Self, TargetUnit = self,
            IntParam = (int)ShieldSlot.Shield, IntParam2 = (int)ShieldOp.Delta,
            Amount = 200, Tag = "soul:791"
        }, ctx, false);
        bool afterStack = self.Shield == 500 && self.ShieldSlots.Count == 2;

        // 3) 受 100 伤害扣盾 -> 按时间线先扣 skill:eff_847 (300->200)，soul:791 保持 200
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeShield, SourceSide = Side.Opp, SourceUnit = opp,
            TargetSide = Side.Self, TargetUnit = self,
            IntParam = (int)ShieldSlot.Shield, IntParam2 = (int)ShieldOp.Delta,
            Amount = -100
        }, ctx, false);
        bool afterFirstHit = self.Shield == 400
            && self.ShieldSlots[0].SourceKey == "skill:eff_847" && self.ShieldSlots[0].Current == 200
            && self.ShieldSlots[1].SourceKey == "soul:791" && self.ShieldSlots[1].Current == 200;

        // 4) 同源技能 A 再给 300 -> 覆盖旧槽并按新时间线排到队尾（顺序变为 soul:791[200] -> skill:eff_847[300]）
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeShield, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Self, TargetUnit = self,
            IntParam = (int)ShieldSlot.Shield, IntParam2 = (int)ShieldOp.Delta,
            Amount = 300, Tag = "skill:eff_847"
        }, ctx, false);
        bool afterRefresh = self.Shield == 500 && self.ShieldSlots.Count == 2
            && self.ShieldSlots[0].SourceKey == "soul:791" && self.ShieldSlots[0].Current == 200
            && self.ShieldSlots[1].SourceKey == "skill:eff_847" && self.ShieldSlots[1].Current == 300;

        // 5) 受 250 伤害 -> 按新时间线先打碎 soul:791 (200)，再扣 skill:eff_847 (300->250)
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeShield, SourceSide = Side.Opp, SourceUnit = opp,
            TargetSide = Side.Self, TargetUnit = self,
            IntParam = (int)ShieldSlot.Shield, IntParam2 = (int)ShieldOp.Delta,
            Amount = -250
        }, ctx, false);
        bool afterBreak = self.Shield == 250 && self.ShieldSlots.Count == 1
            && self.ShieldSlots[0].SourceKey == "skill:eff_847" && self.ShieldSlots[0].Current == 250;

        check("axiom3_shield_slot_refresh_stack_fifo",
            afterStack && afterFirstHit && afterRefresh && afterBreak,
            "stack=" + afterStack + ",hit1=" + afterFirstHit + ",ref=" + afterRefresh + ",brk=" + afterBreak + ",rem=" + self.Shield);
    }

    private static void TestOnExpiredOffFieldOwnerAndDeadSkip(Action<string, bool, string> check)
    {
        var selfA = MakeUnit(Side.Self, 106, 3142, 500, 300);
        selfA.MaxHp = 1000;
        var selfB = MakeUnit(Side.Self, 107, 3143, 500, 300);
        selfB.MaxHp = 1000;
        var opp = MakeUnit(Side.Opp, 207, 100, 1000, 200);
        BattleState s = NewBattle(selfA, opp, selfB, null);

        // 挂在 selfA 上的离场保留 1 回合 Overlay，到期回血 37
        var ovA = new Overlay
        {
            Scope = OverlayScope.Unit, OwnerSide = Side.Self, OwnerUnitInstanceId = selfA.InstanceId,
            RemainingTurns = 1, RemoveOnLeave = false, Kind = OverlayKind.ActionHook, SourceKey = "t:offfield",
            OnExpired = new List<IrStmt>
            {
                new IrStmt
                {
                    Op = "action", ActionKind = ActionKind.ChangeHp, IntParam = (int)HpChangeKind.Heal,
                    TargetExpr = new IrExpr { Op = "var", VarName = "self" },
                    AmountExpr = new IrExpr { Op = "const", ConstValue = 37 }
                }
            }
        };
        OverlayEngine.Mount(s, ovA);

        // 将 selfA 切回后台，换 selfB 上场
        s.Teams[Side.Self].ActiveIndex = 1;
        TurnClock.Phase6And7_EndTurn(s);
        bool healedOwnerA = selfA.CurrentHp == 537 && selfB.CurrentHp == 500;

        // 测原宿主已阵亡时跳过 OnExpired
        selfA.CurrentHp = 0;
        var ovDead = new Overlay
        {
            Scope = OverlayScope.Unit, OwnerSide = Side.Self, OwnerUnitInstanceId = selfA.InstanceId,
            RemainingTurns = 1, RemoveOnLeave = false, Kind = OverlayKind.ActionHook, SourceKey = "t:deadskip",
            OnExpired = new List<IrStmt>
            {
                new IrStmt
                {
                    Op = "action", ActionKind = ActionKind.ChangeHp, IntParam = (int)HpChangeKind.Heal,
                    TargetExpr = new IrExpr { Op = "var", VarName = "opp" },
                    AmountExpr = new IrExpr { Op = "const", ConstValue = 50 }
                }
            }
        };
        opp.CurrentHp = 600;
        OverlayEngine.Mount(s, ovDead);
        TurnClock.Phase6And7_EndTurn(s);
        bool deadSkipped = opp.CurrentHp == 600;

        check("axiom4_on_expired_off_field_owner_and_dead_skip",
            healedOwnerA && deadSkipped,
            "hpA=" + selfA.CurrentHp + ",hpB=" + selfB.CurrentHp + ",oppHp=" + opp.CurrentHp);
    }

    private static void TestCrossOwnerSingleSubjectProjection(Action<string, bool, string> check)
    {
        // 验证：绑在 self 身上的光环（HookRole = AsTarget）可直接投影改写对手在场精灵的 SkillPriority 与 UnitStat(Speed)，且不污染己方与对手替补
        var self = MakeUnit(Side.Self, 116, 3142, 500, 300);
        var opp = MakeUnit(Side.Opp, 216, 100, 500, 400);
        var oppBench = MakeUnit(Side.Opp, 217, 101, 500, 400);
        SkillState selfSk = MakeSkill(30091, SkillCategory.Physical, 100, 0);
        SkillState oppSk = MakeSkill(30092, SkillCategory.Physical, 100, 0);
        oppSk.Priority = 1;
        self.Skills.Add(selfSk);
        opp.Skills.Add(oppSk);
        BattleState s = NewBattle(self, opp, null, oppBench);

        OverlayEngine.Mount(s, new Overlay
        {
            Scope = OverlayScope.Unit, OwnerSide = Side.Self, OwnerUnitInstanceId = self.InstanceId,
            CasterSide = Side.Self, RemainingTurns = 3, Kind = OverlayKind.Projection,
            HookRole = HookMatchRole.AsTarget, ProjField = ProjField.SkillPriority,
            ProjOp = ProjectionOp.Add, ProjValueExpr = new IrExpr { Op = "const", ConstValue = -2 }
        });
        OverlayEngine.Mount(s, new Overlay
        {
            Scope = OverlayScope.Unit, OwnerSide = Side.Self, OwnerUnitInstanceId = self.InstanceId,
            CasterSide = Side.Self, RemainingTurns = 3, Kind = OverlayKind.Projection,
            HookRole = HookMatchRole.AsTarget, ProjField = ProjField.UnitStat, ProjStat = StatKind.Speed,
            ProjOp = ProjectionOp.MulPct, ProjValueExpr = new IrExpr { Op = "const", ConstValue = 50 }
        });

        var ctxSelf = new ExecContext(Side.Self, self, opp);
        var ctxOpp = new ExecContext(Side.Opp, opp, self);
        int selfPri = RuleEngine.ToInt(RuleEngine.ReadProp(s, selfSk, "priority", 0, ctxSelf));
        int oppPri = RuleEngine.ToInt(RuleEngine.ReadProp(s, oppSk, "priority", 0, ctxOpp));
        int selfSpd = RuleEngine.ToInt(RuleEngine.ReadProp(s, self, "stat", (int)StatKind.Speed, ctxSelf));
        int oppSpd = RuleEngine.ToInt(RuleEngine.ReadProp(s, opp, "stat", (int)StatKind.Speed, ctxOpp));
        int benchSpd = RuleEngine.ToInt(RuleEngine.ReadProp(s, oppBench, "stat", (int)StatKind.Speed, ctxOpp));

        check("proj_cross_owner_self_aura_modifies_opp_priority_and_speed",
            selfPri == 0 && oppPri == -1 && selfSpd == 300 && oppSpd == 200 && benchSpd == 400,
            "selfPri=" + selfPri + ",oppPri=" + oppPri + ",selfSpd=" + selfSpd + ",oppSpd=" + oppSpd + ",benchSpd=" + benchSpd);
    }

    private static void TestOverlayCasterSidePreservedAndReadable(Action<string, bool, string> check)
    {
        // 验证：self 给 opp 挂载 Overlay 后，OwnerSide == Opp 且 CasterSide == Self，且可通过 ReadProp 读取
        var self = MakeUnit(Side.Self, 118, 3142, 500, 300);
        var opp = MakeUnit(Side.Opp, 218, 100, 500, 200);
        BattleState s = NewBattle(self, opp);
        var ctx = new ExecContext(Side.Self, self, opp);

        var ov = new Overlay
        {
            Scope = OverlayScope.Unit, OwnerSide = Side.Opp, OwnerUnitInstanceId = opp.InstanceId,
            RemainingTurns = 2, Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before,
            HookRole = HookMatchRole.AsSource, HookAction = ActionKind.UseSkill,
            SourceKey = "skill:test_caster#0"
        };
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeOverlay,
            SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp,
            IntParam = (int)OverlayOp.Mount,
            OverlayToMount = ov
        }, ctx, false);

        int readCaster = RuleEngine.ToInt(RuleEngine.ReadProp(s, ov, "casterSide", 0, ctx));
        int readOwner = RuleEngine.ToInt(RuleEngine.ReadProp(s, ov, "ownerSide", 0, ctx));
        check("overlay_caster_side_preserved_and_readable",
            ov.CasterSide == Side.Self && ov.OwnerSide == Side.Opp && readCaster == Side.Self && readOwner == Side.Opp,
            "caster=" + ov.CasterSide + ",owner=" + ov.OwnerSide + ",readCaster=" + readCaster);
    }

    private static void TestDetermineOrderDispatchesSelectedSkillPriority(Action<string, bool, string> check)
    {
        // 验证：Phase1To3_BeginTurn 在 OnDetermineOrder 会派发所选技能的 OnDetermineOrder 规则并影响先手定序
        var self = MakeUnit(Side.Self, 119, 3142, 500, 100);
        self.CurrentHp = 100; // 低于 1/2 血量
        var opp = MakeUnit(Side.Opp, 219, 100, 500, 300); // 对手更快
        SkillState selfSk = MakeSkill(30093, SkillCategory.Physical, 100, 9991, 2, 2);
        SkillState oppSk = MakeSkill(30094, SkillCategory.Physical, 100, 0);
        self.Skills.Add(selfSk);
        opp.Skills.Add(oppSk);
        BattleState s = NewBattle(self, opp);

        // 注册一个 OnDetermineOrder 条件先制规则：血量 < maxHp/2 时当回合先制 +2
        s.Rules.EffectRules[9991] = new List<IrRule>
        {
            new IrRule
            {
                RuleId = "test_cond_priority",
                Source = RuleSource.Skill,
                Timing = RuleTiming.OnDetermineOrder,
                Condition = new IrExpr
                {
                    Op = "binOp", BinOp = "<",
                    Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "self" }, PropName = "currentHp" },
                    Right = new IrExpr
                    {
                        Op = "binOp", BinOp = "/",
                        Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "self" }, PropName = "maxHp" },
                        Right = new IrExpr { Op = "const", ConstValue = 2 }
                    }
                },
                Body = new List<IrStmt>
                {
                    new IrStmt
                    {
                        Op = "action", ActionKind = ActionKind.ChangeOverlay,
                        TargetExpr = new IrExpr { Op = "var", VarName = "self" },
                        IntParam = (int)OverlayOp.Mount,
                        OverlaySpec = new IrOverlaySpec
                        {
                            Scope = OverlayScope.Unit,
                            Turns = 1,
                            RemoveOnActionEnd = true,
                            Kind = OverlayKind.Projection,
                            HookRole = HookMatchRole.AsSource,
                            ProjField = ProjField.SkillPriority,
                            ProjOp = ProjectionOp.Add,
                            ProjValueExpr = new IrExpr { Op = "const", ConstValue = 2 }
                        }
                    }
                }
            }
        };

        int first = TurnClock.Phase1To3_BeginTurn(s, selfSk, oppSk, null, null);
        check("turnclock_determine_order_dispatches_selected_skill_priority",
            first == Side.Self,
            "firstSide=" + first + " (expected Self=0)");
    }

    private static void TestReadSkillPriorityProvidesCurrentSkillCategory(Action<string, bool, string> check)
    {
        // 验证：ReadSkillPriority 将 skill 注入 ctx.CurrentSkill，使按技能类别过滤的 SkillPriority 投影生效
        var self = MakeUnit(Side.Self, 120, 3142, 500, 100);
        var opp = MakeUnit(Side.Opp, 220, 100, 500, 300); // 对手速度更快
        SkillState statusSk = MakeSkill(30095, SkillCategory.Status, 0, 0);
        SkillState physSk = MakeSkill(30096, SkillCategory.Physical, 100, 0);
        SkillState oppSk = MakeSkill(30097, SkillCategory.Physical, 100, 0);
        self.Skills.Add(statusSk);
        self.Skills.Add(physSk);
        opp.Skills.Add(oppSk);
        BattleState s = NewBattle(self, opp);

        // 挂载「仅属性技能(category==2)先制+1」的持续投影
        OverlayEngine.Mount(s, new Overlay
        {
            Scope = OverlayScope.Unit, OwnerSide = Side.Self, OwnerUnitInstanceId = self.InstanceId,
            CasterSide = Side.Self, RemainingTurns = 3, Kind = OverlayKind.Projection,
            HookRole = HookMatchRole.AsSource, ProjField = ProjField.SkillPriority,
            ProjOp = ProjectionOp.Add, ProjValueExpr = new IrExpr { Op = "const", ConstValue = 1 },
            ActiveCond = new IrExpr
            {
                Op = "binOp", BinOp = "==",
                Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "currentSkill" }, PropName = "category" },
                Right = new IrExpr { Op = "const", ConstValue = (int)SkillCategory.Status }
            }
        });

        int firstWithStatus = TurnClock.Phase1To3_BeginTurn(s, statusSk, oppSk, null, null);
        int firstWithPhys = TurnClock.Phase1To3_BeginTurn(s, physSk, oppSk, null, null);
        check("turnclock_read_skill_priority_provides_current_skill_category",
            firstWithStatus == Side.Self && firstWithPhys == Side.Opp,
            "withStatus=" + firstWithStatus + ",withPhys=" + firstWithPhys);
    }

    private static void TestReviveUnitDefaultFullHpFullPpAndSwitchIn(Action<string, bool, string> check)
    {
        // 验证：默认 ReviveUnit(Amount=0, IntParam=0) 回满血与全部技能 PP、保留 removeOnLeave=false 整场标记，且复活后可正常切上场
        var active = MakeUnit(Side.Self, 130, 2987, 500, 200);
        var deadBench = MakeUnit(Side.Self, 131, 2527, 600, 180);
        var aliveBench = MakeUnit(Side.Self, 132, 1001, 500, 150);
        var opp = MakeUnit(Side.Opp, 230, 100, 500, 100);
        SkillState benchSk = MakeSkill(30101, SkillCategory.Physical, 100, 0);
        benchSk.CurrentPp = 1;
        deadBench.Skills.Add(benchSk);
        deadBench.CurrentHp = 0;

        BattleState s = NewBattle(active, opp, deadBench);
        s.Teams[Side.Self].Units.Add(aliveBench);

        // 模拟圣光灵王已消耗整场限次重生后的 removeOnLeave=false 标记
        OverlayEngine.Mount(s, new Overlay
        {
            Scope = OverlayScope.Unit, OwnerSide = Side.Self, OwnerUnitInstanceId = deadBench.InstanceId,
            CasterSide = Side.Self, RemainingTurns = null, RemoveOnLeave = false,
            Kind = OverlayKind.ActionHook, HookPhase = HookPhase.After, HookRole = HookMatchRole.AsTarget,
            HookAction = ActionKind.TriggerRule, Tags = new List<string> { "soul", "soul_100_init" }
        });

        var ctx = new ExecContext(Side.Self, active, opp);
        ActionRecord revRec = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ReviveUnit, SourceSide = Side.Self, SourceUnit = active,
            TargetSide = Side.Self, TargetUnit = deadBench, Amount = 0, IntParam = 0
        }, ctx, false);

        bool hasWholeBattleTag = false;
        for (int i = 0; i < s.Overlays.Count; i++)
            if (s.Overlays[i].OwnerUnitInstanceId == deadBench.InstanceId && s.Overlays[i].HasTag("soul_100_init"))
                hasWholeBattleTag = true;

        ActionRecord swRec = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.SwitchUnit, SwitchReason = SwitchReason.Manual,
            SourceSide = Side.Self, SourceUnit = active, TargetSide = Side.Self, TargetUnit = deadBench
        }, ctx, false);

        check("revive_unit_default_full_hp_full_pp_and_switch_in",
            revRec.Success && deadBench.CurrentHp == 600 && benchSk.CurrentPp == 10 &&
            hasWholeBattleTag && swRec.Success && s.ActiveUnit(Side.Self) == deadBench,
            "rev=" + revRec.Outcome + ",hp=" + deadBench.CurrentHp + ",pp=" + benchSk.CurrentPp +
            ",tag=" + hasWholeBattleTag + ",sw=" + swRec.Outcome);
    }

    private static void TestReviveUnitCustomHpAndPreservePp(Action<string, bool, string> check)
    {
        // 验证：ReviveUnit 可调参数 Amount=250（指定血量）与 IntParam=1（保留原 PP）
        var active = MakeUnit(Side.Self, 133, 2987, 500, 200);
        var deadBench = MakeUnit(Side.Self, 134, 1002, 600, 180);
        var opp = MakeUnit(Side.Opp, 231, 100, 500, 100);
        SkillState benchSk = MakeSkill(30102, SkillCategory.Physical, 100, 0);
        benchSk.CurrentPp = 2;
        deadBench.Skills.Add(benchSk);
        deadBench.CurrentHp = 0;

        BattleState s = NewBattle(active, opp, deadBench);
        var ctx = new ExecContext(Side.Self, active, opp);
        ActionRecord revRec = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ReviveUnit, SourceSide = Side.Self, SourceUnit = active,
            TargetSide = Side.Self, TargetUnit = deadBench, Amount = 250, IntParam = 1
        }, ctx, false);

        check("revive_unit_custom_hp_and_preserve_pp",
            revRec.Success && deadBench.CurrentHp == 250 && benchSk.CurrentPp == 2,
            "rev=" + revRec.Outcome + ",hp=" + deadBench.CurrentHp + ",pp=" + benchSk.CurrentPp);
    }

    private static void TestReviveUnitBlockedWhenBattleEndedOnLastUnitDeath(Action<string, bool, string> check)
    {
        // 验证：重生之翼作为己方最后一只存活精灵阵亡时，BattleEnded 先置 true，OnDeath 中的 ReviveUnit 被拦截不续命
        var wings = MakeUnit(Side.Self, 135, 2987, 100, 200);
        wings.SoulIconId = 574;
        var deadBench = MakeUnit(Side.Self, 136, 1003, 500, 150);
        deadBench.CurrentHp = 0;
        var opp = MakeUnit(Side.Opp, 232, 100, 500, 250);
        BattleState s = NewBattle(wings, opp, deadBench);

        s.Rules.SoulIconRules[574] = new List<IrRule>
        {
            new IrRule
            {
                RuleId = "test_wings_on_death_revive",
                Source = RuleSource.Soul,
                Timing = RuleTiming.OnDeath,
                Body = new List<IrStmt>
                {
                    new IrStmt
                    {
                        Op = "action",
                        ActionKind = ActionKind.ReviveUnit,
                        TargetExpr = new IrExpr
                        {
                            Op = "last",
                            Source = new IrExpr
                            {
                                Op = "filter",
                                IterVar = "it",
                                Source = new IrExpr
                                {
                                    Op = "prop",
                                    Source = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "self" }, PropName = "team" },
                                    PropName = "units"
                                },
                                Predicate = new IrExpr
                                {
                                    Op = "binOp", BinOp = "<=",
                                    Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "it" }, PropName = "currentHp" },
                                    Right = new IrExpr { Op = "const", ConstValue = 0 }
                                }
                            }
                        }
                    }
                }
            }
        };

        var ctx = new ExecContext(Side.Opp, opp, wings);
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp, SourceSide = Side.Opp, SourceUnit = opp,
            TargetSide = Side.Self, TargetUnit = wings, IntParam = (int)HpChangeKind.FixedDamage, Amount = 200
        }, ctx, false);

        check("revive_unit_blocked_when_battle_ended_on_last_unit_death",
            s.BattleEnded && wings.CurrentHp == 0 && deadBench.CurrentHp == 0,
            "ended=" + s.BattleEnded + ",wingsHp=" + wings.CurrentHp + ",benchHp=" + deadBench.CurrentHp);
    }

    private static void TestReviveUnitRejectsAliveOrActiveUnit(Action<string, bool, string> check)
    {
        // 验证：对存活后台队友或当前在场单位调用 ReviveUnit 均返回 InvalidTarget
        var active = MakeUnit(Side.Self, 137, 2987, 500, 200);
        var aliveBench = MakeUnit(Side.Self, 138, 1004, 500, 150);
        aliveBench.CurrentHp = 200;
        var opp = MakeUnit(Side.Opp, 233, 100, 500, 100);
        BattleState s = NewBattle(active, opp, aliveBench);

        var ctx = new ExecContext(Side.Self, active, opp);
        ActionRecord rAlive = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ReviveUnit, SourceSide = Side.Self, SourceUnit = active,
            TargetSide = Side.Self, TargetUnit = aliveBench, Amount = 0, IntParam = 0
        }, ctx, false);

        active.CurrentHp = 0;
        ActionRecord rActive = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ReviveUnit, SourceSide = Side.Self, SourceUnit = active,
            TargetSide = Side.Self, TargetUnit = active, Amount = 0, IntParam = 0
        }, ctx, false);

        check("revive_unit_rejects_alive_or_active_unit",
            rAlive.Outcome == ActionOutcome.InvalidTarget && aliveBench.CurrentHp == 200 &&
            rActive.Outcome == ActionOutcome.InvalidTarget && active.CurrentHp == 0,
            "aliveOut=" + rAlive.Outcome + ",aliveHp=" + aliveBench.CurrentHp +
            ",activeOut=" + rActive.Outcome + ",activeHp=" + active.CurrentHp);
    }

    private static void TestMarkStacksClampClearNegativeDelta(Action<string, bool, string> check)
    {
        // 验证：层数型印记 AddStacks 上限钳位、markStacks 读取、Clear 返回负值 ActualDelta = -before
        var self = MakeUnit(Side.Self, 140, 2987, 600, 200);
        var opp = MakeUnit(Side.Opp, 240, 100, 600, 100);
        BattleState s = NewBattle(self, opp);
        s.Rules.RegisterMarkDef(new MarkDef { Key = "glory_energy", Scope = OverlayScope.Unit, MaxStacks = 5, RemoveOnLeave = false });

        var ctx = new ExecContext(Side.Self, self, opp);
        ActionRecord rAdd = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeMark, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Self, TargetUnit = self, Tag = "glory_energy",
            IntParam = (int)MarkOp.AddStacks, Amount = 8
        }, ctx, false);

        int readBeforeClear = RuleEngine.ToInt(RuleEngine.Eval(s, new IrExpr
        {
            Op = "markStacks",
            Source = new IrExpr { Op = "var", VarName = "self" },
            KeyExpr = new IrExpr { Op = "const", ConstValue = "glory_energy" }
        }, ctx));

        ActionRecord rClear = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeMark, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Self, TargetUnit = self, Tag = "glory_energy",
            IntParam = (int)MarkOp.Clear
        }, ctx, false);

        int readAfterClear = RuleEngine.ToInt(RuleEngine.Eval(s, new IrExpr
        {
            Op = "markStacks",
            Source = new IrExpr { Op = "var", VarName = "self" },
            KeyExpr = new IrExpr { Op = "const", ConstValue = "glory_energy" }
        }, ctx));

        check("mark_stacks_clamp_clear_negative_delta",
            rAdd.Success && rAdd.ActualDelta == 5 && readBeforeClear == 5 &&
            rClear.Success && rClear.ActualDelta == -5 && readAfterClear == 0 && s.Marks.Count == 0,
            "add=" + rAdd.ActualDelta + ",before=" + readBeforeClear + ",clear=" + rClear.ActualDelta + ",after=" + readAfterClear);
    }

    private static void TestMarkTurnsTickAndImmuneToStripTurnEffect(Action<string, bool, string> check)
    {
        // 验证：回合型印记默认免常规消回合（turn_effect），且在 Phase 7.2 客观时间轨道自动 -1 归零移除
        var self = MakeUnit(Side.Self, 141, 3432, 600, 200);
        var opp = MakeUnit(Side.Opp, 241, 100, 600, 100);
        BattleState s = NewBattle(self, opp);
        s.Rules.RegisterMarkDef(new MarkDef { Key = "meiye_moon", Scope = OverlayScope.Unit, RemoveOnLeave = true });

        var ctx = new ExecContext(Side.Self, self, opp);
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeMark, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp, Tag = "meiye_moon",
            IntParam = (int)MarkOp.AddTurns, Amount = 2
        }, ctx, false);

        // 常规消除回合类效果不得影响印记
        OverlayEngine.StripByTagNonStatus(s, Side.Opp, opp, "turn_effect");
        int turnsAfterStrip = RuleEngine.ToInt(RuleEngine.Eval(s, new IrExpr
        {
            Op = "markTurns",
            Source = new IrExpr { Op = "var", VarName = "opp" },
            KeyExpr = new IrExpr { Op = "const", ConstValue = "meiye_moon" }
        }, ctx));

        TurnClock.Phase6And7_EndTurn(s);
        int turnsAfter1 = RuleEngine.ToInt(RuleEngine.Eval(s, new IrExpr
        {
            Op = "markTurns",
            Source = new IrExpr { Op = "var", VarName = "opp" },
            KeyExpr = new IrExpr { Op = "const", ConstValue = "meiye_moon" }
        }, ctx));

        TurnClock.Phase6And7_EndTurn(s);
        int turnsAfter2 = RuleEngine.ToInt(RuleEngine.Eval(s, new IrExpr
        {
            Op = "markTurns",
            Source = new IrExpr { Op = "var", VarName = "opp" },
            KeyExpr = new IrExpr { Op = "const", ConstValue = "meiye_moon" }
        }, ctx));

        check("mark_turns_tick_and_immune_to_strip_turn_effect",
            turnsAfterStrip == 2 && turnsAfter1 == 1 && turnsAfter2 == 0 && s.Marks.Count == 0,
            "strip=" + turnsAfterStrip + ",t1=" + turnsAfter1 + ",t2=" + turnsAfter2 + ",cnt=" + s.Marks.Count);
    }

    private static void TestMarkBeforeHookRewriteAmountAndAfterDetonate(Action<string, bool, string> check)
    {
        // 验证：Before(ChangeMark) 动态加成层数（模拟 2005 荒古之慑 +1）+ After(ChangeMark) 叠满 3 层引爆扣血并清零
        var self = MakeUnit(Side.Self, 142, 3524, 600, 200);
        var opp = MakeUnit(Side.Opp, 242, 100, 600, 100);
        BattleState s = NewBattle(self, opp);

        // Before 钩子：自身施加 huanggu_she 时层数 +1
        OverlayEngine.Mount(s, new Overlay
        {
            Scope = OverlayScope.Unit, OwnerSide = Side.Self, OwnerUnitInstanceId = self.InstanceId,
            CasterSide = Side.Self, RemainingTurns = null, Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before, HookRole = HookMatchRole.AsSource, HookAction = ActionKind.ChangeMark,
            ActiveCond = new IrExpr
            {
                Op = "binOp", BinOp = "==",
                Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "action" }, PropName = "tag" },
                Right = new IrExpr { Op = "const", ConstValue = "huanggu_she" }
            },
            RewriteAmountExpr = new IrExpr
            {
                Op = "binOp", BinOp = "+",
                Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "action" }, PropName = "amount" },
                Right = new IrExpr { Op = "const", ConstValue = 1 }
            }
        });

        // After 钩子：对手 huanggu_she 达到 3 层时引爆 100 固伤并清零
        OverlayEngine.Mount(s, new Overlay
        {
            Scope = OverlayScope.Unit, OwnerSide = Side.Opp, OwnerUnitInstanceId = opp.InstanceId,
            CasterSide = Side.Self, RemainingTurns = null, Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.After, HookRole = HookMatchRole.AsTarget, HookAction = ActionKind.ChangeMark,
            ActiveCond = new IrExpr
            {
                Op = "binOp", BinOp = "&&",
                Left = new IrExpr
                {
                    Op = "binOp", BinOp = "==",
                    Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "result" }, PropName = "tag" },
                    Right = new IrExpr { Op = "const", ConstValue = "huanggu_she" }
                },
                Right = new IrExpr
                {
                    Op = "binOp", BinOp = ">=",
                    Left = new IrExpr
                    {
                        Op = "markStacks",
                        Source = new IrExpr { Op = "var", VarName = "self" },
                        KeyExpr = new IrExpr { Op = "const", ConstValue = "huanggu_she" }
                    },
                    Right = new IrExpr { Op = "const", ConstValue = 3 }
                }
            },
            OnSuccess = new List<IrStmt>
            {
                new IrStmt
                {
                    Op = "action", ActionKind = ActionKind.ChangeHp,
                    TargetExpr = new IrExpr { Op = "var", VarName = "self" },
                    IntParam = (int)HpChangeKind.FixedDamage,
                    AmountExpr = new IrExpr { Op = "const", ConstValue = 100 }
                },
                new IrStmt
                {
                    Op = "action", ActionKind = ActionKind.ChangeMark,
                    TargetExpr = new IrExpr { Op = "var", VarName = "self" },
                    Tag = "huanggu_she", IntParam = (int)MarkOp.Clear
                }
            }
        });

        var ctx = new ExecContext(Side.Self, self, opp);
        // 施加 2 层 -> Before 加成变为 3 层 -> After 引爆 100 固伤并清零
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeMark, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp, Tag = "huanggu_she",
            IntParam = (int)MarkOp.AddStacks, Amount = 2
        }, ctx, false);

        check("mark_before_hook_rewrite_amount_and_after_detonate",
            opp.CurrentHp == 500 && s.Marks.Count == 0,
            "oppHp=" + opp.CurrentHp + ",marks=" + s.Marks.Count);
    }

    private static void TestMarkDefAutoActivateAndDetachRules(Action<string, bool, string> check)
    {
        // 验证：第三张表 MarkDefs 在 0->1 时自动挂载独立 Projection Overlay，归零时按 mark:<key>: 前缀精准卸载
        var self = MakeUnit(Side.Self, 143, 3740, 600, 200);
        var opp = MakeUnit(Side.Opp, 243, 100, 600, 100);
        BattleState s = NewBattle(self, opp);

        var def = new MarkDef { Key = "yongheng_water", Scope = OverlayScope.Unit, MaxStacks = 8, RemoveOnLeave = true };
        def.Rules.Add(new IrRule
        {
            RuleId = "atk_boost",
            Source = RuleSource.Mark,
            Timing = RuleTiming.OnSwitchIn,
            Body = new List<IrStmt>
            {
                new IrStmt
                {
                    Op = "action", ActionKind = ActionKind.ChangeOverlay,
                    TargetExpr = new IrExpr { Op = "var", VarName = "self" },
                    IntParam = (int)OverlayOp.Mount,
                    OverlaySpec = new IrOverlaySpec
                    {
                        Scope = OverlayScope.Unit, Turns = null, Kind = OverlayKind.Projection,
                        HookRole = HookMatchRole.AsSource, ProjField = ProjField.UnitStat,
                        ProjStat = StatKind.Atk, ProjOp = ProjectionOp.Add,
                        ProjValueExpr = new IrExpr { Op = "const", ConstValue = 50 }
                    }
                }
            }
        });
        s.Rules.RegisterMarkDef(def);

        var ctx = new ExecContext(Side.Self, self, opp);
        int atkBase = RuleEngine.ProjectInt(s, self, ProjField.UnitStat, StatKind.Atk, self.BaseStats[(int)StatKind.Atk], ctx);

        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeMark, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Self, TargetUnit = self, Tag = "yongheng_water",
            IntParam = (int)MarkOp.AddStacks, Amount = 1
        }, ctx, false);
        int atkWithMark = RuleEngine.ProjectInt(s, self, ProjField.UnitStat, StatKind.Atk, self.BaseStats[(int)StatKind.Atk], ctx);

        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeMark, SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Self, TargetUnit = self, Tag = "yongheng_water",
            IntParam = (int)MarkOp.Clear
        }, ctx, false);
        int atkAfterClear = RuleEngine.ProjectInt(s, self, ProjField.UnitStat, StatKind.Atk, self.BaseStats[(int)StatKind.Atk], ctx);

        check("mark_def_auto_activate_and_detach_rules",
            atkBase == 200 && atkWithMark == 250 && atkAfterClear == 200,
            "base=" + atkBase + ",with=" + atkWithMark + ",after=" + atkAfterClear);
    }

    private static void TestMarkLeaveAndDeathIsolation(Action<string, bool, string> check)
    {
        // 验证：RemoveOnLeave=false 下场保留、RemoveOnLeave=true 下场清零、施加者阵亡不影响对手身上的印记
        var self = MakeUnit(Side.Self, 144, 2987, 500, 200);
        var sub = MakeUnit(Side.Self, 145, 1005, 500, 150);
        var opp = MakeUnit(Side.Opp, 244, 100, 500, 100);
        BattleState s = NewBattle(self, opp, sub);

        s.Rules.RegisterMarkDef(new MarkDef { Key = "glory_keep", Scope = OverlayScope.Unit, RemoveOnLeave = false, ClearOnDeath = false });
        s.Rules.RegisterMarkDef(new MarkDef { Key = "temp_leave", Scope = OverlayScope.Unit, RemoveOnLeave = true });
        s.Rules.RegisterMarkDef(new MarkDef { Key = "opp_curse", Scope = OverlayScope.Unit, RemoveOnLeave = true });

        var ctx = new ExecContext(Side.Self, self, opp);
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeMark, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Self, TargetUnit = self, Tag = "glory_keep", IntParam = (int)MarkOp.AddStacks, Amount = 3 }, ctx, false);
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeMark, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Self, TargetUnit = self, Tag = "temp_leave", IntParam = (int)MarkOp.AddStacks, Amount = 2 }, ctx, false);
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeMark, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Tag = "opp_curse", IntParam = (int)MarkOp.AddStacks, Amount = 4 }, ctx, false);

        // self 主动切下场
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.SwitchUnit, SwitchReason = SwitchReason.Manual, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Self, TargetUnit = sub }, ctx, false);

        var checkCtx = new ExecContext(Side.Self, self, opp);
        int keepStacks = RuleEngine.ToInt(RuleEngine.Eval(s, new IrExpr { Op = "markStacks", Source = new IrExpr { Op = "var", VarName = "self" }, KeyExpr = new IrExpr { Op = "const", ConstValue = "glory_keep" } }, checkCtx));
        int tempStacks = RuleEngine.ToInt(RuleEngine.Eval(s, new IrExpr { Op = "markStacks", Source = new IrExpr { Op = "var", VarName = "self" }, KeyExpr = new IrExpr { Op = "const", ConstValue = "temp_leave" } }, checkCtx));
        int oppStacks = RuleEngine.ToInt(RuleEngine.Eval(s, new IrExpr { Op = "markStacks", Source = new IrExpr { Op = "var", VarName = "opp" }, KeyExpr = new IrExpr { Op = "const", ConstValue = "opp_curse" } }, checkCtx));

        check("mark_leave_and_death_isolation",
            keepStacks == 3 && tempStacks == 0 && oppStacks == 4,
            "keep=" + keepStacks + ",temp=" + tempStacks + ",opp=" + oppStacks);
    }

    private static void TestPercentHookDoesNotBlockFixedAndBarrierAbsorbsPercent(Action<string, bool, string> check)
    {
        // 验证：仅拦截 PercentDamage(3) 的 Hook 不影响 FixedDamage(2)；且 PercentDamage 跳过普通 Shield、经由 Barrier 吸收后扣血。
        var self = MakeUnit(Side.Self, 147, 100, 1000, 300);
        var opp = MakeUnit(Side.Opp, 247, 100, 1000, 200);
        opp.Shield = 500;
        opp.Barrier = 100;
        BattleState s = NewBattle(self, opp);

        var immunePctOnly = new Overlay
        {
            Scope = OverlayScope.Unit,
            OwnerSide = Side.Opp,
            OwnerUnitInstanceId = opp.InstanceId,
            RemainingTurns = 2,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookRole = HookMatchRole.AsTarget,
            HookAction = ActionKind.ChangeHp,
            CancelAction = true,
            SourceKey = "test:immune_pct_only",
            ActiveCond = new IrExpr
            {
                Op = "binOp",
                BinOp = "==",
                Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "action" }, PropName = "subKind" },
                Right = new IrExpr { Op = "const", ConstValue = (int)HpChangeKind.PercentDamage }
            }
        };
        OverlayEngine.Mount(s, immunePctOnly);

        var ctx = new ExecContext(Side.Self, self, opp);

        // 1) PercentDamage(200) 被 subKind==3 Hook 拦截
        ActionRecord rPctBlocked = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)HpChangeKind.PercentDamage,
            Amount = 200
        }, ctx, false);
        bool blockedOk = !rPctBlocked.Success && opp.CurrentHp == 1000 && opp.Barrier == 100 && opp.Shield == 500;

        // 2) FixedDamage(120) 不被 subKind==3 Hook 拦截；跳过 Shield(500)、先耗尽 Barrier(100) 再扣 20 血 -> 980
        ActionRecord rFixed = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)HpChangeKind.FixedDamage,
            Amount = 120
        }, ctx, false);
        bool fixedOk = rFixed.Success && opp.CurrentHp == 980 && opp.Barrier == 0 && opp.Shield == 500;

        // 3) 移除 subKind==3 Hook 并补 80 Barrier，PercentDamage(200) 跳过 Shield(500)、耗尽 Barrier(80) 再扣 120 血 -> 860
        s.Overlays.Remove(immunePctOnly);
        opp.Barrier = 80;
        ActionRecord rPctPass = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)HpChangeKind.PercentDamage,
            Amount = 200
        }, ctx, false);
        bool pctBarrierOk = rPctPass.Success && opp.CurrentHp == 860 && opp.Barrier == 0 && opp.Shield == 500;

        check("percent_hook_does_not_block_fixed_and_barrier_absorbs_percent",
            blockedOk && fixedOk && pctBarrierOk,
            "blocked=" + blockedOk + ",fixed=" + fixedOk + ",pctBarrier=" + pctBarrierOk + ",hp=" + opp.CurrentHp + ",sh=" + opp.Shield + ",br=" + opp.Barrier);
    }

    private static void TestCompanionRedirectPreservesPercentDamageChannel(Action<string, bool, string> check)
    {
        // 验证：同伴转嫁(ApplyCompanionDamageRedirect)保留 PercentDamage(3) 通道，不错误折叠为 FixedDamage(2)。
        var self = MakeUnit(Side.Self, 148, 100, 1000, 300);
        var opp = MakeUnit(Side.Opp, 248, 100, 1000, 200);
        BattleState s = NewBattle(self, opp);

        var ctxOpp = new ExecContext(Side.Opp, opp, self);
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.SpawnCompanion,
            SourceSide = Side.Opp,
            SourceUnit = opp,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            Tag = "test_comp",
            Amount = 500,
            ElementId = 5,
            IntParam = 3788
        }, ctxOpp, false);

        UnitState comp = s.FindBoundCompanion(opp);

        // 本体挂 50% 伤害转嫁给同伴
        OverlayEngine.Mount(s, new Overlay
        {
            Scope = OverlayScope.Unit,
            OwnerSide = Side.Opp,
            OwnerUnitInstanceId = opp.InstanceId,
            RemainingTurns = 2,
            Kind = OverlayKind.Projection,
            HookRole = HookMatchRole.AsTarget,
            ProjField = ProjField.DamageRedirectPct,
            ProjOp = ProjectionOp.Add,
            ProjValueExpr = new IrExpr { Op = "const", ConstValue = 50 },
            SourceKey = "test:comp_redirect"
        });

        // 同伴挂“仅免疫 FixedDamage(2)”的 Hook：若转嫁正确保留 PercentDamage(3)，同伴仍应承伤 100
        OverlayEngine.Mount(s, new Overlay
        {
            Scope = OverlayScope.Unit,
            OwnerSide = Side.Opp,
            OwnerUnitInstanceId = comp.InstanceId,
            RemainingTurns = 2,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookRole = HookMatchRole.AsTarget,
            HookAction = ActionKind.ChangeHp,
            CancelAction = true,
            SourceKey = "test:comp_immune_fixed_only",
            ActiveCond = new IrExpr
            {
                Op = "binOp",
                BinOp = "==",
                Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "action" }, PropName = "subKind" },
                Right = new IrExpr { Op = "const", ConstValue = (int)HpChangeKind.FixedDamage }
            }
        });

        var ctxSelf = new ExecContext(Side.Self, self, opp);
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)HpChangeKind.PercentDamage,
            Amount = 200
        }, ctxSelf, false);

        bool sawPctRedirectRecord = false;
        for (int i = 0; i < s.History.Count; i++)
        {
            ActionRecord r = s.History[i];
            if (r.Kind == ActionKind.ChangeHp && r.TargetUnit == comp && r.IntParam == (int)HpChangeKind.PercentDamage && r.ActualDelta == 100)
            {
                sawPctRedirectRecord = true;
                break;
            }
        }

        check("companion_redirect_preserves_percent_damage_channel",
            comp != null && opp.CurrentHp == 900 && comp.CurrentHp == 400 && sawPctRedirectRecord,
            "hostHp=" + opp.CurrentHp + ",compHp=" + (comp != null ? comp.CurrentHp : -1) + ",sawPctRec=" + sawPctRedirectRecord);
    }
    private static void TestTranceAndSilenceOfficialSemantics(Action<string, bool, string> check)
    {
        // 验证：失神(29)仅令属性技能 50% 失效（不封普通攻击/第五）；沉默(30)令第五技能 100% 失效（不封普通技能）。
        var self = MakeUnit(Side.Self, 149, 100, 1000, 300);
        var opp = MakeUnit(Side.Opp, 249, 100, 1000, 200);
        var skStatus = MakeSkill(39911, SkillCategory.Status, 0, 0);
        var skFifth = MakeSkill(39912, SkillCategory.Physical, 100, 0);
        skFifth.IsFifth = true;
        var skNormAtk = MakeSkill(39913, SkillCategory.Physical, 100, 0);
        self.Skills.Add(skStatus);
        self.Skills.Add(skFifth);
        self.Skills.Add(skNormAtk);
        opp.Skills.Add(MakeSkill(39914, SkillCategory.Status, 0, 0));

        BattleState s = NewBattle(self, opp);
        s.Rng = new FixedRollRng(true); // 50% 判定命中 -> 触发失效
        var ctx = new ExecContext(Side.Opp, opp, self);

        // 施加失神(29)
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeStatus, SourceSide = Side.Opp, SourceUnit = opp, TargetSide = Side.Self, TargetUnit = self, IntParam = (int)StatusOp.Inflict, Amount = StatusSlot.Trance, IntParam2 = 2 }, ctx, false);
        ActionRecord rTranceStatus = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = skStatus }, new ExecContext(Side.Self, self, opp), false);
        int hpBeforeTranceAtk = opp.CurrentHp;
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = skNormAtk }, new ExecContext(Side.Self, self, opp), false);
        bool tranceOk = rTranceStatus.SkillInvalidated && !rTranceStatus.HitFlag && !rTranceStatus.AttackImmuned && !rTranceStatus.HitEffectsSuppressed && opp.CurrentHp < hpBeforeTranceAtk;

        // 清除失神，施加沉默(30)
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeStatus, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Self, TargetUnit = self, IntParam = (int)StatusOp.Cure, Amount = StatusSlot.Trance }, new ExecContext(Side.Self, self, opp), false);
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeStatus, SourceSide = Side.Opp, SourceUnit = opp, TargetSide = Side.Self, TargetUnit = self, IntParam = (int)StatusOp.Inflict, Amount = StatusSlot.Silence, IntParam2 = 2 }, ctx, false);

        int hpBeforeFifth = opp.CurrentHp;
        ActionRecord rSilenceFifth = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = skFifth }, new ExecContext(Side.Self, self, opp), false);
        bool fifthBlocked = rSilenceFifth.SkillInvalidated && !rSilenceFifth.HitFlag && opp.CurrentHp == hpBeforeFifth;

        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = skNormAtk }, new ExecContext(Side.Self, self, opp), false);
        bool normAllowed = opp.CurrentHp < hpBeforeFifth;

        check("trance_and_silence_official_semantics",
            tranceOk && fifthBlocked && normAllowed,
            "tranceOk=" + tranceOk + ",fifthBlocked=" + fifthBlocked + ",normAllowed=" + normAllowed);
    }

    private static void TestBurnHalvesSpecialAndBlindConfusionScope(Action<string, bool, string> check)
    {
        // 验证：烧伤(2)对特攻同样减半；失明(20)不误伤必中属性技能；混乱(10)仅对攻击技能触发 5% 自伤 50 固伤。
        var self = MakeUnit(Side.Self, 150, 100, 1000, 300);
        var opp = MakeUnit(Side.Opp, 250, 100, 1000, 200);
        var skSpec = MakeSkill(39921, SkillCategory.Special, 100, 0);
        var skStatus = MakeSkill(39922, SkillCategory.Status, 0, 0);
        self.Skills.Add(skSpec);
        self.Skills.Add(skStatus);
        opp.Skills.Add(MakeSkill(39923, SkillCategory.Status, 0, 0));

        BattleState s = NewBattle(self, opp);
        s.Rng = new FixedRollRng(true);
        var ctxSelf = new ExecContext(Side.Self, self, opp);
        var ctxOpp = new ExecContext(Side.Opp, opp, self);

        // 1) 烧伤特攻减半对照
        ActionRecord rBase = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = skSpec }, ctxSelf, false);
        int baseDmg = rBase.ActualDelta;
        opp.CurrentHp = 1000;
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeStatus, SourceSide = Side.Opp, SourceUnit = opp, TargetSide = Side.Self, TargetUnit = self, IntParam = (int)StatusOp.Inflict, Amount = StatusSlot.Burn, IntParam2 = 2 }, ctxOpp, false);
        ActionRecord rBurn = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = skSpec }, ctxSelf, false);
        bool burnSpecOk = baseDmg > 0 && rBurn.ActualDelta == baseDmg / 2;

        // 2) 失明不误伤必中属性技能，但会破必中攻击技能
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeStatus, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Self, TargetUnit = self, IntParam = (int)StatusOp.Cure, Amount = StatusSlot.CureAllSentinel }, ctxSelf, false);
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeStatus, SourceSide = Side.Opp, SourceUnit = opp, TargetSide = Side.Self, TargetUnit = self, IntParam = (int)StatusOp.Inflict, Amount = StatusSlot.Blind, IntParam2 = 2 }, ctxOpp, false);
        ActionRecord rBlindStatus = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = skStatus }, ctxSelf, false);
        ActionRecord rBlindAtk = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = skSpec }, ctxSelf, false);
        bool blindScopeOk = rBlindStatus.HitFlag && !rBlindAtk.HitFlag;

        // 3) 混乱对属性技能不自伤，对攻击技能 5% 触发 50 固伤自伤
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeStatus, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Self, TargetUnit = self, IntParam = (int)StatusOp.Cure, Amount = StatusSlot.CureAllSentinel }, ctxSelf, false);
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeStatus, SourceSide = Side.Opp, SourceUnit = opp, TargetSide = Side.Self, TargetUnit = self, IntParam = (int)StatusOp.Inflict, Amount = StatusSlot.Confusion, IntParam2 = 2 }, ctxOpp, false);
        int hpBeforeConfStatus = self.CurrentHp;
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = skStatus }, ctxSelf, false);
        bool confStatusNoSelfDmg = self.CurrentHp == hpBeforeConfStatus;
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = skSpec }, ctxSelf, false);
        bool confAtkSelfDmg = self.CurrentHp == hpBeforeConfStatus - 50;

        check("burn_halves_special_and_blind_confusion_scope",
            burnSpecOk && blindScopeOk && confStatusNoSelfDmg && confAtkSelfDmg,
            "burn=" + burnSpecOk + ",blind=" + blindScopeOk + ",confSt=" + confStatusNoSelfDmg + ",confAtk=" + confAtkSelfDmg);
    }

    private static void TestSleepWakeupAndFlammableFireTrigger(Action<string, bool, string> check)
    {
        // 验证：睡眠(8)受击惊醒；易燃(13)对火系无效，非火系受火系攻击触发烧伤(2)。
        var self = MakeUnit(Side.Self, 151, 100, 1000, 300);
        var opp = MakeUnit(Side.Opp, 251, 100, 1000, 200);
        var fireUnit = MakeUnit(Side.Opp, 252, 100, 1000, 200);
        fireUnit.BaseElementId = StatusRules.ElementFire;

        var skFire = MakeSkill(39931, SkillCategory.Special, 60, 0);
        skFire.ElementId = StatusRules.ElementFire;
        self.Skills.Add(skFire);
        opp.Skills.Add(MakeSkill(39932, SkillCategory.Status, 0, 0));

        BattleState s = NewBattle(self, opp, null, fireUnit);
        var ctxSelf = new ExecContext(Side.Self, self, opp);

        // 火系免疫易燃
        ActionRecord rFireImm = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeStatus, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = fireUnit, IntParam = (int)StatusOp.Inflict, Amount = StatusSlot.Flammable, IntParam2 = 2 }, ctxSelf, false);
        bool fireImmuneOk = !rFireImm.Success && fireUnit.Statuses.Count == 0;

        // 非火系同时挂睡眠 + 易燃，被火系技能命中后：睡眠解除 + 进入烧伤
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeStatus, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, IntParam = (int)StatusOp.Inflict, Amount = StatusSlot.Sleep, IntParam2 = 2 }, ctxSelf, false);
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeStatus, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, IntParam = (int)StatusOp.Inflict, Amount = StatusSlot.Flammable, IntParam2 = 2 }, ctxSelf, false);
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = skFire }, ctxSelf, false);

        bool stillSleep = false;
        bool hasBurn = false;
        for (int i = 0; i < opp.Statuses.Count; i++)
        {
            if (opp.Statuses[i].StatusId == StatusSlot.Sleep) stillSleep = true;
            if (opp.Statuses[i].StatusId == StatusSlot.Burn) hasBurn = true;
        }

        check("sleep_wakeup_and_flammable_fire_trigger",
            fireImmuneOk && !stillSleep && hasBurn,
            "fireImm=" + fireImmuneOk + ",stillSleep=" + stillSleep + ",hasBurn=" + hasBurn);
    }

    private static void TestDrainedGrassImmunitySwitchClearAndWeakenStack(Action<string, bool, string> check)
    {
        // 验证：寄生(4)对草系无效且对手下场清除；衰弱(11)重复施加叠加回合封顶 5。
        var self = MakeUnit(Side.Self, 152, 100, 1000, 300);
        var selfSub = MakeUnit(Side.Self, 153, 100, 1000, 250);
        var opp = MakeUnit(Side.Opp, 253, 100, 1000, 200);
        var grassOpp = MakeUnit(Side.Opp, 254, 100, 1000, 200);
        grassOpp.BaseElementId = StatusRules.ElementGrass;

        BattleState s = NewBattle(self, opp, selfSub, grassOpp);
        var ctxSelf = new ExecContext(Side.Self, self, opp);

        // 草系免疫寄生
        ActionRecord rGrassImm = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeStatus, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = grassOpp, IntParam = (int)StatusOp.Inflict, Amount = StatusSlot.Drained, IntParam2 = 5 }, ctxSelf, false);
        bool grassImmOk = !rGrassImm.Success && grassOpp.Statuses.Count == 0;

        // 非草系中寄生后，施加方(self)主动切下场 -> opp 身上的寄生立即清除
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeStatus, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, IntParam = (int)StatusOp.Inflict, Amount = StatusSlot.Drained, IntParam2 = 5 }, ctxSelf, false);
        bool hadDrained = opp.Statuses.Count == 1 && opp.Statuses[0].StatusId == StatusSlot.Drained;
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.SwitchUnit, SwitchReason = SwitchReason.Manual, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Self, TargetUnit = selfSub }, ctxSelf, false);
        bool clearedOnOppSwitch = opp.Statuses.Count == 0;

        // 衰弱叠层：2 + 2 = 4，再 + 3 封顶 5
        var ctxSub = new ExecContext(Side.Self, selfSub, opp);
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeStatus, SourceSide = Side.Self, SourceUnit = selfSub, TargetSide = Side.Opp, TargetUnit = opp, IntParam = (int)StatusOp.Inflict, Amount = StatusSlot.Weaken, IntParam2 = 2 }, ctxSub, false);
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeStatus, SourceSide = Side.Self, SourceUnit = selfSub, TargetSide = Side.Opp, TargetUnit = opp, IntParam = (int)StatusOp.Inflict, Amount = StatusSlot.Weaken, IntParam2 = 2 }, ctxSub, false);
        int stack4 = opp.Statuses.Count == 1 ? opp.Statuses[0].RemainingTurns : -1;
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeStatus, SourceSide = Side.Self, SourceUnit = selfSub, TargetSide = Side.Opp, TargetUnit = opp, IntParam = (int)StatusOp.Inflict, Amount = StatusSlot.Weaken, IntParam2 = 3 }, ctxSub, false);
        int stack5 = opp.Statuses.Count == 1 ? opp.Statuses[0].RemainingTurns : -1;
        double mul5 = StatusRules.GetDefenderStatusDamageMul(opp);

        check("drained_grass_immunity_switch_clear_and_weaken_stack",
            grassImmOk && hadDrained && clearedOnOppSwitch && stack4 == 4 && stack5 == 5 && Math.Abs(mul5 - 6.0) < 0.001,
            "grassImm=" + grassImmOk + ",had=" + hadDrained + ",cleared=" + clearedOnOppSwitch + ",s4=" + stack4 + ",s5=" + stack5 + ",mul5=" + mul5);
    }

    private static IrRule MakeStageRule(string id, RuleSource source, RuleTiming timing, StatKind stat, int delta, string targetVar)
    {
        return new IrRule
        {
            RuleId = id,
            Source = source,
            Timing = timing,
            Body = new List<IrStmt>
            {
                new IrStmt
                {
                    Op = "action",
                    ActionKind = ActionKind.ChangeStage,
                    TargetExpr = new IrExpr { Op = "var", VarName = targetVar },
                    IntParam2 = (int)stat,
                    AmountExpr = new IrExpr { Op = "const", ConstValue = delta }
                }
            }
        };
    }

    private static Overlay MakeUseSkillLockOverlay(int ownerSide, UnitState ownerUnit, string tag, int charges)
    {
        var tags = new List<string>();
        tags.Add(tag);
        return new Overlay
        {
            SourceKey = "test_" + tag + "_" + ownerSide + "_" + charges,
            OwnerSide = ownerSide,
            CasterSide = ownerSide,
            OwnerUnitInstanceId = ownerUnit.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookAction = ActionKind.UseSkill,
            HookRole = HookMatchRole.AsTarget,
            CancelAction = true,
            RemainingCharges = charges,
            Tags = tags
        };
    }

    private static void TestFourAxesOrthogonalAndSoulIsolation(Action<string, bool, string> check)
    {
        // 验证：四轴（isHit / skillInvalidated / attackImmuned / hitEffectsSuppressed）完全正交，
        // 且攻方魂印轨（RuleSource.Soul）不被技能无效、狮盔或技能命中效果失效阻断；
        // 技能轨（RuleSource.Skill）严格遵守各机制作用边界。
        var self = MakeUnit(Side.Self, 161, 100, 1000, 300);
        var opp = MakeUnit(Side.Opp, 261, 100, 1000, 200);
        self.SoulId = 88901;
        var sk = MakeSkill(39931, SkillCategory.Physical, 100, 0);
        self.Skills.Add(sk);
        opp.Skills.Add(MakeSkill(39932, SkillCategory.Status, 0, 0));

        BattleState s = NewBattle(self, opp);
        // 魂印在 BeforeAttack(+1 Atk) / OnActionHit(+1 Def) / OnActionAlways(+1 SpAtk) / AfterHit(+1 SpDef) 均独立生效
        s.Rules.SoulRules[self.SoulId] = new List<IrRule>
        {
            MakeStageRule("soul_ba", RuleSource.Soul, RuleTiming.BeforeAttack, StatKind.Atk, 1, "self"),
            MakeStageRule("soul_hit", RuleSource.Soul, RuleTiming.OnActionHit, StatKind.Def, 1, "self"),
            MakeStageRule("soul_always", RuleSource.Soul, RuleTiming.OnActionAlways, StatKind.SpAtk, 1, "self"),
            MakeStageRule("soul_after", RuleSource.Soul, RuleTiming.AfterHit, StatKind.SpDef, 1, "self")
        };
        // 技能轨在四个时机分别改变对手不同能力等级，便于观测哪些被拦截
        s.Rules.SkillRules[sk.Id] = new List<IrRule>
        {
            MakeStageRule("sk_ba", RuleSource.Skill, RuleTiming.BeforeAttack, StatKind.Atk, -1, "opp"),
            MakeStageRule("sk_hit", RuleSource.Skill, RuleTiming.OnActionHit, StatKind.Def, -1, "opp"),
            MakeStageRule("sk_always", RuleSource.Skill, RuleTiming.OnActionAlways, StatKind.SpAtk, -1, "opp"),
            MakeStageRule("sk_after", RuleSource.Skill, RuleTiming.AfterHit, StatKind.SpDef, -1, "opp")
        };

        var ctx = new ExecContext(Side.Self, self, opp);

        // 场景 A：技能无效（invalidate_skill，哑弹）-> 既不算命中也不算 MISS(isHit=false && isMiss=false)；魂印 BeforeAttack/OnActionAlways 跑，OnActionHit/AfterHit 不跑；技能全拦；无红伤
        OverlayEngine.Mount(s, MakeUseSkillLockOverlay(Side.Opp, opp, "invalidate_skill", 1));
        ActionRecord rInv = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = sk }, ctx, false);
        bool invFlags = !rInv.HitFlag && rInv.SkillInvalidated && !rInv.AttackImmuned && !rInv.HitEffectsSuppressed;
        bool invProps = !RuleEngine.ToBool(RuleEngine.ReadProp(s, rInv, "isHit", 0, ctx))
            && !RuleEngine.ToBool(RuleEngine.ReadProp(s, rInv, "isMiss", 0, ctx))
            && RuleEngine.ToBool(RuleEngine.ReadProp(s, rInv, "skillInvalidated", 0, ctx))
            && !RuleEngine.ToBool(RuleEngine.ReadProp(s, rInv, "attackImmuned", 0, ctx))
            && !RuleEngine.ToBool(RuleEngine.ReadProp(s, rInv, "hitEffectsSuppressed", 0, ctx));
        bool invSoul = self.Stages[(int)StatKind.Atk] == 1 && self.Stages[(int)StatKind.Def] == 0 && self.Stages[(int)StatKind.SpAtk] == 1 && self.Stages[(int)StatKind.SpDef] == 0;
        bool invSkill = opp.Stages[(int)StatKind.Atk] == 0 && opp.Stages[(int)StatKind.Def] == 0 && opp.Stages[(int)StatKind.SpAtk] == 0 && opp.Stages[(int)StatKind.SpDef] == 0 && opp.CurrentHp == 1000;

        // 重置能力等级
        for (int i = 0; i < 6; i++) { self.Stages[i] = 0; opp.Stages[i] = 0; }

        // 场景 B：狮盔（attack_immune，防御侧抗毒罩）-> isHit=true && isMiss=false；魂印 4 个时机全跑；技能 BeforeAttack/OnActionHit/OnActionAlways/AfterHit 整招全拦且无红伤
        OverlayEngine.Mount(s, MakeUseSkillLockOverlay(Side.Opp, opp, "attack_immune", 1));
        ActionRecord rImm = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = sk }, ctx, false);
        bool immFlags = rImm.HitFlag && !RuleEngine.ToBool(RuleEngine.ReadProp(s, rImm, "isMiss", 0, ctx)) && !rImm.SkillInvalidated && rImm.AttackImmuned && !rImm.HitEffectsSuppressed;
        bool immSoul = self.Stages[(int)StatKind.Atk] == 1 && self.Stages[(int)StatKind.Def] == 1 && self.Stages[(int)StatKind.SpAtk] == 1 && self.Stages[(int)StatKind.SpDef] == 1;
        bool immSkill = opp.Stages[(int)StatKind.Atk] == 0 && opp.Stages[(int)StatKind.Def] == 0 && opp.Stages[(int)StatKind.SpAtk] == 0 && opp.Stages[(int)StatKind.SpDef] == 0 && opp.CurrentHp == 1000;

        // 重置能力等级
        for (int i = 0; i < 6; i++) { self.Stages[i] = 0; opp.Stages[i] = 0; }

        // 场景 C：技能命中效果失效（suppress_hit_effects）-> isHit=true && isMiss=false；魂印 4 个时机全跑；红伤照出；技能 BeforeAttack & OnActionAlways 放行，仅 OnActionHit/AfterHit 被拦
        OverlayEngine.Mount(s, MakeUseSkillLockOverlay(Side.Opp, opp, "suppress_hit_effects", 1));
        ActionRecord rSup = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = sk }, ctx, false);
        bool supFlags = rSup.HitFlag && !RuleEngine.ToBool(RuleEngine.ReadProp(s, rSup, "isMiss", 0, ctx)) && !rSup.SkillInvalidated && !rSup.AttackImmuned && rSup.HitEffectsSuppressed;
        bool supSoul = self.Stages[(int)StatKind.Atk] == 1 && self.Stages[(int)StatKind.Def] == 1 && self.Stages[(int)StatKind.SpAtk] == 1 && self.Stages[(int)StatKind.SpDef] == 1;
        bool supSkill = opp.Stages[(int)StatKind.Atk] == -1 && opp.Stages[(int)StatKind.Def] == 0 && opp.Stages[(int)StatKind.SpAtk] == -1 && opp.Stages[(int)StatKind.SpDef] == 0 && opp.CurrentHp < 1000;

        // 场景 D：真正 MISS（非必中技能被闪避）-> isHit=false && isMiss=true && skillInvalidated=false（与哑弹严格区分）
        var skNonGuar = MakeSkill(39932, SkillCategory.Physical, 100, 0);
        skNonGuar.IsGuaranteedHit = false;
        OverlayEngine.Mount(s, MakeUseSkillLockOverlay(Side.Opp, opp, "dodge", 1));
        ActionRecord rMiss = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = skNonGuar }, ctx, false);
        bool missProps = !RuleEngine.ToBool(RuleEngine.ReadProp(s, rMiss, "isHit", 0, ctx))
            && RuleEngine.ToBool(RuleEngine.ReadProp(s, rMiss, "isMiss", 0, ctx))
            && !RuleEngine.ToBool(RuleEngine.ReadProp(s, rMiss, "skillInvalidated", 0, ctx));

        check("four_axes_orthogonal_and_soul_isolation",
            invFlags && invProps && invSoul && invSkill && immFlags && immSoul && immSkill && supFlags && supSoul && supSkill && missProps,
            "inv=" + (invFlags && invProps && invSoul && invSkill) + ",imm=" + (immFlags && immSoul && immSkill) + ",sup=" + (supFlags && supSoul && supSkill) + ",miss=" + missProps);
    }

    private static void TestLionHelmetVsInvalidateVsSuppressAfterBeingHitAndSleep(Action<string, bool, string> check)
    {
        // 验证：受击轨（AfterBeingHit 与睡眠受击惊醒）在技能无效/MISS 时不触发，在狮盔与技能命中效果失效时正常触发；
        // 且技能命中效果失效不阻断提前施加的叠加层附带固伤。
        var self = MakeUnit(Side.Self, 162, 100, 1000, 300);
        var opp = MakeUnit(Side.Opp, 262, 100, 1000, 200);
        opp.SoulId = 88902;
        var sk = MakeSkill(39933, SkillCategory.Physical, 100, 0);
        self.Skills.Add(sk);
        opp.Skills.Add(MakeSkill(39934, SkillCategory.Status, 0, 0));

        BattleState s = NewBattle(self, opp);
        // 守方魂印：受击反馈（AfterBeingHit 时自身速度 +1）
        s.Rules.SoulRules[opp.SoulId] = new List<IrRule>
        {
            MakeStageRule("def_being_hit", RuleSource.Soul, RuleTiming.AfterBeingHit, StatKind.Speed, 1, "self")
        };
        var ctxSelf = new ExecContext(Side.Self, self, opp);

        // 1) 技能无效：不触发 AfterBeingHit，也不惊醒睡眠
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeStatus, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, IntParam = (int)StatusOp.Inflict, Amount = StatusSlot.Sleep, IntParam2 = 2 }, ctxSelf, false);
        OverlayEngine.Mount(s, MakeUseSkillLockOverlay(Side.Opp, opp, "invalidate_skill", 1));
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = sk }, ctxSelf, false);
        bool invNoBeingHit = opp.Stages[(int)StatKind.Speed] == 0 && opp.Statuses.Count == 1 && opp.Statuses[0].StatusId == StatusSlot.Sleep;

        // 2) 狮盔（attack_immune）：挡红伤，但触发 AfterBeingHit 且惊醒睡眠
        OverlayEngine.Mount(s, MakeUseSkillLockOverlay(Side.Opp, opp, "attack_immune", 1));
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = sk }, ctxSelf, false);
        bool immTriggersBeingHit = opp.Stages[(int)StatKind.Speed] == 1 && opp.Statuses.Count == 0 && opp.CurrentHp == 1000;

        // 3) 技能命中效果失效（suppress_hit_effects）：出红伤 + 触发 AfterBeingHit + 提前挂载的叠加层附带固伤照常生效
        opp.Stages[(int)StatKind.Speed] = 0;
        var buffTags = new List<string>();
        buffTags.Add("test_prebuff_fixed");
        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "test_prebuff_fixed_dmg",
            OwnerSide = Side.Self,
            CasterSide = Side.Self,
            OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.After,
            HookAction = ActionKind.UseSkill,
            HookRole = HookMatchRole.AsSource,
            RemainingTurns = 2,
            Tags = buffTags,
            OnSuccess = new List<IrStmt>
            {
                new IrStmt
                {
                    Op = "action",
                    ActionKind = ActionKind.ChangeHp,
                    TargetExpr = new IrExpr { Op = "var", VarName = "opp" },
                    IntParam = (int)HpChangeKind.FixedDamage,
                    AmountExpr = new IrExpr { Op = "const", ConstValue = 77 }
                }
            }
        });
        OverlayEngine.Mount(s, MakeUseSkillLockOverlay(Side.Opp, opp, "suppress_hit_effects", 1));
        int hpBeforeSup = opp.CurrentHp;
        ActionRecord rSup = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = sk }, ctxSelf, false);
        bool supOk = opp.Stages[(int)StatKind.Speed] == 1 && rSup.ActualDelta > 0 && opp.CurrentHp == hpBeforeSup - rSup.ActualDelta - 77;

        check("lion_helmet_vs_invalidate_vs_suppress_after_being_hit_and_sleep",
            invNoBeingHit && immTriggersBeingHit && supOk,
            "invNo=" + invNoBeingHit + ",immYes=" + immTriggersBeingHit + ",supOk=" + supOk);
    }

    private static void TestMultiOverlayAllConsumeCharges(Action<string, bool, string> check)
    {
        // 验证「淬毒子弹」因果链与次数消耗矩阵：
        // 1) 技能无效(哑弹)：不消耗去毒、闪避、狮盔；
        // 2) 发射端去毒 + 闪避(MISS)：去毒与闪避各扣 1 次，狮盔保留不扣；
        // 3) 命中且去毒 + 狮盔共存：去毒与狮盔一起各扣 1 次；
        // 4) 同类多叠加层（双狮盔 / 双 endure）按挂载顺序每次仅消耗 1 层。
        var self = MakeUnit(Side.Self, 163, 100, 1000, 300);
        var opp = MakeUnit(Side.Opp, 263, 100, 1000, 200);
        var sk = MakeSkill(39935, SkillCategory.Physical, 100, 0);
        sk.IsGuaranteedHit = false;
        self.Skills.Add(sk);
        opp.Skills.Add(MakeSkill(39936, SkillCategory.Status, 0, 0));

        BattleState s = NewBattle(self, opp);
        var ctx = new ExecContext(Side.Self, self, opp);

        // 1) 技能无效(哑弹) -> 仅扣 invalidate_skill，去毒/闪避/狮盔全部保留
        Overlay ovInv = MakeUseSkillLockOverlay(Side.Opp, opp, "invalidate_skill", 1);
        ovInv.SourceKey = "cross_inv";
        Overlay ovSup = MakeUseSkillLockOverlay(Side.Opp, opp, "suppress_hit_effects", 1);
        ovSup.SourceKey = "cross_sup";
        Overlay ovDodge = MakeUseSkillLockOverlay(Side.Opp, opp, "dodge", 1);
        ovDodge.SourceKey = "cross_dodge";
        Overlay ovImm = MakeUseSkillLockOverlay(Side.Opp, opp, "attack_immune", 1);
        ovImm.SourceKey = "cross_imm";
        OverlayEngine.Mount(s, ovInv);
        OverlayEngine.Mount(s, ovSup);
        OverlayEngine.Mount(s, ovDodge);
        OverlayEngine.Mount(s, ovImm);
        ActionRecord rInv = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = sk }, ctx, false);
        bool invPreservesAll = rInv.SkillInvalidated && !rInv.HitFlag && !rInv.HitEffectsSuppressed && !rInv.AttackImmuned
            && !s.Overlays.Contains(ovInv) && s.Overlays.Contains(ovSup) && s.Overlays.Contains(ovDodge) && s.Overlays.Contains(ovImm);

        // 2) 下一击未失效但被闪避(MISS) -> 发射端去毒扣 1 次、闪避扣 1 次，防御侧狮盔保留
        ActionRecord rMiss = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = sk }, ctx, false);
        bool missConsumesSupAndDodgeOnly = !rMiss.SkillInvalidated && !rMiss.HitFlag && rMiss.HitEffectsSuppressed && !rMiss.AttackImmuned
            && !s.Overlays.Contains(ovSup) && !s.Overlays.Contains(ovDodge) && s.Overlays.Contains(ovImm);

        // 3) 补挂 1 次去毒后命中 -> 去毒与先前保留的狮盔一起各扣 1 次
        Overlay ovSup2 = MakeUseSkillLockOverlay(Side.Opp, opp, "suppress_hit_effects", 1);
        ovSup2.SourceKey = "cross_sup_2";
        OverlayEngine.Mount(s, ovSup2);
        ActionRecord rHitLion = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = sk }, ctx, false);
        bool hitConsumesSupAndImm = !rHitLion.SkillInvalidated && rHitLion.HitFlag && rHitLion.HitEffectsSuppressed && rHitLion.AttackImmuned
            && !s.Overlays.Contains(ovSup2) && !s.Overlays.Contains(ovImm);
        bool crossAllConsumed = invPreservesAll && missConsumesSupAndDodgeOnly && hitConsumesSupAndImm;

        // 2) 同类叠加层按序逐次消耗：双狮盔（各 1 次）叠加为 2 次 -> 第 1 击仅消耗第 1 层，第 2 击再消耗第 2 层
        Overlay ovImm1 = MakeUseSkillLockOverlay(Side.Opp, opp, "attack_immune", 1);
        ovImm1.SourceKey = "same_imm_1";
        Overlay ovImm2 = MakeUseSkillLockOverlay(Side.Opp, opp, "attack_immune", 1);
        ovImm2.SourceKey = "same_imm_2";
        OverlayEngine.Mount(s, ovImm1);
        OverlayEngine.Mount(s, ovImm2);
        ActionRecord rSame1 = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = sk }, ctx, false);
        bool firstOnlyOne = rSame1.AttackImmuned && !s.Overlays.Contains(ovImm1) && s.Overlays.Contains(ovImm2);
        ActionRecord rSame2 = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = sk }, ctx, false);
        bool sameAllConsumed = firstOnlyOne && rSame2.AttackImmuned && !s.Overlays.Contains(ovImm2);

        // 3) 对照：两个 endure（各 1 次）在一次致死扣血时应短路仅扣 1 个
        var endTags1 = new List<string>();
        endTags1.Add("endure");
        var ovEnd1 = new Overlay { SourceKey = "end_1", OwnerSide = Side.Opp, CasterSide = Side.Opp, OwnerUnitInstanceId = opp.InstanceId, Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal, Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before, HookAction = ActionKind.ChangeHp, HookRole = HookMatchRole.AsTarget, CancelAction = true, RemainingCharges = 1, Tags = endTags1 };
        var endTags2 = new List<string>();
        endTags2.Add("endure");
        var ovEnd2 = new Overlay { SourceKey = "end_2", OwnerSide = Side.Opp, CasterSide = Side.Opp, OwnerUnitInstanceId = opp.InstanceId, Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal, Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before, HookAction = ActionKind.ChangeHp, HookRole = HookMatchRole.AsTarget, CancelAction = true, RemainingCharges = 1, Tags = endTags2 };
        OverlayEngine.Mount(s, ovEnd1);
        OverlayEngine.Mount(s, ovEnd2);
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeHp, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, IntParam = (int)HpChangeKind.RedDamage, Amount = 9999 }, ctx, false);
        bool endureShortCircuit = opp.CurrentHp == 1 && (!s.Overlays.Contains(ovEnd1) && s.Overlays.Contains(ovEnd2));

        check("multi_overlay_all_consume_charges",
            crossAllConsumed && sameAllConsumed && endureShortCircuit,
            "cross=" + crossAllConsumed + ",same=" + sameAllConsumed + ",endure=" + endureShortCircuit);
    }

    private static void TestIgnoreAttackImmuneBoundaryIsolation(Action<string, bool, string> check)
    {
        // 验证：无视对手免疫攻击（ignoreTags: ["attack_immune"]）仅穿透狮盔（attack_immune），
        // 绝不穿透封属/攻无效（invalidate_skill）或技能命中效果失效（suppress_hit_effects）。
        var self = MakeUnit(Side.Self, 164, 100, 1000, 300);
        var opp = MakeUnit(Side.Opp, 264, 100, 1000, 200);
        var sk = MakeSkill(39937, SkillCategory.Physical, 100, 0);
        self.Skills.Add(sk);
        opp.Skills.Add(MakeSkill(39938, SkillCategory.Status, 0, 0));

        BattleState s = NewBattle(self, opp);
        var ctx = new ExecContext(Side.Self, self, opp);

        // 攻方挂载 ignoreTags: ["attack_immune"]
        var igTags = new List<string>();
        igTags.Add("attack_immune");
        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "test_pierce_attack_immune",
            OwnerSide = Side.Self,
            CasterSide = Side.Self,
            OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L2_Pierce,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.After,
            HookAction = ActionKind.UseSkill,
            HookRole = HookMatchRole.AsSource,
            RemainingTurns = 3,
            IgnoreTags = igTags
        });

        // 1) 穿透狮盔（attack_immune）：消耗守方狮盔且正常造成红伤，AttackImmuned == false
        Overlay ovImm = MakeUseSkillLockOverlay(Side.Opp, opp, "attack_immune", 1);
        ovImm.SourceKey = "target_lion";
        OverlayEngine.Mount(s, ovImm);
        int hp1 = opp.CurrentHp;
        ActionRecord r1 = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = sk }, ctx, false);
        bool piercedLion = !r1.AttackImmuned && r1.ActualDelta > 0 && opp.CurrentHp < hp1 && !s.Overlays.Contains(ovImm);

        // 2) 不穿透攻无效（invalidate_skill）
        Overlay ovInv = MakeUseSkillLockOverlay(Side.Opp, opp, "invalidate_skill", 1);
        ovInv.SourceKey = "target_inv";
        OverlayEngine.Mount(s, ovInv);
        int hp2 = opp.CurrentHp;
        ActionRecord r2 = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = sk }, ctx, false);
        bool blockedByInv = r2.SkillInvalidated && r2.ActualDelta == 0 && opp.CurrentHp == hp2;

        // 3) 不穿透技能命中效果失效（suppress_hit_effects）
        Overlay ovSup = MakeUseSkillLockOverlay(Side.Opp, opp, "suppress_hit_effects", 1);
        ovSup.SourceKey = "target_sup";
        OverlayEngine.Mount(s, ovSup);
        ActionRecord r3 = ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.UseSkill, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Skill = sk }, ctx, false);
        bool blockedBySup = r3.HitEffectsSuppressed && !r3.AttackImmuned;

        check("ignore_attack_immune_boundary_isolation",
            piercedLion && blockedByInv && blockedBySup,
            "piercedLion=" + piercedLion + ",blockedByInv=" + blockedByInv + ",blockedBySup=" + blockedBySup);
    }

    // -------------------------------------------------------------------------
    // V1.0.3: 回合中途被先手扣至 0 PP 不跳过当回合已选技能；特例（如 #39）由 Before(UseSkill) + skill.currentPp <= 0 显式拦截
    // -------------------------------------------------------------------------
    private static void TestMidTurnPpDrainDoesNotSkipUnlessExplicitHook(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 7711, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 7712, 100, 1000, 150);
        opp.Skills.Add(MakeSkill(77120, SkillCategory.Physical, 80, 0));
        var s = NewBattle(self, opp);
        var sk = opp.Skills[0];
        sk.CurrentPp = 1;

        // 1) 普通降 PP：先手将后手已选技能扣至 0 PP -> 后手本回合仍照常出招，PP 钳位在 0
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangePp,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            Skill = sk,
            IntParam = (int)PpOp.Delta,
            Amount = -2
        }, new ExecContext(Side.Self, self, opp), false);
        bool drainedToZero = sk.CurrentPp == 0;

        int selfHpBefore = self.CurrentHp;
        var recNormal = TurnClock.Phase4Or5_ExecuteAction(s, Side.Opp, sk);
        bool normalExecuted = recNormal.Success && self.CurrentHp < selfHpBefore && sk.CurrentPp == 0;

        // 2) dryRun 选招校验：0 PP 技能在下回合选招期仍返回 InvalidTarget
        var dryRec = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.UseSkill,
            SourceSide = Side.Opp,
            SourceUnit = opp,
            TargetSide = Side.Self,
            TargetUnit = self,
            Skill = sk
        }, new ExecContext(Side.Opp, opp, self), true);
        bool dryRunBlocked = dryRec.Outcome == ActionOutcome.InvalidTarget;

        // 3) #39 范式：显式挂 Before(UseSkill) CancelAction + ActiveCond(skill.currentPp <= 0)
        //    - 所选技能 PP == 0 -> 拦截跳过（Pierced，不造成伤害）
        //    - 所选技能 PP > 0  -> 放行出招（Succeeded，造成伤害）
        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "test_eff39_zero_pp_block",
            OwnerSide = Side.Opp,
            CasterSide = Side.Self,
            OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookAction = ActionKind.UseSkill,
            HookRole = HookMatchRole.AsSource,
            CancelAction = true,
            RemainingTurns = 1,
            RemainingCharges = 1,
            ActiveCond = new IrExpr
            {
                Op = "binOp",
                BinOp = "<=",
                Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "currentSkill" }, PropName = "currentPp" },
                Right = new IrExpr { Op = "const", ConstValue = 0 }
            }
        });
        int hpBeforeEff39Zero = self.CurrentHp;
        var recEff39Zero = TurnClock.Phase4Or5_ExecuteAction(s, Side.Opp, sk);
        bool eff39BlockedZero = recEff39Zero.Outcome == ActionOutcome.Pierced && self.CurrentHp == hpBeforeEff39Zero;

        // 再挂一次同样的 Overlay，但此时 opp 选中的技能还有 2 PP -> 必须放行
        sk.CurrentPp = 2;
        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "test_eff39_zero_pp_block_2",
            OwnerSide = Side.Opp,
            CasterSide = Side.Self,
            OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookAction = ActionKind.UseSkill,
            HookRole = HookMatchRole.AsSource,
            CancelAction = true,
            RemainingTurns = 1,
            RemainingCharges = 1,
            ActiveCond = new IrExpr
            {
                Op = "binOp",
                BinOp = "<=",
                Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "currentSkill" }, PropName = "currentPp" },
                Right = new IrExpr { Op = "const", ConstValue = 0 }
            }
        });
        int hpBeforeEff39Pos = self.CurrentHp;
        var recEff39Pos = TurnClock.Phase4Or5_ExecuteAction(s, Side.Opp, sk);
        bool eff39AllowedPos = recEff39Pos.Success && self.CurrentHp < hpBeforeEff39Pos && sk.CurrentPp == 1;

        check("mid_turn_pp_drain_does_not_skip_unless_explicit_hook",
            drainedToZero && normalExecuted && dryRunBlocked && eff39BlockedZero && eff39AllowedPos,
            "zero=" + drainedToZero + ",norm=" + normalExecuted + ",dry=" + dryRunBlocked + ",e39Blk=" + eff39BlockedZero + ",e39Pass=" + eff39AllowedPos);
    }

    // -------------------------------------------------------------------------
    // V1.0.3: 双弹控（#191 vs #191）遇 #1255 控场：双方均免疫且不死循环，重入锁仅禁二次反弹不废除 CancelAction 免疫
    // -------------------------------------------------------------------------
    private static void TestDoubleReflectStatusImmunityNoBypass(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 7721, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 7722, 100, 1000, 150);
        var s = NewBattle(self, opp);

        for (int side = 0; side < Side.Count; side++)
        {
            var host = s.ActiveUnit(side);
            var tags = new List<string> { "turn_effect", "immune_status", "reflect_status", "display:eff_191" };
            OverlayEngine.Mount(s, new Overlay
            {
                SourceKey = "test_191_" + side,
                OwnerSide = side,
                CasterSide = side,
                OwnerUnitInstanceId = host.InstanceId,
                Scope = OverlayScope.Unit,
                Layer = PriorityLayer.L1_Normal,
                Kind = OverlayKind.ActionHook,
                HookPhase = HookPhase.Before,
                HookAction = ActionKind.ChangeStatus,
                HookRole = HookMatchRole.AsTarget,
                CancelAction = true,
                RemainingTurns = 3,
                ActiveCond = new IrExpr
                {
                    Op = "binOp",
                    BinOp = "==",
                    Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "action" }, PropName = "subKind" },
                    Right = new IrExpr { Op = "const", ConstValue = (int)StatusOp.Inflict }
                },
                OnSuccess = new List<IrStmt>
                {
                    new IrStmt
                    {
                        Op = "action",
                        ActionKind = ActionKind.ChangeStatus,
                        TargetExpr = new IrExpr { Op = "var", VarName = "opp" },
                        IntParam = (int)StatusOp.Inflict,
                        AmountExpr = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "action" }, PropName = "amount" },
                        TurnsExpr = new IrExpr { Op = "const", ConstValue = 2 }
                    }
                },
                Tags = tags
            });
        }

        // opp 发起异常（模拟 #1255 控场）打向 self
        var rec = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeStatus,
            SourceSide = Side.Opp,
            SourceUnit = opp,
            TargetSide = Side.Self,
            TargetUnit = self,
            IntParam = (int)StatusOp.Inflict,
            Amount = StatusSlot.Fear,
            IntParam2 = 2
        }, new ExecContext(Side.Opp, opp, self), false);

        bool blocked = rec.Outcome == ActionOutcome.Pierced;
        bool selfClean = self.Statuses.Count == 0;
        bool oppClean = opp.Statuses.Count == 0;
        check("double_reflect_status_immunity_no_bypass",
            blocked && selfClean && oppClean,
            "blocked=" + blocked + ",selfSt=" + self.Statuses.Count + ",oppSt=" + opp.Statuses.Count);
    }

    // -------------------------------------------------------------------------
    // KB-01: 白伤 DoT（L1_Normal）不击穿默认 L1_Normal endure，同时依然穿透普通护盾/恒定护盾
    // -------------------------------------------------------------------------
    private static void TestKb01WhiteDotRespectsEndure(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 8001, 100, 500, 200);
        var opp = MakeUnit(Side.Opp, 8002, 100, 500, 150);
        self.CurrentHp = 50;
        self.Shield = 500;
        self.Barrier = 500;
        var s = NewBattle(self, opp);

        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "kb01_endure",
            OwnerSide = Side.Self,
            CasterSide = Side.Self,
            OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookAction = ActionKind.ChangeHp,
            HookRole = HookMatchRole.AsTarget,
            CancelAction = true,
            RemainingTurns = 2,
            RemainingCharges = 1,
            Tags = new List<string> { "endure" }
        });

        // 施加中毒(1)并在 Phase 6.2 兜底结算白伤 DoT（1/8 MaxHp = 62 > 50）
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeStatus,
            SourceSide = Side.Opp,
            SourceUnit = opp,
            TargetSide = Side.Self,
            TargetUnit = self,
            IntParam = (int)StatusOp.Inflict,
            Amount = StatusSlot.Poison,
            IntParam2 = 2
        }, new ExecContext(Side.Opp, opp, self), false);

        TurnClock.Phase6And7_EndTurn(s);

        bool survivedAt1 = self.CurrentHp == 1 && !s.BattleEnded;
        bool shieldUntouched = self.Shield == 500 && self.Barrier == 500;
        check("kb01_white_dot_respects_endure",
            survivedAt1 && shieldUntouched,
            "hp=" + self.CurrentHp + ",ended=" + s.BattleEnded + ",sh=" + self.Shield + ",br=" + self.Barrier);
    }

    // -------------------------------------------------------------------------
    // KB-02: 攻击技能命中施加睡眠(8)不被同招 After(UseSkill) 当场打醒，下一招攻击才会打醒
    // -------------------------------------------------------------------------
    private static void TestKb02AttackInflictSleepNotWokenBySameMove(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 8011, 100, 1000, 200);
        self.Skills.Add(MakeSkill(80110, SkillCategory.Special, 80, 0));
        var opp = MakeUnit(Side.Opp, 8012, 100, 1000, 150);
        var s = NewBattle(self, opp);

        var sleepSkill = self.Skills[0];
        sleepSkill.Category = SkillCategory.Special;
        sleepSkill.Power = 80;
        sleepSkill.BaseAccuracyPct = 100;
        sleepSkill.IsGuaranteedHit = true;

        s.Rules.SkillRules[sleepSkill.Id] = new List<IrRule>
        {
            new IrRule
            {
                RuleId = "kb02_inflict_sleep",
                Source = RuleSource.Skill,
                Timing = RuleTiming.OnActionHit,
                Body = new List<IrStmt>
                {
                    new IrStmt
                    {
                        Op = "action",
                        ActionKind = ActionKind.ChangeStatus,
                        TargetExpr = new IrExpr { Op = "var", VarName = "opp" },
                        IntParam = (int)StatusOp.Inflict,
                        AmountExpr = new IrExpr { Op = "const", ConstValue = StatusSlot.Sleep },
                        TurnsExpr = new IrExpr { Op = "const", ConstValue = 2 }
                    }
                }
            }
        };

        TurnClock.Phase4Or5_ExecuteAction(s, Side.Self, sleepSkill);
        bool stillAsleepAfterInflict = opp.Statuses.Exists(e => e.StatusId == StatusSlot.Sleep);

        // 下一次普通攻击命中后，sleep_wakeup 正常打醒
        var normalAtk = new SkillState { Id = 80199, Category = SkillCategory.Physical, Power = 40, MaxPp = 10, CurrentPp = 10, BaseAccuracyPct = 100, IsGuaranteedHit = true };
        self.Skills.Add(normalAtk);
        TurnClock.Phase4Or5_ExecuteAction(s, Side.Self, normalAtk);
        bool wokenByNextAttack = !opp.Statuses.Exists(e => e.StatusId == StatusSlot.Sleep);

        check("kb02_attack_inflict_sleep_not_woken_by_same_move",
            stillAsleepAfterInflict && wokenByNextAttack,
            "asleep1=" + stillAsleepAfterInflict + ",woken2=" + wokenByNextAttack);
    }

    // -------------------------------------------------------------------------
    // KB-03: 在场最后一只精灵阵亡时，OnDeath 期间显式自救复活（ReviveUnit IntParam=2）恢复至指定 HP、保留场上状态且复位 BattleEnded
    // -------------------------------------------------------------------------
    private static void TestKb03InFieldSelfReviveDuringOnDeath(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 8021, 100, 500, 200);
        self.Skills.Add(MakeSkill(80210, SkillCategory.Physical, 80, 0));
        self.SoulIconId = 8021;
        self.Stages[(int)StatKind.Atk] = 2;
        self.Skills[0].CurrentPp = 3;
        var opp = MakeUnit(Side.Opp, 8022, 100, 500, 150);
        opp.SoulIconId = 8022;
        var s = NewBattle(self, opp);

        s.Rules.SoulIconRules[8021] = new List<IrRule>
        {
            new IrRule
            {
                RuleId = "kb03_self_revive",
                Source = RuleSource.Soul,
                Timing = RuleTiming.OnDeath,
                Body = new List<IrStmt>
                {
                    new IrStmt
                    {
                        Op = "action",
                        ActionKind = ActionKind.ReviveUnit,
                        TargetExpr = new IrExpr { Op = "var", VarName = "self" },
                        IntParam = 2,
                        AmountExpr = new IrExpr { Op = "const", ConstValue = 1 }
                    }
                }
            }
        };

        // 若对手 OnKill 误触发则给对手加攻 +1
        s.Rules.SoulIconRules[8022] = new List<IrRule>
        {
            new IrRule
            {
                RuleId = "kb03_opp_on_kill_probe",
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
            }
        };

        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Opp,
            SourceUnit = opp,
            TargetSide = Side.Self,
            TargetUnit = self,
            IntParam = (int)HpChangeKind.FixedDamage,
            Amount = 600
        }, new ExecContext(Side.Opp, opp, self), false);

        bool revivedOk = self.CurrentHp == 1 && !s.BattleEnded;
        bool statePreserved = self.Stages[(int)StatKind.Atk] == 2 && self.Skills[0].CurrentPp == 3;
        bool onKillSkipped = opp.Stages[(int)StatKind.Atk] == 0;
        check("kb03_in_field_self_revive_during_on_death",
            revivedOk && statePreserved && onKillSkipped,
            "hp=" + self.CurrentHp + ",ended=" + s.BattleEnded + ",atk=" + self.Stages[(int)StatKind.Atk] + ",pp=" + self.Skills[0].CurrentPp + ",oppAtk=" + opp.Stages[(int)StatKind.Atk]);
    }

    // -------------------------------------------------------------------------
    // KB-05: Execute 钩子循环内动态重检 IsOverlaySuppressed（前序钩子挂载 Suppress(Hooks) 后同阶段后续钩子被跳过）
    // -------------------------------------------------------------------------
    private static void TestKb05DynamicSuppressSkipsRemainingHooksInSamePhase(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 8041, 100, 1000, 200);
        self.Skills.Add(MakeSkill(80410, SkillCategory.Physical, 80, 0));
        var opp = MakeUnit(Side.Opp, 8042, 100, 1000, 150);
        var s = NewBattle(self, opp);

        // 先挂载的高优先级 After(UseSkill) 钩子：触发时给 opp 挂 Suppress(Hooks)
        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "kb05_first_suppressor",
            OwnerSide = Side.Self,
            CasterSide = Side.Self,
            OwnerUnitInstanceId = self.InstanceId,
            CasterUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L2_Pierce,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.After,
            HookAction = ActionKind.UseSkill,
            HookRole = HookMatchRole.AsSource,
            RemainingTurns = 2,
            OnSuccess = new List<IrStmt>
            {
                new IrStmt
                {
                    Op = "action",
                    ActionKind = ActionKind.ChangeOverlay,
                    TargetExpr = new IrExpr { Op = "var", VarName = "opp" },
                    IntParam = (int)OverlayOp.Mount,
                    OverlaySpec = new IrOverlaySpec
                    {
                        Scope = OverlayScope.Unit,
                        Kind = OverlayKind.Suppress,
                        SuppressMask = SuppressFlags.Hooks,
                        Turns = 1
                    }
                }
            }
        });

        // 同阶段后续钩子（opp 施加，低一层）：若未被动态压制则给 opp 加攻 +1
        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "kb05_second_opp_hook",
            OwnerSide = Side.Opp,
            CasterSide = Side.Opp,
            OwnerUnitInstanceId = opp.InstanceId,
            CasterUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.After,
            HookAction = ActionKind.UseSkill,
            HookRole = HookMatchRole.AsTarget,
            RemainingTurns = 2,
            OnSuccess = new List<IrStmt>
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

        var sk = self.Skills[0];
        sk.IsGuaranteedHit = true;
        TurnClock.Phase4Or5_ExecuteAction(s, Side.Self, sk);

        check("kb05_dynamic_suppress_skips_remaining_hooks_in_same_phase",
            opp.Stages[(int)StatKind.Atk] == 0,
            "oppAtkStage=" + opp.Stages[(int)StatKind.Atk]);
    }

    // -------------------------------------------------------------------------
    // KB-06: Phase 7.1 回扫先手侧在后手侧回合末期间新挂载的 turns=1 OnTurnEnd 叠加层
    // -------------------------------------------------------------------------
    private static void TestKb06Phase71RescansNewlyMountedTurnEndOverlay(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 8051, 100, 100, 300); // 先手
        var opp = MakeUnit(Side.Opp, 8052, 100, 500, 100);   // 后手
        opp.SoulIconId = 8052;
        var s = NewBattle(self, opp);

        // 先手侧挂 endure：触发时给自己挂一个 turns=1 的 OnTurnEnd 叠加层（令对手害怕）
        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "kb06_self_endure",
            OwnerSide = Side.Self,
            CasterSide = Side.Self,
            OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookAction = ActionKind.ChangeHp,
            HookRole = HookMatchRole.AsTarget,
            CancelAction = true,
            RemainingTurns = 2,
            RemainingCharges = 1,
            Tags = new List<string> { "endure" },
            OnSuccess = new List<IrStmt>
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
                        Kind = OverlayKind.ActionHook,
                        Turns = 1,
                        OnTurnEnd = new List<IrStmt>
                        {
                            new IrStmt
                            {
                                Op = "action",
                                ActionKind = ActionKind.ChangeStatus,
                                TargetExpr = new IrExpr { Op = "var", VarName = "opp" },
                                IntParam = (int)StatusOp.Inflict,
                                AmountExpr = new IrExpr { Op = "const", ConstValue = StatusSlot.Fear },
                                TurnsExpr = new IrExpr { Op = "const", ConstValue = 2 }
                            }
                        }
                    }
                }
            }
        });

        // 后手侧在 OnTurnEnd 打先手 200 固伤，触发先手 endure
        s.Rules.SoulIconRules[8052] = new List<IrRule>
        {
            new IrRule
            {
                RuleId = "kb06_opp_turn_end_dmg",
                Source = RuleSource.Soul,
                Timing = RuleTiming.OnTurnEnd,
                Body = new List<IrStmt>
                {
                    new IrStmt
                    {
                        Op = "action",
                        ActionKind = ActionKind.ChangeHp,
                        TargetExpr = new IrExpr { Op = "var", VarName = "opp" },
                        IntParam = (int)HpChangeKind.FixedDamage,
                        AmountExpr = new IrExpr { Op = "const", ConstValue = 200 }
                    }
                }
            }
        };

        TurnClock.Phase6And7_EndTurn(s);
        bool ok = self.CurrentHp == 1 && opp.Statuses.Exists(e => e.StatusId == StatusSlot.Fear);
        check("kb06_phase71_rescans_newly_mounted_turn_end_overlay",
            ok,
            "selfHp=" + self.CurrentHp + ",oppFear=" + opp.Statuses.Exists(e => e.StatusId == StatusSlot.Fear));
    }

    // -------------------------------------------------------------------------
    // Task 3 (取代旧 KB-07): 消除目标 turn_effect 清除目标身上全部 turn_effect；不误清我方自身持有者层与纯 soul 层
    // -------------------------------------------------------------------------
    private static void TestKb07CrossSideStripTurnEffectPreservesOwnNegativeOverlay(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 8061, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 8062, 100, 1000, 150);
        var s = NewBattle(self, opp);

        // 1) 对手身上任意带 turn_effect 的回合层（无论施放方是谁）
        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "t3_self_cast_on_opp",
            OwnerSide = Side.Opp,
            CasterSide = Side.Self,
            OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit,
            Kind = OverlayKind.ActionHook,
            RemainingTurns = 3,
            Tags = new List<string> { "turn_effect", "t3_opp_a" }
        });
        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "t3_opp_cast_on_opp",
            OwnerSide = Side.Opp,
            CasterSide = Side.Opp,
            OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit,
            Kind = OverlayKind.ActionHook,
            RemainingTurns = 3,
            Tags = new List<string> { "turn_effect", "t3_opp_b" }
        });
        // 2) 我方自身按主语挂着的「令对手……」turn_effect 持有者层
        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "t3_self_holder",
            OwnerSide = Side.Self,
            CasterSide = Side.Self,
            OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit,
            Kind = OverlayKind.ActionHook,
            RemainingTurns = 3,
            Tags = new List<string> { "turn_effect", "t3_self_keep" }
        });
        // 3) 对手身上不带 turn_effect 的纯 soul 叠加层
        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "t3_opp_pure_soul",
            OwnerSide = Side.Opp,
            CasterSide = Side.Opp,
            OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit,
            Kind = OverlayKind.ActionHook,
            RemainingTurns = 3,
            Tags = new List<string> { "soul", "t3_soul_keep" }
        });

        var rec = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeOverlay,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)OverlayOp.Strip,
            Tag = "turn_effect"
        }, new ExecContext(Side.Self, self, opp), false);

        bool oppCleared = !s.Overlays.Exists(o => o.HasTag("t3_opp_a") || o.HasTag("t3_opp_b"));
        bool selfKept = s.Overlays.Exists(o => o.HasTag("t3_self_keep"));
        bool soulKept = s.Overlays.Exists(o => o.HasTag("t3_soul_keep"));
        check("task3_strip_turn_effect_clears_all_target_and_preserves_self_holder_and_soul",
            rec.ActualDelta == 2 && oppCleared && selfKept && soulKept,
            "delta=" + rec.ActualDelta + ",oppCleared=" + oppCleared + ",selfKept=" + selfKept + ",soulKept=" + soulKept);
    }

    // -------------------------------------------------------------------------
    // KB-08: 守方受攻命中前（Before(UseSkill) + AsTarget + tags:["before_being_hit"] + cancel:false）仅在未失效、命中且未被狮盔挡住时、红伤计算前触发；MISS 时不触发
    // -------------------------------------------------------------------------
    private static void TestKb08BeforeBeingHitTimingReducesDamageAndSkipsOnMiss(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 8071, 100, 1000, 200);
        self.Skills.Add(MakeSkill(80710, SkillCategory.Physical, 100, 0));
        var opp = MakeUnit(Side.Opp, 8072, 100, 1000, 150);
        var s = NewBattle(self, opp);

        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "kb08_before_being_hit_debuff",
            OwnerSide = Side.Opp,
            CasterSide = Side.Opp,
            OwnerUnitInstanceId = opp.InstanceId,
            CasterUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookAction = ActionKind.UseSkill,
            HookRole = HookMatchRole.AsTarget,
            CancelAction = false,
            RemainingTurns = 3,
            Tags = new List<string> { "soul", "before_being_hit" },
            ActiveCond = new IrExpr
            {
                Op = "binOp",
                BinOp = "!=",
                Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "currentSkill" }, PropName = "category" },
                Right = new IrExpr { Op = "const", ConstValue = (int)SkillCategory.Status }
            },
            OnSuccess = new List<IrStmt>
            {
                new IrStmt
                {
                    Op = "action",
                    ActionKind = ActionKind.ChangeStage,
                    TargetExpr = new IrExpr { Op = "var", VarName = "opp" },
                    IntParam = (int)StageOp.Delta,
                    IntParam2 = (int)StatKind.Atk,
                    AmountExpr = new IrExpr { Op = "const", ConstValue = -1 }
                }
            }
        });

        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "kb08_dodge",
            OwnerSide = Side.Opp,
            CasterSide = Side.Opp,
            OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookAction = ActionKind.UseSkill,
            HookRole = HookMatchRole.AsTarget,
            CancelAction = true,
            RemainingTurns = 2,
            RemainingCharges = 1,
            Tags = new List<string> { "dodge" }
        });

        var atkSkill = self.Skills[0];
        atkSkill.Category = SkillCategory.Physical;
        atkSkill.Power = 100;
        atkSkill.IsGuaranteedHit = false;
        atkSkill.BaseAccuracyPct = 100;

        TurnClock.Phase4Or5_ExecuteAction(s, Side.Self, atkSkill);
        bool skippedOnMiss = self.Stages[(int)StatKind.Atk] == 0;

        TurnClock.Phase4Or5_ExecuteAction(s, Side.Self, atkSkill);
        bool triggeredOnHit = self.Stages[(int)StatKind.Atk] == -1;

        check("kb08_before_being_hit_timing_reduces_damage_and_skips_on_miss",
            skippedOnMiss && triggeredOnHit,
            "skipMiss=" + skippedOnMiss + ",trigHit=" + triggeredOnHit + ",atkStage=" + self.Stages[(int)StatKind.Atk]);
    }

    // -------------------------------------------------------------------------
    // KB-10: FlushExtraActions(state, true) 执行阶段末额外行动期间若新入队即时额外行动（AtActionPhaseEnd=false），立即内联消费
    // -------------------------------------------------------------------------
    private static void TestKb10FlushExtraActionsConsumesImmediateInline(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 8091, 100, 1000, 200);
        self.Skills.Add(MakeSkill(80910, SkillCategory.Status, 0, 0));
        var opp = MakeUnit(Side.Opp, 8092, 100, 1000, 150);
        var s = NewBattle(self, opp);

        var phaseEndSkill = self.Skills[0];
        phaseEndSkill.Category = SkillCategory.Status;
        phaseEndSkill.IsGuaranteedHit = true;

        var immediateSkill = new SkillState
        {
            Id = 80999,
            Category = SkillCategory.Status,
            Power = 0,
            MaxPp = 5,
            CurrentPp = 5,
            BaseAccuracyPct = 100,
            IsGuaranteedHit = true
        };
        self.Skills.Add(immediateSkill);

        // phaseEndSkill 命中时入队一条 AtActionPhaseEnd=false 的即时额外行动
        s.Rules.SkillRules[phaseEndSkill.Id] = new List<IrRule>
        {
            new IrRule
            {
                RuleId = "kb10_enqueue_immediate",
                Source = RuleSource.Skill,
                Timing = RuleTiming.OnActionHit,
                Body = new List<IrStmt>
                {
                    new IrStmt
                    {
                        Op = "action",
                        ActionKind = ActionKind.QueueExtraAction,
                        TargetExpr = new IrExpr { Op = "var", VarName = "self" },
                        SkillExpr = new IrExpr { Op = "const", ConstValue = immediateSkill },
                        IntParam = 0
                    }
                }
            }
        };

        // immediateSkill 命中时给 self 速度 +2 作为执行探针
        s.Rules.SkillRules[immediateSkill.Id] = new List<IrRule>
        {
            new IrRule
            {
                RuleId = "kb10_immediate_probe",
                Source = RuleSource.Skill,
                Timing = RuleTiming.OnActionHit,
                Body = new List<IrStmt>
                {
                    new IrStmt
                    {
                        Op = "action",
                        ActionKind = ActionKind.ChangeStage,
                        TargetExpr = new IrExpr { Op = "var", VarName = "self" },
                        IntParam = (int)StageOp.Delta,
                        IntParam2 = (int)StatKind.Speed,
                        AmountExpr = new IrExpr { Op = "const", ConstValue = 2 }
                    }
                }
            }
        };

        s.ExtraActions.Add(new ExtraActionEntry { Actor = self, Skill = phaseEndSkill, AtActionPhaseEnd = true });
        TurnClock.FlushExtraActions(s, true);

        bool inlineExecuted = self.Stages[(int)StatKind.Speed] == 2 && s.ExtraActions.Count == 0;
        check("kb10_flush_extra_actions_consumes_immediate_inline",
            inlineExecuted,
            "spd=" + self.Stages[(int)StatKind.Speed] + ",rem=" + s.ExtraActions.Count);
    }

    // -------------------------------------------------------------------------
    // V1.0.5-1: 2018 伤害抗性（暴击红伤 / 固定粉伤 / 百分比粉伤各减免一次，非暴击红伤与白伤不吃抗性）
    // -------------------------------------------------------------------------
    private static void TestV105DamageResistanceChannels(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9101, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9102, 100, 2000, 150);
        opp.Resistance.Enabled = true;
        opp.Resistance.CritResistPct = 35;
        opp.Resistance.FixedDamageResistPct = 35;
        opp.Resistance.PercentDamageResistPct = 35;

        var cloned = opp.Resistance.Clone();
        cloned.CritResistPct = 0;
        bool cloneIsolated = opp.Resistance.CritResistPct == 35;

        var s = NewBattle(self, opp);
        var ctx = new ExecContext(Side.Self, self, opp);

        // 非暴击红伤 200 -> 不减免 = 200
        ActionRecord rNormalRed = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)HpChangeKind.RedDamage,
            Amount = 200,
            IsCrit = false
        }, ctx, false);

        // 暴击红伤 200 -> 减免 35% = 130
        ActionRecord rCritRed = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)HpChangeKind.RedDamage,
            Amount = 200,
            IsCrit = true
        }, ctx, false);

        // 固定粉伤 200 -> 减免 35% = 130
        ActionRecord rFixed = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)HpChangeKind.FixedDamage,
            Amount = 200
        }, ctx, false);

        // 百分比粉伤 200 -> 减免 35% = 130
        ActionRecord rPct = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)HpChangeKind.PercentDamage,
            Amount = 200
        }, ctx, false);

        // 白伤 200 -> 不吃抗性 = 200
        ActionRecord rWhite = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)HpChangeKind.WhiteTrueDamage,
            Amount = 200
        }, ctx, false);

        bool ok = cloneIsolated
            && rNormalRed.ActualDelta == 200
            && rCritRed.ActualDelta == 130
            && rFixed.ActualDelta == 130
            && rPct.ActualDelta == 130
            && rWhite.ActualDelta == 200;
        check("v105_damage_resistance_channels",
            ok,
            "clone=" + cloneIsolated + ",norm=" + rNormalRed.ActualDelta + ",crit=" + rCritRed.ActualDelta
            + ",fix=" + rFixed.ActualDelta + ",pct=" + rPct.ActualDelta + ",white=" + rWhite.ActualDelta);
    }

    // -------------------------------------------------------------------------
    // V1.0.5-4: Step 7 并行结算 — 守方 endure.onSuccess 反杀攻方在全部通道记账完成后触发（无因果倒置）
    // -------------------------------------------------------------------------
    private static void TestV105Step7ParallelEndureCounterKillAfterAllChannels(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9131, 100, 100, 200);
        self.Skills.Add(MakeSkill(91310, SkillCategory.Physical, 200, 0));
        var opp = MakeUnit(Side.Opp, 9132, 100, 300, 150);
        var s = NewBattle(self, opp);
        s.ForceCritMode = 0;

        var sk = self.Skills[0];
        sk.BaseAccuracyPct = 100;
        sk.IsGuaranteedHit = true;

        s.Rules.SkillRules[sk.Id] = new List<IrRule>
        {
            new IrRule
            {
                RuleId = "v105_counterkill_pink",
                Source = RuleSource.Skill,
                Timing = RuleTiming.OnActionHit,
                Body = new List<IrStmt>
                {
                    new IrStmt
                    {
                        Op = "action",
                        ActionKind = ActionKind.ChangeHp,
                        TargetExpr = new IrExpr { Op = "var", VarName = "opp" },
                        IntParam = (int)HpChangeKind.FixedDamage,
                        AmountExpr = new IrExpr { Op = "const", ConstValue = 150 }
                    }
                }
            }
        };

        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v105_endure_counterkill",
            OwnerSide = Side.Opp,
            CasterSide = Side.Opp,
            OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookAction = ActionKind.ChangeHp,
            HookRole = HookMatchRole.AsTarget,
            CancelAction = true,
            RemainingTurns = 2,
            RemainingCharges = 1,
            Tags = new List<string> { "endure" },
            OnSuccess = new List<IrStmt>
            {
                new IrStmt
                {
                    Op = "action",
                    ActionKind = ActionKind.ChangeHp,
                    TargetExpr = new IrExpr { Op = "var", VarName = "opp" },
                    IntParam = (int)HpChangeKind.WhiteTrueDamage,
                    AmountExpr = new IrExpr { Op = "const", ConstValue = 500 }
                }
            }
        });

        int histStart = s.History.Count;
        TurnClock.Phase4Or5_ExecuteAction(s, Side.Self, sk);

        int pinkIdx = -1;
        int counterIdx = -1;
        for (int i = histStart; i < s.History.Count; i++)
        {
            var r = s.History[i];
            if (r.Kind == ActionKind.ChangeHp && r.TargetUnit == opp && r.IntParam == (int)HpChangeKind.FixedDamage)
                pinkIdx = i;
            if (r.Kind == ActionKind.ChangeHp && r.TargetUnit == self && r.IntParam == (int)HpChangeKind.WhiteTrueDamage)
                counterIdx = i;
        }

        bool ok = opp.CurrentHp == 1 && self.CurrentHp == 0 && pinkIdx >= 0 && counterIdx > pinkIdx;
        check("v105_step7_parallel_endure_counterkill_after_all_channels",
            ok,
            "oppHp=" + opp.CurrentHp + ",selfHp=" + self.CurrentHp + ",pinkIdx=" + pinkIdx + ",counterIdx=" + counterIdx);
    }

    // -------------------------------------------------------------------------
    // V1.0.5-5: Step 7 并行结算 — 红伤 + 白伤 DoT 合致死仍受 L1_Normal endure 保护（保留 KB-01）
    // -------------------------------------------------------------------------
    private static void TestV105Step7ParallelWhiteDotDoesNotBypassEndure(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9141, 100, 1000, 200);
        self.Skills.Add(MakeSkill(91410, SkillCategory.Physical, 40, 0));
        var opp = MakeUnit(Side.Opp, 9142, 100, 120, 150);
        opp.MaxHp = 800; // 烧伤 1/8 = 100 白伤，与红伤合计超过 120 血
        opp.Statuses.Add(new StatusEntry { StatusId = StatusSlot.Burn, RemainingTurns = 2 });

        var s = NewBattle(self, opp);
        s.ForceCritMode = 0;

        var sk = self.Skills[0];
        sk.BaseAccuracyPct = 100;
        sk.IsGuaranteedHit = true;

        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v105_endure_vs_whitedot",
            OwnerSide = Side.Opp,
            CasterSide = Side.Opp,
            OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookAction = ActionKind.ChangeHp,
            HookRole = HookMatchRole.AsTarget,
            CancelAction = true,
            RemainingTurns = 2,
            RemainingCharges = 1,
            Tags = new List<string> { "endure" }
        });

        TurnClock.Phase4Or5_ExecuteAction(s, Side.Self, sk);
        bool ok = opp.CurrentHp == 1;
        check("v105_step7_parallel_white_dot_does_not_bypass_endure",
            ok,
            "oppHp=" + opp.CurrentHp);
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Stage 1-1: 嵌套 After(ChangeHp) 补刀致死时，外层绝不重复派发 OnDeath 且击杀归属准确
    // -------------------------------------------------------------------------
    private static void TestV110Stage1NestedAfterChangeHpNoDoubleDeath(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9201, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9202, 100, 100, 150);
        opp.SoulId = 92020;
        var s = NewBattle(self, opp);

        // 守方 OnDeath 每次触发给攻方 +1 速度等级，用于精确计数 OnDeath 触发次数
        s.Rules.SoulRules[opp.SoulId] = new List<IrRule>
        {
            new IrRule
            {
                RuleId = "v110_count_on_death",
                Source = RuleSource.Soul,
                Timing = RuleTiming.OnDeath,
                Body = new List<IrStmt>
                {
                    new IrStmt
                    {
                        Op = "action",
                        ActionKind = ActionKind.ChangeStage,
                        TargetExpr = new IrExpr { Op = "var", VarName = "opp" },
                        IntParam = (int)StageOp.Delta,
                        IntParam2 = (int)StatKind.Speed,
                        AmountExpr = new IrExpr { Op = "const", ConstValue = 1 }
                    }
                }
            }
        };

        // 攻方挂 After(ChangeHp) 补刀：第一刀扣 10 血后，补 90 固伤致死
        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_after_hp_finisher",
            OwnerSide = Side.Self,
            CasterSide = Side.Self,
            OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.After,
            HookAction = ActionKind.ChangeHp,
            HookRole = HookMatchRole.AsSource,
            RemainingTurns = 2,
            RemainingCharges = 1,
            OnSuccess = new List<IrStmt>
            {
                new IrStmt
                {
                    Op = "action",
                    ActionKind = ActionKind.ChangeHp,
                    TargetExpr = new IrExpr { Op = "var", VarName = "opp" },
                    IntParam = (int)HpChangeKind.FixedDamage,
                    AmountExpr = new IrExpr { Op = "const", ConstValue = 90 }
                }
            }
        });

        var ctx = new ExecContext(Side.Self, self, opp);
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)HpChangeKind.FixedDamage,
            Amount = 10
        }, ctx, false);

        bool ok = opp.CurrentHp == 0 && self.Stages[(int)StatKind.Speed] == 1;
        check("v110_stage1_nested_after_change_hp_no_double_death",
            ok,
            "oppHp=" + opp.CurrentHp + ",onDeathCount=" + self.Stages[(int)StatKind.Speed]);
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Stage 1-2: 普通单次 ChangeHp 触发 endure.onSuccess 时，遵循「先落账、后回调」铁律
    // -------------------------------------------------------------------------
    private static void TestV110Stage1SingleDamageEndureOnSuccessAfterHistory(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9211, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9212, 100, 300, 150);
        var s = NewBattle(self, opp);

        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_single_endure_heal",
            OwnerSide = Side.Opp,
            CasterSide = Side.Opp,
            OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookAction = ActionKind.ChangeHp,
            HookRole = HookMatchRole.AsTarget,
            CancelAction = true,
            RemainingTurns = 2,
            RemainingCharges = 1,
            Tags = new List<string> { "endure" },
            OnSuccess = new List<IrStmt>
            {
                new IrStmt
                {
                    Op = "action",
                    ActionKind = ActionKind.ChangeHp,
                    TargetExpr = new IrExpr { Op = "var", VarName = "self" },
                    IntParam = (int)HpChangeKind.Heal,
                    AmountExpr = new IrExpr { Op = "const", ConstValue = 199 }
                }
            }
        });

        int histStart = s.History.Count;
        var ctx = new ExecContext(Side.Self, self, opp);
        ActionRecord dmgRec = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)HpChangeKind.FixedDamage,
            Amount = 500
        }, ctx, false);

        int dmgIdx = -1;
        int healIdx = -1;
        for (int i = histStart; i < s.History.Count; i++)
        {
            var r = s.History[i];
            if (r.Kind == ActionKind.ChangeHp && r.TargetUnit == opp && r.IntParam == (int)HpChangeKind.FixedDamage)
                dmgIdx = i;
            if (r.Kind == ActionKind.ChangeHp && r.TargetUnit == opp && r.IntParam == (int)HpChangeKind.Heal)
                healIdx = i;
        }

        bool ok = opp.CurrentHp == 200 && dmgRec.ActualDelta == 299 && dmgIdx >= 0 && healIdx > dmgIdx;
        check("v110_stage1_single_damage_endure_on_success_after_history",
            ok,
            "oppHp=" + opp.CurrentHp + ",dmgDelta=" + dmgRec.ActualDelta + ",dmgIdx=" + dmgIdx + ",healIdx=" + healIdx);
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Stage 1-3: 普通单次 ChangeHp 击穿 endure 时，endure.onFail 同样在落账后执行且只派发一次死亡
    // -------------------------------------------------------------------------
    private static void TestV110Stage1SingleDamageEndureOnFailDeferredAfterHistory(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9221, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9222, 100, 200, 150);
        var s = NewBattle(self, opp);

        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_single_endure_pierced",
            OwnerSide = Side.Opp,
            CasterSide = Side.Opp,
            OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookAction = ActionKind.ChangeHp,
            HookRole = HookMatchRole.AsTarget,
            CancelAction = true,
            RemainingTurns = 2,
            RemainingCharges = 1,
            Tags = new List<string> { "endure" },
            OnFail = new List<IrStmt>
            {
                new IrStmt
                {
                    Op = "action",
                    ActionKind = ActionKind.ChangeStage,
                    TargetExpr = new IrExpr { Op = "var", VarName = "opp" },
                    IntParam = (int)StageOp.Delta,
                    IntParam2 = (int)StatKind.Atk,
                    AmountExpr = new IrExpr { Op = "const", ConstValue = -1 }
                }
            }
        });

        int histStart = s.History.Count;
        var ctx = new ExecContext(Side.Self, self, opp);
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            ActionLayer = PriorityLayer.L2_Pierce,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)HpChangeKind.FixedDamage,
            Amount = 500
        }, ctx, false);

        int dmgIdx = -1;
        int failIdx = -1;
        for (int i = histStart; i < s.History.Count; i++)
        {
            var r = s.History[i];
            if (r.Kind == ActionKind.ChangeHp && r.TargetUnit == opp)
                dmgIdx = i;
            if (r.Kind == ActionKind.ChangeStage && r.TargetUnit == self)
                failIdx = i;
        }

        bool ok = opp.CurrentHp == 0 && self.Stages[(int)StatKind.Atk] == -1 && dmgIdx >= 0 && failIdx > dmgIdx;
        check("v110_stage1_single_damage_endure_on_fail_deferred_after_history",
            ok,
            "oppHp=" + opp.CurrentHp + ",selfAtk=" + self.Stages[(int)StatKind.Atk] + ",dmgIdx=" + dmgIdx + ",failIdx=" + failIdx);
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Stage 1-4: Step 6 伤害暂存期间不提前污染 ActualDelta（仅写 SettledAmount），真实实扣由 Step 7 批次落账
    // -------------------------------------------------------------------------
    private static void TestV110Stage1Step6BufferDoesNotPopulateActualDelta(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9231, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9232, 100, 1000, 150);
        var s = NewBattle(self, opp);
        s.Session = new AttackSession
        {
            Attacker = self,
            Defender = opp,
            IsBufferingDamage = true
        };

        var ctx = new ExecContext(Side.Self, self, opp);
        ActionRecord bufRec = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)HpChangeKind.FixedDamage,
            Amount = 180
        }, ctx, false);

        bool ok = bufRec.Success && bufRec.ActualDelta == 0 && bufRec.SettledAmount == 180
            && s.Session.PendingPinkDamage == 180 && opp.CurrentHp == 1000;
        s.Session = null;
        check("v110_stage1_step6_buffer_does_not_populate_actual_delta",
            ok,
            "actual=" + bufRec.ActualDelta + ",settled=" + bufRec.SettledAmount + ",oppHp=" + opp.CurrentHp);
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Stage 2-1: 显式 HookSlot.LethalGuard 无需任何旧 "endure" Tag 即可在致死闸门生效，且不误入 General Before
    // -------------------------------------------------------------------------
    private static void TestV110Stage2ExplicitHookSlotLethalGuardWithoutTag(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9301, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9302, 100, 200, 150);
        var s = NewBattle(self, opp);

        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_s2_lethal_no_tag",
            OwnerSide = Side.Opp,
            CasterSide = Side.Opp,
            OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookSlot = HookSlot.LethalGuard,
            HookAction = ActionKind.ChangeHp,
            HookRole = HookMatchRole.AsTarget,
            CancelAction = true,
            RemainingTurns = 2,
            RemainingCharges = 1
        });

        var ctx = new ExecContext(Side.Self, self, opp);
        // 1) 非致死 50 伤害：不应被 General Before 误拦截，应正常扣至 150 且保留 1 次 LethalGuard
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)HpChangeKind.FixedDamage,
            Amount = 50
        }, ctx, false);
        bool nonLethalPassed = opp.CurrentHp == 150 && s.Overlays.Exists(o => o.SourceKey == "v110_s2_lethal_no_tag");

        // 2) 致死 500 伤害：在 LethalGuard 槽位生效并锁 1 血
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)HpChangeKind.FixedDamage,
            Amount = 500
        }, ctx, false);

        bool ok = nonLethalPassed && opp.CurrentHp == 1 && !s.Overlays.Exists(o => o.SourceKey == "v110_s2_lethal_no_tag");
        check("v110_stage2_explicit_hook_slot_lethal_guard_without_tag",
            ok,
            "nonLethal=" + nonLethalPassed + ",oppHp=" + opp.CurrentHp);
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Stage 2-2: 显式 HookSlot.Dodge 与 HookSlot.AttackImmunity 无 Tag 精确命中 Step 4 / Step 5a 且不漏入 Step 1
    // -------------------------------------------------------------------------
    private static void TestV110Stage2ExplicitHookSlotDodgeAndAttackImmunityNoTags(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9311, 100, 1000, 200);
        var sk = MakeSkill(93110, SkillCategory.Physical, 100, 0);
        sk.BaseAccuracyPct = 100;
        sk.IsGuaranteedHit = false;
        self.Skills.Add(sk);
        var opp = MakeUnit(Side.Opp, 9312, 100, 1000, 150);
        var s = NewBattle(self, opp);

        // 先挂无 Tag 的显式 Dodge -> Step 4 触发闪避（Rec.Success=true, HitFlag=false, 不在 Step 1 被 Pierced）
        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_s2_dodge_no_tag",
            OwnerSide = Side.Opp,
            CasterSide = Side.Opp,
            OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookSlot = HookSlot.Dodge,
            HookAction = ActionKind.UseSkill,
            HookRole = HookMatchRole.AsTarget,
            CancelAction = true,
            RemainingTurns = 2,
            RemainingCharges = 1
        });

        int h1 = s.History.Count;
        TurnClock.Phase4Or5_ExecuteAction(s, Side.Self, sk);
        ActionRecord rec1 = s.History.FindLast(r => r.Kind == ActionKind.UseSkill);
        bool dodgeOk = rec1 != null && rec1.Success && !rec1.HitFlag && !rec1.SkillInvalidated && opp.CurrentHp == 1000;

        // 再挂无 Tag 的显式 AttackImmunity（狮盔） -> Step 5a 命中且免疫红伤（HitFlag=true, AttackImmuned=true）
        sk.IsGuaranteedHit = true;
        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_s2_lion_no_tag",
            OwnerSide = Side.Opp,
            CasterSide = Side.Opp,
            OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit,
            Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookSlot = HookSlot.AttackImmunity,
            HookAction = ActionKind.UseSkill,
            HookRole = HookMatchRole.AsTarget,
            CancelAction = true,
            RemainingTurns = 2,
            RemainingCharges = 1
        });

        TurnClock.Phase4Or5_ExecuteAction(s, Side.Self, sk);
        ActionRecord rec2 = s.History.FindLast(r => r.Kind == ActionKind.UseSkill);
        bool lionOk = rec2 != null && rec2.Success && rec2.HitFlag && rec2.AttackImmuned && opp.CurrentHp == 1000;

        check("v110_stage2_explicit_hook_slot_dodge_and_attack_immunity_no_tags",
            dodgeOk && lionOk,
            "dodgeOk=" + dodgeOk + ",lionOk=" + lionOk + ",h1=" + h1);
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Stage 2-3: OverlayEngine.Mount 统一将全部 6 种旧阶段 Tag 兼容解析到对应 HookSlot，且保留 Tags
    // -------------------------------------------------------------------------
    private static void TestV110Stage2LegacyTagsAutoResolvedAtMount(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9321, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9322, 100, 1000, 150);
        var s = NewBattle(self, opp);

        var ov1 = OverlayEngine.Mount(s, new Overlay { Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before, HookAction = ActionKind.UseSkill, Tags = new List<string> { "invalidate_skill" } });
        var ov2 = OverlayEngine.Mount(s, new Overlay { Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before, HookAction = ActionKind.UseSkill, Tags = new List<string> { "suppress_hit_effects" } });
        var ov3 = OverlayEngine.Mount(s, new Overlay { Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before, HookAction = ActionKind.UseSkill, Tags = new List<string> { "dodge" } });
        var ov4 = OverlayEngine.Mount(s, new Overlay { Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before, HookAction = ActionKind.UseSkill, Tags = new List<string> { "attack_immune" } });
        var ov5 = OverlayEngine.Mount(s, new Overlay { Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before, HookAction = ActionKind.UseSkill, Tags = new List<string> { "before_being_hit" } });
        var ov6 = OverlayEngine.Mount(s, new Overlay { Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before, HookAction = ActionKind.ChangeHp, Tags = new List<string> { "endure" } });
        var ov7 = OverlayEngine.Mount(s, new Overlay { Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before, HookAction = ActionKind.UseSkill, Tags = new List<string> { "turn_effect" } });

        bool ok = ov1.HookSlot == HookSlot.SkillInvalidation
            && ov2.HookSlot == HookSlot.HitEffectSuppression
            && ov3.HookSlot == HookSlot.Dodge
            && ov4.HookSlot == HookSlot.AttackImmunity
            && ov5.HookSlot == HookSlot.BeforeBeingHit
            && ov6.HookSlot == HookSlot.LethalGuard && ov6.HasTag("endure")
            && ov7.HookSlot == HookSlot.General;
        check("v110_stage2_legacy_tags_auto_resolved_at_mount",
            ok,
            "slots=" + ov1.HookSlot + "," + ov2.HookSlot + "," + ov3.HookSlot + "," + ov4.HookSlot + "," + ov5.HookSlot + "," + ov6.HookSlot + "," + ov7.HookSlot);
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Stage 2-4: 显式指定 HookSlot.General 时不被旧 Tag 推断覆写
    // -------------------------------------------------------------------------
    private static void TestV110Stage2ExplicitGeneralOverridesLegacyTagInference(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9331, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9332, 100, 1000, 150);
        var s = NewBattle(self, opp);

        var ov = OverlayEngine.Mount(s, new Overlay
        {
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookSlot = HookSlot.General,
            HookAction = ActionKind.ChangeHp,
            Tags = new List<string> { "endure" }
        });

        bool ok = ov.HookSlot == HookSlot.General;
        check("v110_stage2_explicit_general_overrides_legacy_tag_inference",
            ok,
            "slot=" + ov.HookSlot);
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Stage 3-1: 纯只读投影 Query（ReadProp / EvaluateProjectedInt）多次求值不消费 RemainingCharges
    // -------------------------------------------------------------------------
    private static void TestV110Stage3QueryIsPureReadOnlyDoesNotConsumeCharges(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9401, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9402, 100, 1000, 150);
        var sk = MakeSkill(49401, SkillCategory.Physical, 100, 0);
        self.Skills.Add(sk);
        var s = NewBattle(self, opp);

        var ovPrio = OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_s3_q_prio",
            OwnerSide = Side.Self, CasterSide = Side.Self, OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.Projection, HookRole = HookMatchRole.AsSource,
            ProjField = ProjField.SkillPriority, ProjOp = ProjectionOp.Add,
            ProjValueExpr = new IrExpr { Op = "const", ConstValue = 3 },
            RemainingCharges = 1
        });
        var ovPower = OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_s3_q_power",
            OwnerSide = Side.Self, CasterSide = Side.Self, OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.Projection, HookRole = HookMatchRole.AsSource,
            ProjField = ProjField.SkillPower, ProjOp = ProjectionOp.MulPct,
            ProjValueExpr = new IrExpr { Op = "const", ConstValue = 200 },
            RemainingCharges = 1
        });
        var ovCrit = OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_s3_q_crit",
            OwnerSide = Side.Self, CasterSide = Side.Self, OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.Projection, HookRole = HookMatchRole.AsSource,
            ProjField = ProjField.SessionCritRatePct, ProjOp = ProjectionOp.Override,
            ProjValueExpr = new IrExpr { Op = "const", ConstValue = 100 },
            RemainingCharges = 1
        });

        var ses = new AttackSession { Attacker = self, Defender = opp, Skill = sk, AccuracyPct = 100, CritRatePct = 6, ComputedDamage = 100 };
        var ctx = new ExecContext(Side.Self, self, opp) { CurrentSkill = sk };

        int lastPrio = 0, lastPower = 0, lastCrit = 0;
        for (int i = 0; i < 10; i++)
        {
            lastPrio = RuleEngine.ToInt(RuleEngine.ReadProp(s, sk, "priority", 0, ctx));
            lastPower = RuleEngine.ToInt(RuleEngine.ReadProp(s, sk, "power", 0, ctx));
            lastCrit = RuleEngine.ToInt(RuleEngine.ReadProp(s, ses, "critRatePct", 0, ctx));
        }

        bool ok = lastPrio == 3 && lastPower == 200 && lastCrit == 100
            && ovPrio.RemainingCharges == 1 && !ovPrio.EverTriggered && s.Overlays.Contains(ovPrio)
            && ovPower.RemainingCharges == 1 && !ovPower.EverTriggered && s.Overlays.Contains(ovPower)
            && ovCrit.RemainingCharges == 1 && !ovCrit.EverTriggered && s.Overlays.Contains(ovCrit);

        check("v110_stage3_query_is_pure_read_only_does_not_consume_charges",
            ok,
            "prio=" + lastPrio + ",power=" + lastPower + ",crit=" + lastCrit + ",ovCount=" + s.Overlays.Count);
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Stage 3-2: SkillPriority 在 Phase 2 定序裁决提交时消费一次，且动作记录保留定序后的先制值
    // -------------------------------------------------------------------------
    private static void TestV110Stage3SkillPriorityConsumedOnceInTurnOrderAndPreservedInSnapshot(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9411, 100, 1000, 100);
        var opp = MakeUnit(Side.Opp, 9412, 100, 1000, 300);
        var selfSk = MakeSkill(49411, SkillCategory.Status, 0, 0);
        var oppSk = MakeSkill(49412, SkillCategory.Status, 0, 1);
        self.Skills.Add(selfSk);
        opp.Skills.Add(oppSk);
        var s = NewBattle(self, opp);

        // OnDetermineOrder 中额外读取一次 currentSkill.priority，不应偷走 1 次先制增益
        self.SoulIconId = 99411;
        s.Rules.SoulIconRules[99411] = new List<IrRule>
        {
            new IrRule
            {
                RuleId = "v110_s3_det_order_read",
                Source = RuleSource.Soul,
                Timing = RuleTiming.OnDetermineOrder,
                Body = new List<IrStmt>
                {
                    new IrStmt
                    {
                        Op = "setVar",
                        VarName = "tmpPrio",
                        ValueExpr = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "currentSkill" }, PropName = "priority" }
                    }
                }
            }
        };

        var ovPrio = OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_s3_prio_plus3",
            OwnerSide = Side.Self, CasterSide = Side.Self, OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.Projection, HookRole = HookMatchRole.AsSource,
            ProjField = ProjField.SkillPriority, ProjOp = ProjectionOp.Add,
            ProjValueExpr = new IrExpr { Op = "const", ConstValue = 3 },
            RemainingCharges = 1
        });

        int firstSide = TurnClock.Phase1To3_BeginTurn(s, selfSk, oppSk, null, null);
        bool consumedAfterPhase2 = !s.Overlays.Contains(ovPrio) && ovPrio.RemainingCharges == 0 && ovPrio.EverTriggered;

        ActionRecord recSelf = TurnClock.Phase4Or5_ExecuteAction(s, Side.Self, selfSk);
        bool ok = firstSide == Side.Self && consumedAfterPhase2 && recSelf != null && recSelf.SettledAmount == 3;

        check("v110_stage3_skill_priority_consumed_once_in_turn_order_and_preserved",
            ok,
            "first=" + firstSide + ",consumed=" + consumedAfterPhase2 + ",settled=" + (recSelf != null ? recSelf.SettledAmount : -99));
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Stage 3-3: 技能未命中或撞狮盔被免疫时，暴击率与伤倍投影不被消费；次次命中时正常消费
    // -------------------------------------------------------------------------
    private static void TestV110Stage3CritAndDamagePreservedOnMissAndAttackImmuned(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9421, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9422, 100, 1000, 150);
        var sk = MakeSkill(49421, SkillCategory.Physical, 100, 0);
        sk.IsGuaranteedHit = true;
        self.Skills.Add(sk);
        var s = NewBattle(self, opp);
        s.ForceCritMode = -1;

        var ovCrit = OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_s3_crit_100",
            OwnerSide = Side.Self, CasterSide = Side.Self, OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.Projection, HookRole = HookMatchRole.AsSource,
            ProjField = ProjField.SessionCritRatePct, ProjOp = ProjectionOp.Override,
            ProjValueExpr = new IrExpr { Op = "const", ConstValue = 100 },
            RemainingCharges = 1
        });
        var ovDmg = OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_s3_dmg_200",
            OwnerSide = Side.Self, CasterSide = Side.Self, OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.Projection, HookRole = HookMatchRole.AsSource,
            ProjField = ProjField.SessionDamage, ProjOp = ProjectionOp.MulPct,
            ProjValueExpr = new IrExpr { Op = "const", ConstValue = 200 },
            RemainingCharges = 1
        });

        // Turn 1: 对方有 1 次狮盔（AttackImmunity）拦截 -> Step 5b 跳过，Crit 与 Damage 均保留
        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_s3_opp_lion",
            OwnerSide = Side.Opp, CasterSide = Side.Opp, OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before,
            HookSlot = HookSlot.AttackImmunity, HookAction = ActionKind.UseSkill,
            HookRole = HookMatchRole.AsTarget, CancelAction = true, RemainingCharges = 1
        });

        TurnClock.Phase4Or5_ExecuteAction(s, Side.Self, sk);
        bool preservedAfterLion = s.Overlays.Contains(ovCrit) && ovCrit.RemainingCharges == 1
            && s.Overlays.Contains(ovDmg) && ovDmg.RemainingCharges == 1
            && opp.CurrentHp == 1000;

        // Turn 2: 无狮盔正常命中 -> 暴击与 200% 伤倍生效并各自消费 1 次
        TurnClock.Phase4Or5_ExecuteAction(s, Side.Self, sk);
        ActionRecord rec2 = s.History.FindLast(r => r.Kind == ActionKind.UseSkill);
        bool consumedAfterHit = !s.Overlays.Contains(ovCrit) && ovCrit.RemainingCharges == 0
            && !s.Overlays.Contains(ovDmg) && ovDmg.RemainingCharges == 0
            && rec2 != null && rec2.CritFlag && opp.CurrentHp < 1000;

        check("v110_stage3_crit_and_damage_preserved_on_attack_immuned",
            preservedAfterLion && consumedAfterHit,
            "preserved=" + preservedAfterLion + ",consumed=" + consumedAfterHit + ",oppHp=" + opp.CurrentHp);
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Stage 3-4: 必中投影在 Step 4 命中裁决消费，同时保留未参与判定的命中率投影
    // -------------------------------------------------------------------------
    private static void TestV110Stage3SkillGuaranteedHitConsumedWithoutStealingAccuracy(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9431, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9432, 100, 1000, 150);
        var sk = MakeSkill(49431, SkillCategory.Physical, 100, 0);
        sk.IsGuaranteedHit = false;
        sk.BaseAccuracyPct = 100;
        self.Skills.Add(sk);
        var s = NewBattle(self, opp);

        var ovGuar = OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_s3_guar",
            OwnerSide = Side.Self, CasterSide = Side.Self, OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.Projection, HookRole = HookMatchRole.AsSource,
            ProjField = ProjField.SkillGuaranteedHit, ProjOp = ProjectionOp.Override,
            ProjValueExpr = new IrExpr { Op = "const", ConstValue = 1 },
            RemainingCharges = 1
        });
        var ovAcc = OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_s3_acc_50",
            OwnerSide = Side.Self, CasterSide = Side.Self, OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.Projection, HookRole = HookMatchRole.AsSource,
            ProjField = ProjField.SessionAccuracyPct, ProjOp = ProjectionOp.MulPct,
            ProjValueExpr = new IrExpr { Op = "const", ConstValue = 50 },
            RemainingCharges = 1
        });

        TurnClock.Phase4Or5_ExecuteAction(s, Side.Self, sk);
        ActionRecord rec = s.History.FindLast(r => r.Kind == ActionKind.UseSkill);

        bool ok = rec != null && rec.HitFlag
            && !s.Overlays.Contains(ovGuar) && ovGuar.RemainingCharges == 0
            && s.Overlays.Contains(ovAcc) && ovAcc.RemainingCharges == 1;

        check("v110_stage3_guaranteed_hit_consumed_without_stealing_accuracy",
            ok,
            "hit=" + (rec != null && rec.HitFlag) + ",guarCh=" + ovGuar.RemainingCharges + ",accCh=" + ovAcc.RemainingCharges);
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Stage 3-5: BeforeAttack 规则内读取 session.critRatePct / session.damage 不偷吃次数
    // -------------------------------------------------------------------------
    private static void TestV110Stage3BeforeAttackReadPropDoesNotStealSessionCharges(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9441, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9442, 100, 1000, 150);
        var sk = MakeSkill(49441, SkillCategory.Physical, 100, 0);
        sk.IsGuaranteedHit = true;
        self.Skills.Add(sk);
        var s = NewBattle(self, opp);
        s.ForceCritMode = -1;

        self.SoulIconId = 99441;
        s.Rules.SoulIconRules[99441] = new List<IrRule>
        {
            new IrRule
            {
                RuleId = "v110_s3_before_atk_peek",
                Source = RuleSource.Soul,
                Timing = RuleTiming.BeforeAttack,
                Body = new List<IrStmt>
                {
                    new IrStmt
                    {
                        Op = "setVar",
                        VarName = "peekCrit",
                        ValueExpr = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "session" }, PropName = "critRatePct" }
                    },
                    new IrStmt
                    {
                        Op = "setVar",
                        VarName = "peekDmg",
                        ValueExpr = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "session" }, PropName = "damage" }
                    }
                }
            }
        };

        var ovCrit = OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_s3_ba_crit",
            OwnerSide = Side.Self, CasterSide = Side.Self, OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.Projection, HookRole = HookMatchRole.AsSource,
            ProjField = ProjField.SessionCritRatePct, ProjOp = ProjectionOp.Override,
            ProjValueExpr = new IrExpr { Op = "const", ConstValue = 100 },
            RemainingCharges = 1
        });
        var ovPower = OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_s3_ba_power",
            OwnerSide = Side.Self, CasterSide = Side.Self, OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.Projection, HookRole = HookMatchRole.AsSource,
            ProjField = ProjField.SkillPower, ProjOp = ProjectionOp.MulPct,
            ProjValueExpr = new IrExpr { Op = "const", ConstValue = 200 },
            RemainingCharges = 1
        });

        TurnClock.Phase4Or5_ExecuteAction(s, Side.Self, sk);
        ActionRecord rec = s.History.FindLast(r => r.Kind == ActionKind.UseSkill);

        bool ok = rec != null && rec.CritFlag
            && !s.Overlays.Contains(ovCrit) && ovCrit.RemainingCharges == 0
            && !s.Overlays.Contains(ovPower) && ovPower.RemainingCharges == 0
            && opp.CurrentHp < 1000;

        check("v110_stage3_before_attack_read_prop_does_not_steal_session_charges",
            ok,
            "crit=" + (rec != null && rec.CritFlag) + ",critCh=" + ovCrit.RemainingCharges + ",powCh=" + ovPower.RemainingCharges + ",oppHp=" + opp.CurrentHp);
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Stage 4-1: 异常状态代理 Overlay 生命周期绑定 StatusEntry，无独立双倒计时漂移
    // -------------------------------------------------------------------------
    private static void TestV110Stage4StatusProxyBoundToStatusEntryNoDualCountdownDrift(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9501, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9502, 100, 1000, 150);
        var s = NewBattle(self, opp);

        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeStatus,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)StatusOp.Inflict,
            Amount = StatusSlot.Burn,
            IntParam2 = 2
        }, new ExecContext(Side.Self, self, opp), false);

        var proxies = s.Overlays.FindAll(o => o.HasTag("status:" + StatusSlot.Burn));
        bool boundOk = proxies.Count > 0 && proxies.TrueForAll(o => o.BoundStatusId == StatusSlot.Burn && !o.RemainingTurns.HasValue);

        // 单独调用 OverlayEngine.TickTurnEnd 不得提前倒计时或销毁异常代理
        OverlayEngine.TickTurnEnd(s);
        int afterOverlayTick = s.Overlays.FindAll(o => o.HasTag("status:" + StatusSlot.Burn)).Count;

        // 经客观时间轨道 2 次回合末后，StatusEntry 归零并连带销毁代理
        TurnClock.Phase6And7_EndTurn(s);
        int afterTurn1 = s.Overlays.FindAll(o => o.HasTag("status:" + StatusSlot.Burn)).Count;
        TurnClock.Phase6And7_EndTurn(s);
        int afterTurn2 = s.Overlays.FindAll(o => o.HasTag("status:" + StatusSlot.Burn)).Count;

        bool ok = boundOk && afterOverlayTick == proxies.Count && afterTurn1 == proxies.Count && afterTurn2 == 0 && opp.Statuses.Count == 0;
        check("v110_stage4_status_proxy_bound_to_status_entry_no_dual_countdown_drift",
            ok,
            "bound=" + boundOk + ",tick0=" + afterOverlayTick + ",t1=" + afterTurn1 + ",t2=" + afterTurn2 + ",st=" + opp.Statuses.Count);
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Stage 4-2: ReconcileStatusProxies 清理孤立异常代理并保留有效异常代理
    // -------------------------------------------------------------------------
    private static void TestV110Stage4OrphanStatusProxyCleanedByReconcileStatusProxies(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9511, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9512, 100, 1000, 150);
        var s = NewBattle(self, opp);

        self.Statuses.Add(new StatusEntry { StatusId = StatusSlot.Paralysis, RemainingTurns = 2 });
        var validProxy = OverlayEngine.Mount(s, new Overlay
        {
            Scope = OverlayScope.Unit,
            OwnerSide = Side.Self,
            OwnerUnitInstanceId = self.InstanceId,
            BoundStatusId = StatusSlot.Paralysis,
            RemainingTurns = null,
            Kind = OverlayKind.ActionHook,
            HookPhase = HookPhase.Before,
            HookAction = ActionKind.UseSkill,
            CancelAction = true,
            Tags = new List<string> { "status:" + StatusSlot.Paralysis, "status" }
        });
        var orphanProxy = OverlayEngine.Mount(s, new Overlay
        {
            Scope = OverlayScope.Unit,
            OwnerSide = Side.Self,
            OwnerUnitInstanceId = self.InstanceId,
            BoundStatusId = StatusSlot.Burn,
            RemainingTurns = null,
            Kind = OverlayKind.Projection,
            ProjField = ProjField.SessionDamage,
            ProjOp = ProjectionOp.MulPct,
            ProjValueExpr = new IrExpr { Op = "const", ConstValue = 50 },
            Tags = new List<string> { "status:" + StatusSlot.Burn, "status" }
        });

        int removed = OverlayEngine.ReconcileStatusProxies(s);
        bool ok = removed == 1 && s.Overlays.Contains(validProxy) && !s.Overlays.Contains(orphanProxy);
        check("v110_stage4_orphan_status_proxy_cleaned_by_reconcile",
            ok,
            "removed=" + removed + ",hasValid=" + s.Overlays.Contains(validProxy) + ",hasOrphan=" + s.Overlays.Contains(orphanProxy));
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Stage 4-3: 阵亡收敛清理临时态与 RemoveOnLeave 叠加层，同时保留持久印记与持久层
    // -------------------------------------------------------------------------
    private static void TestV110Stage4DeathCleanupConvergesTransientStateAndOverlaysWithoutClearingKeepMarks(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9521, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9522, 100, 500, 150);
        var s = NewBattle(self, opp);

        opp.Stages[(int)StatKind.Atk] = 2;
        opp.Shield = 100;
        opp.Barrier = 50;
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeStatus,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)StatusOp.Inflict,
            Amount = StatusSlot.Burn,
            IntParam2 = 2
        }, new ExecContext(Side.Self, self, opp), false);

        var ovTemp = OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_s4_temp",
            Scope = OverlayScope.Unit, OwnerSide = Side.Opp, OwnerUnitInstanceId = opp.InstanceId,
            RemoveOnLeave = true, Kind = OverlayKind.Projection, ProjField = ProjField.SkillPower,
            ProjOp = ProjectionOp.Add, ProjValueExpr = new IrExpr { Op = "const", ConstValue = 10 }
        });
        var ovKeep = OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "v110_s4_keep",
            Scope = OverlayScope.Unit, OwnerSide = Side.Opp, OwnerUnitInstanceId = opp.InstanceId,
            RemoveOnLeave = false, Kind = OverlayKind.Projection, ProjField = ProjField.SkillPower,
            ProjOp = ProjectionOp.Add, ProjValueExpr = new IrExpr { Op = "const", ConstValue = 10 }
        });

        s.Rules.RegisterMarkDef(new MarkDef { Key = "s4_clear_death", Scope = OverlayScope.Unit, ClearOnDeath = true, RemoveOnLeave = false });
        s.Rules.RegisterMarkDef(new MarkDef { Key = "s4_keep_death", Scope = OverlayScope.Unit, ClearOnDeath = false, RemoveOnLeave = false });
        var markCtx = new ExecContext(Side.Self, self, opp);
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeMark, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Tag = "s4_clear_death", IntParam = (int)MarkOp.AddStacks, Amount = 1 }, markCtx, false);
        ActionPipeline.Execute(s, new ActionRequest { Kind = ActionKind.ChangeMark, SourceSide = Side.Self, SourceUnit = self, TargetSide = Side.Opp, TargetUnit = opp, Tag = "s4_keep_death", IntParam = (int)MarkOp.AddStacks, Amount = 1 }, markCtx, false);

        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)HpChangeKind.FixedDamage,
            Amount = 9999
        }, new ExecContext(Side.Self, self, opp), false);

        bool ok = opp.CurrentHp == 0
            && opp.Stages[(int)StatKind.Atk] == 0
            && opp.Shield == 0 && opp.Barrier == 0
            && opp.Statuses.Count == 0
            && !s.Overlays.Contains(ovTemp)
            && s.Overlays.Contains(ovKeep)
            && !s.Overlays.Exists(o => o.HasTag("status:" + StatusSlot.Burn))
            && MarkEngine.Find(s, "s4_clear_death", OverlayScope.Unit, Side.Opp, opp.InstanceId) == null
            && MarkEngine.Find(s, "s4_keep_death", OverlayScope.Unit, Side.Opp, opp.InstanceId) != null;

        check("v110_stage4_death_cleanup_converges_transient_state_and_overlays",
            ok,
            "hp=" + opp.CurrentHp + ",atk=" + opp.Stages[(int)StatKind.Atk] + ",st=" + opp.Statuses.Count + ",keepOv=" + s.Overlays.Contains(ovKeep));
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Stage 4-4: 因果深度超限时记录完整 FormatCausalChain 诊断日志
    // -------------------------------------------------------------------------
    private static void TestV110Stage4CausalDepthLimitRecordsFormattedCausalChainDiagnostic(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9531, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9532, 100, 1000, 150);
        var s = NewBattle(self, opp);
        s.Policy.MaxCausalDepth = 2;

        var ctx0 = new ExecContext(Side.Self, self, opp, "Action", "skill:100");
        var ctx1 = ctx0.ChildScope(Side.Self, self, opp, null, null, null, parentAction: "UseSkill", triggerSource: "soul:100", currentPhase: "After");
        var ctx2 = ctx1.ChildScope(Side.Self, self, opp, null, null, null, parentAction: "ChangeHp", triggerSource: "ov:rebound", currentPhase: "After");

        ActionRecord rec = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Opp,
            TargetUnit = opp,
            IntParam = (int)HpChangeKind.FixedDamage,
            Amount = 50
        }, ctx2, false);

        bool hasDiag = s.CausalDiagnostics.Count == 1
            && s.CausalDiagnostics[0].Contains("MaxCausalDepth")
            && s.CausalDiagnostics[0].Contains("d0(")
            && s.CausalDiagnostics[0].Contains("d1(")
            && s.CausalDiagnostics[0].Contains("d2(");

        check("v110_stage4_causal_depth_limit_records_formatted_chain",
            rec.Outcome == ActionOutcome.InvalidTarget && hasDiag,
            "outcome=" + rec.Outcome + ",diag=" + (s.CausalDiagnostics.Count > 0 ? s.CausalDiagnostics[0] : "none"));
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Stage 4-5: TurnClock 额外行动上限诊断 + ReentryPolicy.StrictRuleNoReentry 阻断重入
    // -------------------------------------------------------------------------
    private static void TestV110Stage4TurnClockLoopGuardAndStrictReentryPolicy(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9541, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9542, 100, 1000, 150);
        var sk = MakeSkill(49541, SkillCategory.Status, 0, 0);
        self.Skills.Add(sk);
        var s = NewBattle(self, opp);
        s.Policy.MaxExtraActionsPerTurn = 2;
        s.Policy.Reentry = ReentryPolicy.StrictRuleNoReentry;

        for (int i = 0; i < 4; i++)
        {
            s.ExtraActions.Add(new ExtraActionEntry { Actor = self, Skill = sk, AtActionPhaseEnd = false });
        }
        TurnClock.FlushExtraActions(s, false);

        bool extraDiagOk = s.ExtraActions.Count == 2
            && s.CausalDiagnostics.Exists(d => d.Contains("MaxExtraActionsPerTurn"));

        var reentryRule = new IrRule
        {
            RuleId = "s4_reentry_rule",
            Source = RuleSource.Soul,
            Timing = RuleTiming.OnTurnStart,
            AllowReentry = true,
            Body = new List<IrStmt>
            {
                new IrStmt
                {
                    Op = "action",
                    ActionKind = ActionKind.ChangeStage,
                    TargetExpr = new IrExpr { Op = "var", VarName = "self" },
                    IntParam = (int)StatKind.Atk,
                    AmountExpr = new IrExpr { Op = "const", ConstValue = 1 }
                }
            }
        };
        var activeCtx = new ExecContext(Side.Self, self, opp);
        activeCtx.ActiveRuleIds.Add(self.InstanceId + ":s4_reentry_rule");
        ActionRecord rRec = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.TriggerRule,
            SourceSide = Side.Self,
            SourceUnit = self,
            TargetSide = Side.Self,
            TargetUnit = self,
            RuleToTrigger = reentryRule
        }, activeCtx, false);

        bool strictBlocked = rRec.Outcome == ActionOutcome.InvalidTarget && self.Stages[(int)StatKind.Atk] == 0;

        check("v110_stage4_loop_guard_diagnostic_and_strict_reentry_policy",
            extraDiagOk && strictBlocked,
            "remExtra=" + s.ExtraActions.Count + ",diagCount=" + s.CausalDiagnostics.Count + ",strict=" + strictBlocked);
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Task 1: ignoreTags:["attack_immune"] 直接识别 HookSlot.AttackImmunity，且不穿透 SkillInvalidation / ChangeHp 伤转体
    // -------------------------------------------------------------------------
    private static void TestV110Task1AttackImmunitySlotIgnoredByIgnoreTags(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9601, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9602, 100, 1000, 150);
        var sk = MakeSkill(49601, SkillCategory.Physical, 100, 0);
        sk.IsGuaranteedHit = true;
        self.Skills.Add(sk);
        var s = NewBattle(self, opp);

        // 攻方挂载 ignoreTags: ["attack_immune"]
        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "t1_ignore_atk_imm",
            OwnerSide = Side.Self, CasterSide = Side.Self, OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before, HookAction = ActionKind.UseSkill,
            IgnoreTags = new List<string> { "attack_immune" }
        });

        // 1) 守方仅声明 HookSlot.AttackImmunity（Tags 为空）-> 正常穿透并扣 1 次
        var ovSlotOnly = OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "t1_slot_only_shield",
            OwnerSide = Side.Opp, CasterSide = Side.Opp, OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before,
            HookSlot = HookSlot.AttackImmunity, HookAction = ActionKind.UseSkill,
            HookRole = HookMatchRole.AsTarget, CancelAction = true,
            RemainingCharges = 1, Tags = null
        });

        TurnClock.Phase4Or5_ExecuteAction(s, Side.Self, sk);
        bool piercedSlot = !s.Overlays.Contains(ovSlotOnly) && ovSlotOnly.RemainingCharges == 0 && opp.CurrentHp < 1000;

        // 2) 守方挂 SkillInvalidation 与 Before(ChangeHp) 伤转体 -> 不得被 ignoreTags:["attack_immune"] 穿透
        int hpBefore2 = opp.CurrentHp;
        var ovInv = OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "t1_inv_no_pierce",
            OwnerSide = Side.Opp, CasterSide = Side.Opp, OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before,
            HookSlot = HookSlot.SkillInvalidation, HookAction = ActionKind.UseSkill,
            HookRole = HookMatchRole.AsTarget, CancelAction = true,
            RemainingCharges = 1
        });
        TurnClock.Phase4Or5_ExecuteAction(s, Side.Self, sk);
        ActionRecord invRec = s.History.FindLast(r => r.Kind == ActionKind.UseSkill);
        bool invBlocked = invRec != null && invRec.SkillInvalidated && opp.CurrentHp == hpBefore2 && !s.Overlays.Contains(ovInv);

        var ovDmgBlock = OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "t1_dmg_absorb_no_pierce",
            OwnerSide = Side.Opp, CasterSide = Side.Opp, OwnerUnitInstanceId = opp.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before,
            HookSlot = HookSlot.General, HookAction = ActionKind.ChangeHp,
            HookRole = HookMatchRole.AsTarget, CancelAction = true,
            RemainingCharges = 1
        });
        ActionRecord dmgRec = ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp,
            IntParam = (int)HpChangeKind.RedDamage, Amount = 120
        }, new ExecContext(Side.Self, self, opp), false);
        bool dmgBlocked = !dmgRec.Success && opp.CurrentHp == hpBefore2 && !s.Overlays.Contains(ovDmgBlock);

        check("v110_task1_attack_immunity_slot_ignored_without_piercing_other_hooks",
            piercedSlot && invBlocked && dmgBlocked,
            "piercedSlot=" + piercedSlot + ",invBlocked=" + invBlocked + ",dmgBlocked=" + dmgBlocked);
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Task 2: Barrier 仅吸收粉伤（FixedDamage / PercentDamage），绝不吸收 RedDamage / ElementDamage
    // -------------------------------------------------------------------------
    private static void TestV110Task2BarrierIsolatedFromRedAndElementDamage(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9611, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9612, 100, 1000, 150);
        var s = NewBattle(self, opp);

        // 1) 只有 300 Barrier、0 Shield，受 200 红伤 -> Barrier 仍剩 300，直接扣 200 HP
        opp.Shield = 0;
        opp.Barrier = 300;
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp,
            IntParam = (int)HpChangeKind.RedDamage, Amount = 200
        }, new ExecContext(Side.Self, self, opp), false);
        bool case1 = opp.Barrier == 300 && opp.CurrentHp == 800;

        // 2) 300 Barrier 受 200 固伤 -> Barrier 剩 100，扣 0 HP
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp,
            IntParam = (int)HpChangeKind.FixedDamage, Amount = 200
        }, new ExecContext(Side.Self, self, opp), false);
        bool case2 = opp.Barrier == 100 && opp.CurrentHp == 800;

        // 3) 100 Shield + 300 Barrier 受 250 红伤 -> Shield 归 0，扣 150 HP (800->650)，Barrier 仍剩 300
        opp.Shield = 100;
        opp.Barrier = 300;
        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Opp, TargetUnit = opp,
            IntParam = (int)HpChangeKind.RedDamage, Amount = 250
        }, new ExecContext(Side.Self, self, opp), false);
        bool case3 = opp.Shield == 0 && opp.CurrentHp == 650 && opp.Barrier == 300;

        check("v110_task2_barrier_isolated_from_red_and_element_damage",
            case1 && case2 && case3,
            "c1=" + case1 + ",c2=" + case2 + ",c3=" + case3 + ",hp=" + opp.CurrentHp + ",sh=" + opp.Shield + ",br=" + opp.Barrier);
    }

    // -------------------------------------------------------------------------
    // V1.1.0 Task 4: 体力恢复自动标注三大来源（Skill / Soul / Item），支持按 action.healSource 独立拦截
    // -------------------------------------------------------------------------
    private static void TestV110Task4HealSourceAutoTaggedAndFilterable(Action<string, bool, string> check)
    {
        var self = MakeUnit(Side.Self, 9621, 100, 1000, 200);
        var opp = MakeUnit(Side.Opp, 9622, 100, 1000, 150);
        var healSkill = MakeSkill(49621, SkillCategory.Status, 0, 0);
        self.Skills.Add(healSkill);
        self.SoulIconId = 99621;
        var s = NewBattle(self, opp);

        var healStmt = new List<IrStmt>
        {
            new IrStmt
            {
                Op = "action",
                ActionKind = ActionKind.ChangeHp,
                TargetExpr = new IrExpr { Op = "var", VarName = "self" },
                IntParam = (int)HpChangeKind.Heal,
                AmountExpr = new IrExpr { Op = "const", ConstValue = 100 }
            }
        };
        s.Rules.SkillRules[healSkill.Id] = new List<IrRule>
        {
            new IrRule { RuleId = "t4_skill_heal", Source = RuleSource.Skill, Timing = RuleTiming.OnActionAlways, Body = healStmt }
        };
        s.Rules.SoulIconRules[99621] = new List<IrRule>
        {
            new IrRule { RuleId = "t4_soul_heal", Source = RuleSource.Soul, Timing = RuleTiming.OnTurnStart, Body = healStmt }
        };

        // 1) 挂「仅拦截技能回血」钩子
        var blockSkillHeal = OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "t4_block_skill_heal",
            OwnerSide = Side.Self, CasterSide = Side.Opp, OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before,
            HookAction = ActionKind.ChangeHp, HookRole = HookMatchRole.AsTarget,
            CancelAction = true,
            ActiveCond = new IrExpr
            {
                Op = "binOp", BinOp = "==",
                Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "action" }, PropName = "healSource" },
                Right = new IrExpr { Op = "const", ConstValue = (int)HealSource.Skill }
            }
        });

        self.CurrentHp = 500;
        TurnClock.Phase4Or5_ExecuteAction(s, Side.Self, healSkill);
        bool skillBlocked = self.CurrentHp == 500;

        ActionPipeline.DispatchTimingRules(s, self, null, RuleTiming.OnTurnStart, new ExecContext(Side.Self, self, opp));
        bool soulAllowed1 = self.CurrentHp == 600;

        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Self, TargetUnit = self,
            IntParam = (int)HpChangeKind.ItemHeal, Amount = 100
        }, new ExecContext(Side.Self, self, opp), false);
        bool itemAllowed1 = self.CurrentHp == 700;

        // 2) 换挂「仅拦截魂印回血」钩子
        s.Overlays.Remove(blockSkillHeal);
        OverlayEngine.Mount(s, new Overlay
        {
            SourceKey = "t4_block_soul_heal",
            OwnerSide = Side.Self, CasterSide = Side.Opp, OwnerUnitInstanceId = self.InstanceId,
            Scope = OverlayScope.Unit, Layer = PriorityLayer.L1_Normal,
            Kind = OverlayKind.ActionHook, HookPhase = HookPhase.Before,
            HookAction = ActionKind.ChangeHp, HookRole = HookMatchRole.AsTarget,
            CancelAction = true,
            ActiveCond = new IrExpr
            {
                Op = "binOp", BinOp = "==",
                Left = new IrExpr { Op = "prop", Source = new IrExpr { Op = "var", VarName = "action" }, PropName = "healSource" },
                Right = new IrExpr { Op = "const", ConstValue = (int)HealSource.Soul }
            }
        });

        self.CurrentHp = 500;
        ActionPipeline.DispatchTimingRules(s, self, null, RuleTiming.OnTurnStart, new ExecContext(Side.Self, self, opp));
        bool soulBlocked = self.CurrentHp == 500;

        TurnClock.Phase4Or5_ExecuteAction(s, Side.Self, healSkill);
        bool skillAllowed2 = self.CurrentHp == 600;

        ActionPipeline.Execute(s, new ActionRequest
        {
            Kind = ActionKind.ChangeHp,
            SourceSide = Side.Self, SourceUnit = self,
            TargetSide = Side.Self, TargetUnit = self,
            IntParam = (int)HpChangeKind.ItemHeal, Amount = 100
        }, new ExecContext(Side.Self, self, opp), false);
        bool itemAllowed2 = self.CurrentHp == 700;

        check("v110_task4_heal_source_auto_tagged_and_filterable",
            skillBlocked && soulAllowed1 && itemAllowed1 && soulBlocked && skillAllowed2 && itemAllowed2,
            "sBlk=" + skillBlocked + ",soOk1=" + soulAllowed1 + ",itOk1=" + itemAllowed1 + ",soBlk=" + soulBlocked + ",skOk2=" + skillAllowed2 + ",itOk2=" + itemAllowed2);
    }
}

