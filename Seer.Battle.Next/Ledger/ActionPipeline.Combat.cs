using System;
using System.Collections.Generic;
using Seer.Battle.Next.Buffs;
using Seer.Battle.Next.Combat;
using Seer.Battle.Next.Domain;
using Seer.Battle.Next.Events;
using Seer.Battle.Next.Rules;

namespace Seer.Battle.Next.Ledger
{
    /// <summary>ActionPipeline 战斗伤害子模块：技能出招 8 步、伤害缓存、抗性/护盾/分摊与统一伤害批次结算。</summary>
    public static partial class ActionPipeline
    {
        private static void BufferDamageToSession(BattleState state, ActionRequest req, ActionRecord rec, ExecContext ctx)
        {
            AttackSession ses = state.Session;
            UnitState u = req.TargetUnit;
            HpChangeKind kind = (HpChangeKind)req.IntParam;
            int dmg = req.Amount < 0 ? 0 : req.Amount;

            if (kind == HpChangeKind.ElementDamage && req.ElementId > 0 && state.TypeChart != null)
            {
                int defElem = RuleEngine.ProjectInt(state, u, ProjField.UnitElement, StatKind.Atk, u.BaseElementId, ctx);
                int mulPct = state.TypeChart.GetMultiplierPct(req.ElementId, defElem);
                dmg = (int)((long)dmg * mulPct / 100L);
            }

            // 臣服(31) 阻断攻方所有附加伤害输出（对手自身 DoT 除外）
            bool isDot = req.Tag != null && (req.Tag.StartsWith("status_dot:") || req.Tag == "drain_dot");
            if (!isDot && req.SourceUnit != null && StatusRules.BlocksAllOutgoingDamage(req.SourceUnit))
            {
                rec.Outcome = ActionOutcome.Pierced;
                rec.ActualDelta = 0;
                return;
            }

            if (kind == HpChangeKind.RedDamage)
                ses.PendingRedDamage += dmg;
            else if (kind == HpChangeKind.ElementDamage)
                ses.PendingElementDamage += dmg;
            else if (kind == HpChangeKind.WhiteTrueDamage)
            {
                if (isDot)
                {
                    ses.PendingWhiteDamage += dmg;
                    if (req.Tag == "drain_dot") ses.PendingDotDrainWhite += dmg;
                }
                else if (dmg > 0)
                {
                    ses.PendingSkillWhiteDamages.Add(new BufferedWhiteDamageEntry
                    {
                        SourceSide = req.SourceSide,
                        SourceUnit = req.SourceUnit,
                        Skill = req.Skill,
                        ActionLayer = req.ActionLayer,
                        Amount = dmg,
                        Tag = req.Tag
                    });
                }
            }
            else if (isDot)
                ses.PendingDotPinkDamage += dmg;
            else if (kind == HpChangeKind.PercentDamage)
                ses.PendingPercentDamage += dmg;
            else
                ses.PendingPinkDamage += dmg;

            rec.SettledAmount = dmg;
            rec.ActualDelta = 0;
        }

        private static void CommitUseSkill(BattleState state, ActionRequest req, ActionRecord rec, ExecContext ctx)
        {
            UnitState atk = req.SourceUnit;
            UnitState def = req.TargetUnit != null ? req.TargetUnit : state.ActiveUnit(Side.Other(req.SourceSide));
            SkillState sk = req.Skill;
            if (atk == null || atk.CurrentHp <= 0 || def == null || sk == null)
            {
                rec.Outcome = ActionOutcome.InvalidTarget;
                return;
            }

            // 扣 PP（额外行动免耗 PP）
            if (!req.IsExtraAction)
            {
                Execute(state, new ActionRequest
                {
                    Kind = ActionKind.ChangePp,
                    SourceSide = atk.Side,
                    SourceUnit = atk,
                    TargetSide = atk.Side,
                    TargetUnit = atk,
                    Skill = sk,
                    IntParam = (int)PpOp.Delta,
                    Amount = -1
                }, ctx, false);
            }

            if (state.ResolvedSkillPriorityThisTurn[atk.Side].HasValue)
            {
                rec.SettledAmount = state.ResolvedSkillPriorityThisTurn[atk.Side].Value;
                state.ResolvedSkillPriorityThisTurn[atk.Side] = null;
            }
            else
            {
                rec.SettledAmount = RuleEngine.ToInt(RuleEngine.ReadProp(state, sk, "priority", 0, ctx));
            }
            int baseAcc = sk.BaseAccuracyPct > 0 ? sk.BaseAccuracyPct : 100;
            var ses = new AttackSession
            {
                Attacker = atk,
                Defender = def,
                Skill = sk,
                AccuracyPct = baseAcc
            };
            state.Session = ses;
            ExecContext skillCtx = ctx.ChildScope(atk.Side, atk, def, sk, rec, null);

            PriorityLayer skillLayer = sk.SkillLayer > req.ActionLayer ? sk.SkillLayer : req.ActionLayer;

            try
            {
                // Step 2a：技能无效判定（发射端：子弹直接坏掉；无效时不消耗去毒、闪避或狮盔次数）
                if (RunSlotBeforeHooks(state, req, rec, skillCtx, HookSlot.SkillInvalidation, skillLayer))
                {
                    ses.SkillInvalidated = true;
                    rec.SkillInvalidated = true;
                }
                if (atk.CurrentHp <= 0) return;

                // Step 2b：技能命中效果失效判定（发射端去毒：把未失效的技能洗成纯威力技能；即使后续 MISS 或撞狮盔也已消耗）
                if (!ses.SkillInvalidated && RunSlotBeforeHooks(state, req, rec, skillCtx, HookSlot.HitEffectSuppression, skillLayer))
                {
                    ses.HitEffectsSuppressed = true;
                    rec.HitEffectsSuppressed = true;
                }
                if (atk.CurrentHp <= 0) return;

                // Step 3：BeforeAttack 魂印轨（恒执行，可修正命中率/挂载穿透；技能轨延迟至 Step 5a 狮盔判定后执行，确保狮盔整招拦截）
                DispatchTimingRules(state, atk, null, RuleTiming.BeforeAttack, skillCtx);
                if (atk.CurrentHp <= 0) return;

                // Step 4：命中与闪避判定（仅未失效的技能进入弹道判定；MISS 时不会进入防御侧狮盔判定）
                if (!ses.SkillInvalidated)
                {
                    var guaranteedMatched = new List<Overlay>();
                    bool guaranteed = RuleEngine.ProjectSkillInt(state, sk, ProjField.SkillGuaranteedHit, sk.IsGuaranteedHit ? 1 : 0, skillCtx, guaranteedMatched) != 0;
                    OverlayEngine.ConsumeProjectionCharges(state, guaranteedMatched);

                    bool blindForceMiss = StatusRules.CheckBlindMustHitFail(atk, sk, guaranteed, state.Rng);
                    if (blindForceMiss)
                    {
                        ses.IsHit = false;
                    }
                    else
                    {
                        bool accPassed = true;
                        if (!guaranteed)
                        {
                            var accMatched = new List<Overlay>();
                            int accPct = RuleEngine.ProjectInt(state, atk, ProjField.SessionAccuracyPct, StatKind.Atk, ses.AccuracyPct, skillCtx, def, accMatched);
                            int hitStage = RuleEngine.ToInt(RuleEngine.ReadProp(state, atk, "stage", (int)StatKind.Hit, skillCtx));
                            double hitMul = DamageMath.GetHitStageMultiplier(hitStage);
                            int finalAcc = (int)Math.Floor(accPct * hitMul);
                            accPassed = state.Rng == null || state.Rng.RollPercent(finalAcc);
                            OverlayEngine.ConsumeProjectionCharges(state, accMatched);
                        }

                        if (!accPassed)
                        {
                            ses.IsHit = false;
                        }
                        else
                        {
                            // 闪避率位于命中等级掷骰之后独立结算；必中仍按 L2_Pierce 穿透普通闪避
                            PriorityLayer hitLayer = guaranteed ? PriorityLayer.L2_Pierce : PriorityLayer.L1_Normal;
                            bool dodged = RunSlotBeforeHooks(state, req, rec, skillCtx, HookSlot.Dodge, hitLayer);
                            if (atk.CurrentHp <= 0) return;
                            ses.IsHit = !dodged;
                        }
                    }
                    rec.HitFlag = ses.IsHit;
                }

                // Step 5a：狮盔 / 免疫攻击判定（防御侧抗毒罩子：仅未失效且命中的攻击才撞上罩子并消耗次数）
                if (!ses.SkillInvalidated && ses.IsHit && RunSlotBeforeHooks(state, req, rec, skillCtx, HookSlot.AttackImmunity, skillLayer))
                {
                    ses.AttackImmuned = true;
                    rec.AttackImmuned = true;
                }
                if (atk.CurrentHp <= 0) return;

                // Step 5b-pre：BeforeAttack 技能轨 + 守方受攻命中前（Before(UseSkill) + tags:["before_being_hit"]，仅未失效、命中且未被狮盔挡住时执行，位于红伤计算前）
                if (!ses.SkillInvalidated && ses.IsHit && !ses.AttackImmuned)
                {
                    DispatchTimingRules(state, atk, sk, RuleTiming.BeforeAttack, skillCtx, false, false);
                    if (atk.CurrentHp <= 0) return;
                    RunPreDamageDefenderHooks(state, req, rec, skillCtx);
                    if (atk.CurrentHp <= 0 || def.CurrentHp <= 0) return;
                }

                // Step 5b：计算伤害（暂不扣血；技能无效与狮盔阻断红伤，技能命中效果失效不阻断红伤）
                if (!ses.SkillInvalidated && ses.IsHit && !ses.AttackImmuned && (sk.Category == SkillCategory.Physical || sk.Category == SkillCategory.Special))
                {
                    int skElem = RuleEngine.ToInt(RuleEngine.ReadProp(state, sk, "elementId", 0, skillCtx));
                    int defElem = RuleEngine.ToInt(RuleEngine.ReadProp(state, def, "elementId", 0, skillCtx));
                    ses.TypeMulPct = state.TypeChart != null ? state.TypeChart.GetMultiplierPct(skElem, defElem) : 100;
                    var typeMulMatched = new List<Overlay>();
                    int finalTypeMul = RuleEngine.ProjectInt(state, atk, ProjField.SessionTypeMulPct, StatKind.Atk, ses.TypeMulPct, skillCtx, def, typeMulMatched);
                    OverlayEngine.ConsumeProjectionCharges(state, typeMulMatched);
                    rec.TypeMulPct = finalTypeMul;

                    var critMatched = new List<Overlay>();
                    int critRateBps = RuleEngine.ProjectCritRateBps(state, atk, ses.CritRateBps, skillCtx, def, critMatched);
                    ses.IsCrit = state.ForceCritMode > 0
                        ? true
                        : (state.ForceCritMode == 0
                            ? false
                            : (critRateBps >= 10000 || (critRateBps > 0 && state.Rng != null && state.Rng.NextInt(10000) < critRateBps)));
                    OverlayEngine.ConsumeProjectionCharges(state, critMatched);
                    rec.CritFlag = ses.IsCrit;

                    if (StatusRules.BlocksAllOutgoingDamage(atk))
                    {
                        ses.ComputedDamage = 0;
                    }
                    else
                    {
                        var powerMatched = new List<Overlay>();
                        ses.ComputedDamage = DamageMath.Compute(state, atk, def, sk, skElem, finalTypeMul, ses.IsCrit, skillCtx, powerMatched);
                        OverlayEngine.ConsumeProjectionCharges(state, powerMatched);

                        var dmgMatched = new List<Overlay>();
                        ses.PendingRedDamage += RuleEngine.ProjectInt(state, atk, ProjField.SessionDamage, StatKind.Atk, ses.ComputedDamage, skillCtx, def, dmgMatched);
                        OverlayEngine.ConsumeProjectionCharges(state, dmgMatched);
                    }
                }

                // Step 6：行动效果结算（魂印轨/技能轨分离）+ 对方异常 DoT 累加三通道（暂不扣血）
                ses.IsBufferingDamage = true;
                if (!ses.SkillInvalidated && ses.IsHit)
                {
                    bool skipSkillHit = ses.AttackImmuned || ses.HitEffectsSuppressed;
                    DispatchTimingRules(state, atk, sk, RuleTiming.OnActionHit, skillCtx, skipSkillHit);
                }
                DispatchTimingRules(state, atk, sk, RuleTiming.OnActionAlways, skillCtx, ses.SkillInvalidated || ses.AttackImmuned);

                // 若 Step 6 发生强制中切，DoT 与 Step 7 仅作用在仍处于场上的目标
                UnitState curDef = state.ActiveUnit(def.Side);
                if (curDef == def && def.CurrentHp > 0 && !state.SideDotSettledThisTurn[def.Side])
                {
                    state.SideDotSettledThisTurn[def.Side] = true;
                    StatusRules.AccumulateEndOfActionDot(state, def, skillCtx);
                }
                ses.IsBufferingDamage = false;

                // Step 7：四通道并行结算（Phase A 独立结算各通道抗性/护盾/分摊 -> Phase B 统一原子扣血与单次致死闸门 -> Phase C 后置回调与唯一阵亡派发）
                if (curDef == def && def.CurrentHp > 0)
                {
                    SettleStep7ParallelDamage(state, atk, def, sk, ses, skillLayer, skillCtx);
                }

                ses.TotalDealtDamage = ses.ActualRedDamage + ses.ActualElementDamage + ses.ActualPinkDamage + ses.ActualWhiteDamage;
                rec.ActualDelta = ses.ActualRedDamage; // 攻击主伤害独立记入 UseSkill.ActualDelta，总伤见 session.totalDealtDamage
                skillCtx.LastRecord = rec;

                // Step 8：攻方 AfterHit（魂印轨/技能轨分离）与守方受击轨 AfterBeingHit（技能无效与 MISS 不算受击；狮盔与命中效果失效仍触发受击反馈）
                if (!ses.SkillInvalidated && ses.IsHit)
                {
                    bool skipSkillHit = ses.AttackImmuned || ses.HitEffectsSuppressed;
                    DispatchTimingRules(state, atk, sk, RuleTiming.AfterHit, skillCtx, skipSkillHit);
                    ExecContext defCtx = skillCtx.ChildScope(def.Side, def, atk, sk, rec, null);
                    DispatchTimingRules(state, def, null, RuleTiming.AfterBeingHit, defCtx);
                }
            }
            finally
            {
                OverlayEngine.OnActionEnd(state, atk.Side);
                state.Session = null;
            }

            FlushPendingEnter(state, skillCtx);
        }

        private sealed class DamageBatchChannel
        {
            public ActionRequest Req;
            public ActionRecord Rec;
            public int SeqBeforeCommit;
            public int SettledDamage;
            public bool Cancelled;
            public bool TrackAsRed;
            public bool TrackAsElement;
            public bool TrackAsPink;
            public bool TrackAsWhite;
            public bool IsWhiteDot;
        }

        private static int ApplyDamageResistance(UnitState target, HpChangeKind kind, int dmg, bool isCrit)
        {
            if (dmg <= 0 || target == null || target.Resistance == null || !target.Resistance.Enabled)
                return dmg;

            int pct = 0;
            if (kind == HpChangeKind.RedDamage)
            {
                if (isCrit) pct = target.Resistance.CritResistPct;
            }
            else if (kind == HpChangeKind.FixedDamage)
            {
                pct = target.Resistance.FixedDamageResistPct;
            }
            else if (kind == HpChangeKind.PercentDamage)
            {
                pct = target.Resistance.PercentDamageResistPct;
            }
            // WhiteTrueDamage / ElementDamage / Heal / ItemHeal 不吃伤害抗性

            if (pct <= 0) return dmg;
            if (pct >= 100) return 0;

            int reduced = (int)((long)dmg * (100 - pct) / 100L);
            return reduced < 0 ? 0 : reduced;
        }

        private static int ResolveDamageAmount(BattleState state, UnitState u, ActionRequest req, ActionRecord rec, ExecContext ctx)
        {
            HpChangeKind kind = (HpChangeKind)req.IntParam;
            int dmg = req.Amount < 0 ? 0 : req.Amount;
            if (kind == HpChangeKind.ElementDamage && req.ElementId > 0 && state.TypeChart != null)
            {
                int defElem = RuleEngine.ProjectInt(state, u, ProjField.UnitElement, StatKind.Atk, u.BaseElementId, ctx);
                int mulPct = state.TypeChart.GetMultiplierPct(req.ElementId, defElem);
                dmg = (int)((long)dmg * mulPct / 100L);
            }

            // 2018 伤害抗性：每条通道至多减免一次（暴击红伤 / 固定粉伤 / 百分比粉伤；白伤不吃抗性）
            dmg = ApplyDamageResistance(u, kind, dmg, req.IsCrit);

            // 规范 Step 7：红伤/属性伤害仅经普通护盾(Shield)；粉伤(固伤/百分比)仅经护罩(Barrier)；白字真伤直扣
            if (kind != HpChangeKind.WhiteTrueDamage && req.ActionLayer < PriorityLayer.L2_Pierce && dmg > 0 &&
                !RuleEngine.IsUnitSuppressed(state, u, SuppressFlags.Shields, ctx))
            {
                if ((kind == HpChangeKind.RedDamage || kind == HpChangeKind.ElementDamage) && u.Shield > 0)
                {
                    int tryAbsorb = dmg < u.Shield ? dmg : u.Shield;
                    ActionRecord shRec = Execute(state, new ActionRequest
                    {
                        Kind = ActionKind.ChangeShield,
                        SourceSide = req.SourceSide,
                        SourceUnit = req.SourceUnit,
                        TargetSide = u.Side,
                        TargetUnit = u,
                        IntParam = (int)ShieldSlot.Shield,
                        IntParam2 = (int)ShieldOp.Delta,
                        Amount = -tryAbsorb
                    }, ctx, false);
                    int actualAbsorbed = (shRec.Success && shRec.ActualDelta < 0) ? -shRec.ActualDelta : 0;
                    dmg -= actualAbsorbed;
                }

                if ((kind == HpChangeKind.FixedDamage || kind == HpChangeKind.PercentDamage) && dmg > 0 && u.Barrier > 0)
                {
                    int tryAbsorb = dmg < u.Barrier ? dmg : u.Barrier;
                    ActionRecord brRec = Execute(state, new ActionRequest
                    {
                        Kind = ActionKind.ChangeShield,
                        SourceSide = req.SourceSide,
                        SourceUnit = req.SourceUnit,
                        TargetSide = u.Side,
                        TargetUnit = u,
                        IntParam = (int)ShieldSlot.Barrier,
                        IntParam2 = (int)ShieldOp.Delta,
                        Amount = -tryAbsorb
                    }, ctx, false);
                    int actualAbsorbed = (brRec.Success && brRec.ActualDelta < 0) ? -brRec.ActualDelta : 0;
                    dmg -= actualAbsorbed;
                }
            }

            if (dmg > 0 && !u.IsCompanion)
            {
                dmg = ApplyCompanionDamageRedirect(state, u, kind, dmg, req, rec, ctx);
            }

            if (dmg < 0) dmg = 0;
            rec.SettledAmount = dmg;
            return dmg;
        }

        private static void SettleStep7ParallelDamage(
            BattleState state,
            UnitState atk,
            UnitState def,
            SkillState sk,
            AttackSession ses,
            PriorityLayer skillLayer,
            ExecContext skillCtx)
        {
            var channels = new List<DamageBatchChannel>(6 + ses.PendingSkillWhiteDamages.Count);
            if (ses.PendingRedDamage > 0)
            {
                channels.Add(new DamageBatchChannel
                {
                    TrackAsRed = true,
                    Req = new ActionRequest
                    {
                        Kind = ActionKind.ChangeHp,
                        ActionLayer = skillLayer,
                        SourceSide = atk.Side,
                        SourceUnit = atk,
                        TargetSide = def.Side,
                        TargetUnit = def,
                        Skill = sk,
                        IsCrit = ses.IsCrit,
                        IntParam = (int)HpChangeKind.RedDamage,
                        Amount = ses.PendingRedDamage
                    }
                });
            }
            // 属性伤独立通道（不吃暴击抗性、不污染 ActualRedDamage，保留属性伤仅过普通护盾原意；缓冲时已乘克制故 ElementId=0）
            if (ses.PendingElementDamage > 0)
            {
                channels.Add(new DamageBatchChannel
                {
                    TrackAsElement = true,
                    Req = new ActionRequest
                    {
                        Kind = ActionKind.ChangeHp,
                        ActionLayer = skillLayer,
                        SourceSide = atk.Side,
                        SourceUnit = atk,
                        TargetSide = def.Side,
                        TargetUnit = def,
                        Skill = sk,
                        IsCrit = false,
                        ElementId = 0,
                        IntParam = (int)HpChangeKind.ElementDamage,
                        Amount = ses.PendingElementDamage
                    }
                });
            }
            if (ses.PendingPinkDamage > 0)
            {
                channels.Add(new DamageBatchChannel
                {
                    TrackAsPink = true,
                    Req = new ActionRequest
                    {
                        Kind = ActionKind.ChangeHp,
                        ActionLayer = skillLayer,
                        SourceSide = atk.Side,
                        SourceUnit = atk,
                        TargetSide = def.Side,
                        TargetUnit = def,
                        Skill = sk,
                        IntParam = (int)HpChangeKind.FixedDamage,
                        Amount = ses.PendingPinkDamage
                    }
                });
            }
            if (ses.PendingPercentDamage > 0)
            {
                channels.Add(new DamageBatchChannel
                {
                    TrackAsPink = true,
                    Req = new ActionRequest
                    {
                        Kind = ActionKind.ChangeHp,
                        ActionLayer = skillLayer,
                        SourceSide = atk.Side,
                        SourceUnit = atk,
                        TargetSide = def.Side,
                        TargetUnit = def,
                        Skill = sk,
                        IntParam = (int)HpChangeKind.PercentDamage,
                        Amount = ses.PendingPercentDamage
                    }
                });
            }
            // 沉默粉伤 DoT 独立走 L1_Normal，绝不继承攻方 L2 穿透层，也不计入攻方造成伤害
            if (ses.PendingDotPinkDamage > 0)
            {
                channels.Add(new DamageBatchChannel
                {
                    Req = new ActionRequest
                    {
                        Kind = ActionKind.ChangeHp,
                        ActionLayer = PriorityLayer.L1_Normal,
                        SourceSide = -1,
                        SourceUnit = null,
                        TargetSide = def.Side,
                        TargetUnit = def,
                        IntParam = (int)HpChangeKind.FixedDamage,
                        Amount = ses.PendingDotPinkDamage,
                        Tag = "status_dot:30"
                    }
                });
            }
            // 技能/魂印白字真伤独立通道：保留来源、穿透层与标签（含 allow_mutual_death），计入造成伤害与击杀，不被寄生回血误吞
            for (int i = 0; i < ses.PendingSkillWhiteDamages.Count; i++)
            {
                BufferedWhiteDamageEntry we = ses.PendingSkillWhiteDamages[i];
                if (we == null || we.Amount <= 0) continue;
                channels.Add(new DamageBatchChannel
                {
                    TrackAsWhite = true,
                    Req = new ActionRequest
                    {
                        Kind = ActionKind.ChangeHp,
                        ActionLayer = we.ActionLayer,
                        SourceSide = we.SourceSide,
                        SourceUnit = we.SourceUnit,
                        TargetSide = def.Side,
                        TargetUnit = def,
                        Skill = we.Skill,
                        IntParam = (int)HpChangeKind.WhiteTrueDamage,
                        Amount = we.Amount,
                        Tag = we.Tag
                    }
                });
            }
            if (ses.PendingWhiteDamage > 0)
            {
                channels.Add(new DamageBatchChannel
                {
                    IsWhiteDot = true,
                    Req = new ActionRequest
                    {
                        Kind = ActionKind.ChangeHp,
                        ActionLayer = PriorityLayer.L1_Normal,
                        SourceSide = -1,
                        SourceUnit = null,
                        TargetSide = def.Side,
                        TargetUnit = def,
                        IntParam = (int)HpChangeKind.WhiteTrueDamage,
                        Amount = ses.PendingWhiteDamage,
                        Tag = "status_dot_white"
                    }
                });
            }

            if (channels.Count == 0) return;
            SettleDamageBatch(state, def, channels, skillCtx, ses, atk);
        }

        /// <summary>
        /// 统一伤害批次结算引擎（同时服务普通单通道 ChangeHp 与 Step 7 四通道并行结算）：
        /// 1. 实扣守恒：sum(ActualDelta) == hpBefore - hpAfter；
        /// 2. 致死唯一：仅在提交瞬间捕获 diedInCommit，杜绝 After 嵌套致死引起的重复派发死亡；
        /// 3. 先落账后反应：endure.onSuccess 与 endure.onFail 均延迟至 HP 提交与 History 落账后按序执行。
        /// </summary>
        private static void SettleDamageBatch(
            BattleState state,
            UnitState target,
            List<DamageBatchChannel> channels,
            ExecContext ctx,
            AttackSession ses,
            UnitState drainHealTarget)
        {
            if (target == null || channels == null || channels.Count == 0) return;

            // Phase A：各通道独立走非 endure 的 Before(ChangeHp) 钩子 + 抗性 + 护盾/护罩 + 伴灵分摊（暂不扣血、不判免死、不派发死亡）
            for (int i = 0; i < channels.Count; i++)
            {
                DamageBatchChannel ch = channels[i];
                ActionRequest r = ch.Req;
                ActionRecord rec = ch.Rec;
                if (rec == null)
                {
                    rec = new ActionRecord
                    {
                        Turn = state.Turn,
                        Kind = r.Kind,
                        Outcome = ActionOutcome.Succeeded,
                        SourceSide = r.SourceSide,
                        SourceUnit = r.SourceUnit,
                        TargetSide = r.TargetSide,
                        TargetUnit = r.TargetUnit,
                        Skill = r.Skill,
                        Tag = r.Tag,
                        IntParam = r.IntParam
                    };
                    ch.Rec = rec;
                }

                if (RunGeneralBeforeHooks(state, r, rec, ctx, false))
                {
                    ch.Cancelled = true;
                    continue;
                }

                if (target.CurrentHp <= 0)
                {
                    rec.Outcome = ActionOutcome.InvalidTarget;
                    state.History.Add(rec);
                    ch.Cancelled = true;
                    continue;
                }

                ch.SeqBeforeCommit = state.NextOverlaySeq;
                ch.SettledDamage = ResolveDamageAmount(state, target, r, rec, ctx);
            }

            // Phase B：统一原子扣血 + 单次致死闸门（致死存活律 -> endure，onSuccess/onFail 均延迟至记账之后）
            long totalSettled = 0;
            DamageBatchChannel lethalCh = null;
            bool hasAllowMutualDeath = false;
            for (int i = 0; i < channels.Count; i++)
            {
                DamageBatchChannel ch = channels[i];
                if (ch.Cancelled || ch.SettledDamage <= 0) continue;
                totalSettled += ch.SettledDamage;
                if (string.Equals(ch.Req.Tag, "allow_mutual_death", StringComparison.Ordinal))
                    hasAllowMutualDeath = true;
                if (lethalCh == null ||
                    ch.Req.ActionLayer > lethalCh.Req.ActionLayer ||
                    (ch.Req.ActionLayer == lethalCh.Req.ActionLayer && lethalCh.Req.SourceUnit == null && ch.Req.SourceUnit != null))
                {
                    lethalCh = ch;
                }
            }

            int hpBefore = target.CurrentHp;
            bool survivedByLethalGate = false;
            bool survivedByMutualDeathGuard = false;
            List<DeferredHookCall> deferredEndure = null;

            if (hpBefore > 0 && totalSettled > 0 && lethalCh != null)
            {
                if ((long)hpBefore - totalSettled <= 0)
                {
                    UnitState oppActive = state.ActiveUnit(Side.Other(target.Side));
                    if (target == state.ActiveUnit(target.Side) && oppActive != null && oppActive.CurrentHp <= 0
                        && !hasAllowMutualDeath)
                    {
                        // 先致死保护：绝不倒扣/篡改 SettledAmount 伤害值，仅由保护机制保留/回至 1 血
                        target.CurrentHp = 1;
                        survivedByLethalGate = true;
                        survivedByMutualDeathGuard = true;
                    }
                    else
                    {
                        deferredEndure = new List<DeferredHookCall>(2);
                        if (RunSlotBeforeHooks(state, lethalCh.Req, lethalCh.Rec, ctx, HookSlot.LethalGuard, lethalCh.Req.ActionLayer, target, deferredEndure))
                        {
                            if (target.CurrentHp > 1) target.CurrentHp = 1;
                            survivedByLethalGate = true;
                        }
                    }
                }

                if (!survivedByLethalGate)
                {
                    long afterHp = (long)hpBefore - totalSettled;
                    target.CurrentHp = afterHp < 0 ? 0 : (int)afterHp;
                }
            }

            // 致死唯一事实：仅在原子提交瞬间捕获，杜绝 After 嵌套扣血致死后外层重复判死
            bool diedInCommit = hpBefore > 0 && target.CurrentHp <= 0;

            // 按通道顺序分摊实扣 ActualDelta 并逐条落账至 state.History（保证实扣守恒与 TurnSnapshot 账实一致）
            int remainingActual = hpBefore - target.CurrentHp;
            if (remainingActual < 0) remainingActual = 0;
            int whiteActualDelta = 0;
            for (int i = 0; i < channels.Count; i++)
            {
                DamageBatchChannel ch = channels[i];
                if (ch.Cancelled) continue;
                int actual = ch.SettledDamage <= remainingActual ? ch.SettledDamage : remainingActual;
                if (actual < 0) actual = 0;
                ch.Rec.ActualDelta = actual;
                if (survivedByMutualDeathGuard && ch.SettledDamage > 0)
                    ch.Rec.MutualDeathProtected = true;
                remainingActual -= actual;
                state.History.Add(ch.Rec);

                if (ses != null)
                {
                    if (ch.TrackAsRed) ses.ActualRedDamage += actual;
                    else if (ch.TrackAsElement) ses.ActualElementDamage += actual;
                    else if (ch.TrackAsPink) ses.ActualPinkDamage += actual;
                    else if (ch.TrackAsWhite) ses.ActualWhiteDamage += actual;
                }
                if (ch.IsWhiteDot) whiteActualDelta += actual;
            }

            // Phase C：按严格因果序派发 endure 延迟回调（含 onSuccess 与 onFail） -> 寄生白伤回血 -> 各通道 After(ChangeHp) -> 唯一一次 DispatchUnitDeath
            if (deferredEndure != null)
            {
                for (int i = 0; i < deferredEndure.Count; i++)
                {
                    DeferredHookCall call = deferredEndure[i];
                    FireCallbackGuarded(state, call.OvKey, call.Effects, call.Ctx, call.Outcome);
                }
            }

            if (ses != null && ses.PendingDotDrainWhite > 0 && whiteActualDelta > 0 && drainHealTarget != null && drainHealTarget.CurrentHp > 0)
            {
                int healAmt = whiteActualDelta < ses.PendingDotDrainWhite ? whiteActualDelta : ses.PendingDotDrainWhite;
                Execute(state, new ActionRequest
                {
                    Kind = ActionKind.ChangeHp,
                    SourceSide = drainHealTarget.Side,
                    SourceUnit = drainHealTarget,
                    TargetSide = drainHealTarget.Side,
                    TargetUnit = drainHealTarget,
                    IntParam = (int)HpChangeKind.Heal,
                    Amount = healAmt,
                    Tag = "drain_dot_heal"
                }, ctx, false);
            }

            for (int i = 0; i < channels.Count; i++)
            {
                DamageBatchChannel ch = channels[i];
                if (ch.Cancelled || !ch.Rec.Success) continue;
                RunAfterHooks(state, ch.Req, ch.Rec, ctx, ch.SeqBeforeCommit);
            }

            if (diedInCommit && target.CurrentHp <= 0 && lethalCh != null)
            {
                DispatchUnitDeath(state, target, lethalCh.Req, lethalCh.Rec, ctx);
            }
        }

        private static int ApplyCompanionDamageRedirect(
            BattleState state,
            UnitState host,
            HpChangeKind kind,
            int dmg,
            ActionRequest req,
            ActionRecord rec,
            ExecContext ctx)
        {
            UnitState comp = state.FindBoundCompanion(host);
            if (comp == null || comp.CurrentHp <= 0) return dmg;

            ExecContext redirCtx = ctx != null
                ? ctx.ChildScope(host.Side, host, req.SourceUnit, req.Skill, rec, null, null, req)
                : new ExecContext(host.Side, host, req.SourceUnit) { CurrentRequest = req };
            var redirMatched = new List<Overlay>();
            int pct = RuleEngine.ProjectInt(state, req.SourceUnit, ProjField.DamageRedirectPct, StatKind.MaxHp, 0, redirCtx, host, redirMatched);
            if (pct <= 0) return dmg;
            if (pct > 100) pct = 100;

            int share = (int)((long)dmg * pct / 100L);
            if (share <= 0) return dmg;
            OverlayEngine.ConsumeProjectionCharges(state, redirMatched);

            HpChangeKind fwdKind = kind == HpChangeKind.WhiteTrueDamage
                ? HpChangeKind.WhiteTrueDamage
                : ((kind == HpChangeKind.RedDamage || kind == HpChangeKind.ElementDamage)
                    ? HpChangeKind.RedDamage
                    : (kind == HpChangeKind.PercentDamage
                        ? HpChangeKind.PercentDamage
                        : HpChangeKind.FixedDamage));

            Execute(state, new ActionRequest
            {
                Kind = ActionKind.ChangeHp,
                ActionLayer = req.ActionLayer,
                SourceSide = req.SourceSide,
                SourceUnit = req.SourceUnit,
                TargetSide = comp.Side,
                TargetUnit = comp,
                Skill = req.Skill,
                IntParam = (int)fwdKind,
                Amount = share,
                Tag = "companion_redirect"
            }, redirCtx, false);

            return dmg > share ? dmg - share : 0;
        }

    }
}
