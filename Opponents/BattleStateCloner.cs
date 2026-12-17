using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Seer.Battle.Next.Buffs;
using Seer.Battle.Next.Core;
using Seer.Battle.Next.Domain;

namespace Seer.Opponents
{
    /// <summary>
    /// Creates an isolated deep copy of a live BattleState for off-thread AI forward simulation.
    /// Shares immutable engine resources (Rules, TypeChart, Policy, IR AST nodes, SkillEffectBinding)
    /// and deep-copies all mutable battle state with full UnitState/SkillState reference remapping.
    /// Never mutates the source BattleState or its live Rng.
    /// </summary>
    public static class BattleStateCloner
    {
        public static BattleState Clone(BattleState source, int? rngSeed = null)
        {
            if (source == null) throw new ArgumentNullException("source");

            var unitMap = new Dictionary<UnitState, UnitState>(ReferenceEqualityComparer<UnitState>.Instance);
            var skillMap = new Dictionary<SkillState, SkillState>(ReferenceEqualityComparer<SkillState>.Instance);

            var clone = new BattleState
            {
                Turn = source.Turn,
                FirstSide = source.FirstSide,
                NoOrderThisTurn = source.NoOrderThisTurn,
                BattleEnded = source.BattleEnded,
                Policy = source.Policy,
                TypeChart = source.TypeChart,
                Rules = source.Rules,
                ForceCritMode = source.ForceCritMode,
                NextOverlaySeq = source.NextOverlaySeq,
                NextShieldSeq = source.NextShieldSeq,
                NextCompanionInstanceId = source.NextCompanionInstanceId,
                Rng = new XorShiftRng(rngSeed.HasValue ? rngSeed.Value : DeriveSeed(source))
            };

            for (int side = 0; side < Side.Count; side++)
            {
                clone.ActionCancelledThisTurn[side] = source.ActionCancelledThisTurn[side];
                clone.SideDotSettledThisTurn[side] = source.SideDotSettledThisTurn[side];
                CopyTeam(source.Teams[side], clone.Teams[side], unitMap, skillMap);
            }

            for (int i = 0; i < source.PendingEnterUnits.Count; i++)
                clone.PendingEnterUnits.Add(RemapUnit(source.PendingEnterUnits[i], unitMap));

            for (int i = 0; i < source.ExtraActions.Count; i++)
            {
                var ea = source.ExtraActions[i];
                if (ea == null) continue;
                clone.ExtraActions.Add(new ExtraActionEntry
                {
                    Actor = RemapUnit(ea.Actor, unitMap),
                    Skill = RemapSkill(ea.Skill, skillMap),
                    AtActionPhaseEnd = ea.AtActionPhaseEnd
                });
            }

            for (int i = 0; i < source.Overlays.Count; i++)
            {
                var ov = source.Overlays[i];
                if (ov != null) clone.Overlays.Add(CloneOverlay(ov, unitMap, skillMap));
            }

            for (int i = 0; i < source.Marks.Count; i++)
            {
                var mk = source.Marks[i];
                if (mk != null) clone.Marks.Add(CloneMark(mk));
            }

            for (int i = 0; i < source.History.Count; i++)
            {
                var rec = source.History[i];
                if (rec != null) clone.History.Add(CloneActionRecord(rec, unitMap, skillMap));
            }

            if (source.Session != null)
                clone.Session = CloneAttackSession(source.Session, unitMap, skillMap);

            return clone;
        }

        private static void CopyTeam(
            TeamState src,
            TeamState dst,
            Dictionary<UnitState, UnitState> unitMap,
            Dictionary<SkillState, SkillState> skillMap)
        {
            if (src == null) return;
            dst.Side = src.Side;
            dst.ActiveIndex = src.ActiveIndex;
            dst.TitleId = src.TitleId;
            dst.ClothIds = CloneIntArray(src.ClothIds);

            for (int i = 0; i < src.Units.Count; i++)
            {
                var u = src.Units[i];
                if (u != null) dst.Units.Add(CloneUnit(u, unitMap, skillMap));
            }

            for (int i = 0; i < src.Companions.Count; i++)
            {
                var c = src.Companions[i];
                if (c != null) dst.Companions.Add(CloneUnit(c, unitMap, skillMap));
            }

            if (src.Items != null)
            {
                for (int i = 0; i < src.Items.Count; i++)
                {
                    var item = src.Items[i];
                    if (item != null)
                    {
                        dst.Items.Add(new BattleItemSlot
                        {
                            ItemId = item.ItemId,
                            Kind = item.Kind,
                            Amount = item.Amount,
                            Count = item.Count
                        });
                    }
                }
            }
        }

        private static UnitState CloneUnit(
            UnitState src,
            Dictionary<UnitState, UnitState> unitMap,
            Dictionary<SkillState, SkillState> skillMap)
        {
            UnitState existing;
            if (unitMap.TryGetValue(src, out existing)) return existing;

            var u = new UnitState
            {
                InstanceId = src.InstanceId,
                CatchTime = src.CatchTime,
                PetId = src.PetId,
                Level = src.Level,
                Gender = src.Gender,
                Dv = src.Dv,
                Side = src.Side,
                SoulId = src.SoulId,
                SoulIconId = src.SoulIconId,
                SoulArgs = CloneIntArray(src.SoulArgs),
                CurrentHp = src.CurrentHp,
                MaxHp = src.MaxHp,
                BaseElementId = src.BaseElementId,
                IsCompanion = src.IsCompanion,
                CompanionKey = src.CompanionKey,
                OwnerUnitInstanceId = src.OwnerUnitInstanceId,
                Resistance = src.Resistance != null ? src.Resistance.Clone() : new ResistanceProfile()
            };

            Array.Copy(src.BaseStats, u.BaseStats, src.BaseStats.Length);
            Array.Copy(src.Stages, u.Stages, src.Stages.Length);

            for (int i = 0; i < src.ShieldSlots.Count; i++)
            {
                var s = src.ShieldSlots[i];
                if (s != null) u.ShieldSlots.Add(new ShieldEntry { SourceKey = s.SourceKey, Current = s.Current, MountSeq = s.MountSeq });
            }

            for (int i = 0; i < src.BarrierSlots.Count; i++)
            {
                var b = src.BarrierSlots[i];
                if (b != null) u.BarrierSlots.Add(new ShieldEntry { SourceKey = b.SourceKey, Current = b.Current, MountSeq = b.MountSeq });
            }

            for (int i = 0; i < src.Statuses.Count; i++)
            {
                var st = src.Statuses[i];
                if (st != null) u.Statuses.Add(new StatusEntry { StatusId = st.StatusId, RemainingTurns = st.RemainingTurns });
            }

            for (int i = 0; i < src.Skills.Count; i++)
            {
                var sk = src.Skills[i];
                if (sk != null) u.Skills.Add(CloneSkill(sk, skillMap));
            }

            unitMap[src] = u;
            return u;
        }

        private static SkillState CloneSkill(SkillState src, Dictionary<SkillState, SkillState> skillMap)
        {
            SkillState existing;
            if (skillMap.TryGetValue(src, out existing)) return existing;

            var sk = new SkillState
            {
                Id = src.Id,
                CurrentPp = src.CurrentPp,
                MaxPp = src.MaxPp,
                Power = src.Power,
                Priority = src.Priority,
                ElementId = src.ElementId,
                BaseAccuracyPct = src.BaseAccuracyPct,
                Category = src.Category,
                IsFifth = src.IsFifth,
                IsGuaranteedHit = src.IsGuaranteedHit,
                SkillLayer = src.SkillLayer
            };

            // SkillEffectBinding is immutable static skill metadata; sharing entries is safe.
            if (src.Effects.Count > 0) sk.Effects.AddRange(src.Effects);

            skillMap[src] = sk;
            return sk;
        }

        private static Overlay CloneOverlay(
            Overlay src,
            Dictionary<UnitState, UnitState> unitMap,
            Dictionary<SkillState, SkillState> skillMap)
        {
            var ov = new Overlay
            {
                MountSeq = src.MountSeq,
                SourceRuleId = src.SourceRuleId,
                SourceKey = src.SourceKey,
                MergePolicy = src.MergePolicy,
                Scope = src.Scope,
                OwnerSide = src.OwnerSide,
                OwnerUnitInstanceId = src.OwnerUnitInstanceId,
                CasterSide = src.CasterSide,
                CasterUnitInstanceId = src.CasterUnitInstanceId,
                RemainingTurns = src.RemainingTurns,
                RemainingCharges = src.RemainingCharges,
                RemoveOnLeave = src.RemoveOnLeave,
                RemoveOnActionEnd = src.RemoveOnActionEnd,
                PendingNextTurn = src.PendingNextTurn,
                EverTriggered = src.EverTriggered,
                Kind = src.Kind,
                SuppressMask = src.SuppressMask,
                HookPhase = src.HookPhase,
                HookRole = src.HookRole,
                HookAction = src.HookAction,
                HookSlot = src.HookSlot,
                CancelAction = src.CancelAction,
                // Read-only IR AST references shared directly (zero AST copying).
                RewriteAmountExpr = src.RewriteAmountExpr,
                ProjField = src.ProjField,
                ProjStat = src.ProjStat,
                ProjOp = src.ProjOp,
                ProjValueExpr = src.ProjValueExpr,
                Layer = src.Layer,
                ChanceExpr = src.ChanceExpr,
                ActiveCond = src.ActiveCond,
                SnapshotVars = CloneSnapshotVars(src.SnapshotVars, unitMap, skillMap),
                SnapshotArgs = CloneIntArray(src.SnapshotArgs),
                OnSuccess = src.OnSuccess,
                OnFail = src.OnFail,
                OnExpired = src.OnExpired,
                OnTurnEnd = src.OnTurnEnd,
                Tags = src.Tags != null ? new List<string>(src.Tags) : null,
                IgnoreTags = src.IgnoreTags != null ? new List<string>(src.IgnoreTags) : null,
                IconId = src.IconId,
                IconParams = CloneIntArray(src.IconParams)
            };
            return ov;
        }

        private static Dictionary<string, object> CloneSnapshotVars(
            Dictionary<string, object> src,
            Dictionary<UnitState, UnitState> unitMap,
            Dictionary<SkillState, SkillState> skillMap)
        {
            if (src == null) return null;
            var dst = new Dictionary<string, object>(src.Count);
            foreach (var kv in src)
                dst[kv.Key] = RemapValue(kv.Value, unitMap, skillMap);
            return dst;
        }

        private static MarkEntry CloneMark(MarkEntry src)
        {
            return new MarkEntry
            {
                Key = src.Key,
                Scope = src.Scope,
                OwnerSide = src.OwnerSide,
                OwnerUnitInstanceId = src.OwnerUnitInstanceId,
                Stacks = src.Stacks,
                MaxStacks = src.MaxStacks,
                RemainingTurns = src.RemainingTurns,
                MaxTurns = src.MaxTurns,
                RemoveOnLeave = src.RemoveOnLeave,
                ClearOnDeath = src.ClearOnDeath
            };
        }

        private static ActionRecord CloneActionRecord(
            ActionRecord src,
            Dictionary<UnitState, UnitState> unitMap,
            Dictionary<SkillState, SkillState> skillMap)
        {
            return new ActionRecord
            {
                Turn = src.Turn,
                Kind = src.Kind,
                SourceSide = src.SourceSide,
                SourceUnit = RemapUnit(src.SourceUnit, unitMap),
                TargetSide = src.TargetSide,
                TargetUnit = RemapUnit(src.TargetUnit, unitMap),
                Skill = RemapSkill(src.Skill, skillMap),
                Tag = src.Tag,
                IntParam = src.IntParam,
                SwitchReason = src.SwitchReason,
                RuleSource = src.RuleSource,
                RuleTiming = src.RuleTiming,
                Outcome = src.Outcome,
                ActualDelta = src.ActualDelta,
                SettledAmount = src.SettledAmount,
                TypeMulPct = src.TypeMulPct,
                ResultObject = RemapValue(src.ResultObject, unitMap, skillMap),
                HitFlag = src.HitFlag,
                CritFlag = src.CritFlag
            };
        }

        private static AttackSession CloneAttackSession(
            AttackSession src,
            Dictionary<UnitState, UnitState> unitMap,
            Dictionary<SkillState, SkillState> skillMap)
        {
            return new AttackSession
            {
                Attacker = RemapUnit(src.Attacker, unitMap),
                Defender = RemapUnit(src.Defender, unitMap),
                Skill = RemapSkill(src.Skill, skillMap),
                TypeMulPct = src.TypeMulPct,
                AccuracyPct = src.AccuracyPct,
                CritRatePct = src.CritRatePct,
                SkillInvalidated = src.SkillInvalidated,
                IsHit = src.IsHit,
                IsCrit = src.IsCrit,
                ComputedDamage = src.ComputedDamage,
                IsBufferingDamage = src.IsBufferingDamage,
                PendingRedDamage = src.PendingRedDamage,
                PendingPinkDamage = src.PendingPinkDamage,
                PendingDotPinkDamage = src.PendingDotPinkDamage,
                PendingWhiteDamage = src.PendingWhiteDamage,
                PendingDotDrainWhite = src.PendingDotDrainWhite,
                ActualRedDamage = src.ActualRedDamage,
                ActualPinkDamage = src.ActualPinkDamage,
                TotalDealtDamage = src.TotalDealtDamage
            };
        }

        private static UnitState RemapUnit(UnitState src, Dictionary<UnitState, UnitState> unitMap)
        {
            if (src == null) return null;
            UnitState mapped;
            return unitMap.TryGetValue(src, out mapped) ? mapped : src;
        }

        private static SkillState RemapSkill(SkillState src, Dictionary<SkillState, SkillState> skillMap)
        {
            if (src == null) return null;
            SkillState mapped;
            return skillMap.TryGetValue(src, out mapped) ? mapped : src;
        }

        private static object RemapValue(
            object value,
            Dictionary<UnitState, UnitState> unitMap,
            Dictionary<SkillState, SkillState> skillMap)
        {
            if (value == null) return null;
            var u = value as UnitState;
            if (u != null) return RemapUnit(u, unitMap);
            var sk = value as SkillState;
            if (sk != null) return RemapSkill(sk, skillMap);
            var arr = value as int[];
            if (arr != null) return CloneIntArray(arr);
            return value;
        }

        private static int[] CloneIntArray(int[] src)
        {
            if (src == null) return null;
            var copy = new int[src.Length];
            Array.Copy(src, copy, src.Length);
            return copy;
        }

        private static int DeriveSeed(BattleState source)
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + source.Turn;
                h = h * 31 + source.FirstSide;
                h = h * 31 + source.NextOverlaySeq;
                h = h * 31 + source.NextShieldSeq;
                h = h * 31 + source.History.Count;
                var a0 = source.ActiveUnit(Side.Self);
                var a1 = source.ActiveUnit(Side.Opp);
                if (a0 != null) h = h * 31 + a0.CurrentHp;
                if (a1 != null) h = h * 31 + a1.CurrentHp;
                return h == 0 ? 20261208 : h;
            }
        }

        private sealed class ReferenceEqualityComparer<T> : IEqualityComparer<T> where T : class
        {
            public static readonly ReferenceEqualityComparer<T> Instance = new ReferenceEqualityComparer<T>();
            public bool Equals(T x, T y) { return ReferenceEquals(x, y); }
            public int GetHashCode(T obj) { return obj == null ? 0 : RuntimeHelpers.GetHashCode(obj); }
        }
    }
}
