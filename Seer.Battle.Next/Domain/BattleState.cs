using System.Collections.Generic;
using Seer.Battle.Next.Buffs;
using Seer.Battle.Next.Core;
using Seer.Battle.Next.Rules;

namespace Seer.Battle.Next.Domain
{
    public sealed class SkillEffectBinding
    {
        public int EffectId;
        public int[] Args;
    }

    public sealed class SkillState
    {
        public int Id;
        public int CurrentPp;
        public int MaxPp;
        public int Power;
        public int Priority;
        public int ElementId;
        public int BaseAccuracyPct = 100;
        public SkillCategory Category;
        public bool IsFifth;
        public bool IsGuaranteedHit;
        public PriorityLayer SkillLayer = PriorityLayer.L1_Normal;
        public readonly List<SkillEffectBinding> Effects = new List<SkillEffectBinding>();
    }

    public sealed class StatusEntry
    {
        public int StatusId;
        public int RemainingTurns;
    }

    public sealed class ShieldEntry
    {
        public string SourceKey;
        public int Current;
        public int MountSeq;
    }

    /// <summary>
    /// 专属印记 / 专属资源状态槽（与 Overlay 同构支持 Unit / Side / Field 三级作用域；
    /// 层数 Stacks 与回合数 RemainingTurns 显式分离，默认免消回合）。
    /// </summary>
    public sealed class MarkEntry
    {
        public string Key;
        public OverlayScope Scope;
        public int OwnerSide;
        public int OwnerUnitInstanceId;
        public int Stacks;
        public int MaxStacks;
        public int RemainingTurns; // -1 = 永久; >0 = 客观时间轨道回合末 -1
        public int MaxTurns;
        public int RemainingCharges = -1; // -1 = 不限次; >0 = 按需递减，归零移除并卸载衍生叠加层
        public int MaxCharges;            // 0 = 不限上限
        public bool RemoveOnLeave;
        public bool ClearOnDeath;
    }

    public sealed class UnitState
    {
        public int InstanceId;
        public int CatchTime;
        public int PetId;
        public int Level = 100;
        public int Gender;
        public int Dv;
        public int Side;
        public int SoulId;
        public int SoulIconId;
        public int[] SoulArgs;

        public int CurrentHp;
        public int MaxHp;
        public readonly List<ShieldEntry> ShieldSlots = new List<ShieldEntry>();   // 普通护盾分槽（同源刷新、异源叠加、时间线扣减）
        public readonly List<ShieldEntry> BarrierSlots = new List<ShieldEntry>();  // 恒定护盾/护罩分槽（同源刷新、异源叠加、时间线扣减）

        public int Shield
        {
            get { return SumShieldSlots(ShieldSlots); }
            set { SetDirectShieldSlot(ShieldSlots, value); }
        }

        public int Barrier
        {
            get { return SumShieldSlots(BarrierSlots); }
            set { SetDirectShieldSlot(BarrierSlots, value); }
        }

        private static int SumShieldSlots(List<ShieldEntry> slots)
        {
            int sum = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].Current > 0) sum += slots[i].Current;
            }
            return sum;
        }

        private static void SetDirectShieldSlot(List<ShieldEntry> slots, int value)
        {
            slots.Clear();
            if (value > 0)
            {
                slots.Add(new ShieldEntry { SourceKey = "direct", Current = value, MountSeq = 0 });
            }
        }

        // 0=Atk, 1=Def, 2=SpAtk, 3=SpDef, 4=Speed, 5=MaxHp, 6=Hit
        public readonly int[] BaseStats = new int[7];
        public readonly int[] Stages = new int[7];

        public int BaseElementId;
        public readonly List<StatusEntry> Statuses = new List<StatusEntry>();
        public readonly List<SkillState> Skills = new List<SkillState>();

        public ResistanceProfile Resistance = new ResistanceProfile();

        public bool IsCompanion;            // true = 伴灵/侧级单位（不计胜负、不触发对手 OnKill）
        public string CompanionKey;         // 实体标识键（随 UnitState 流转，如 "p3788_xin"）
        public int OwnerUnitInstanceId;     // >0 绑定主宠（随主宠下场休眠）；<=0 为侧级伴灵（跨宠常驻在场）
    }

    public struct ResistanceSlot
    {
        public int StatusId;
        public int Percent;
    }

    public sealed class ResistanceProfile
    {
        public bool Enabled;
        public int CritResistPct;
        public int FixedDamageResistPct;
        public int PercentDamageResistPct;
        public readonly ResistanceSlot[] ControlResists = new ResistanceSlot[3];
        public readonly ResistanceSlot[] WeakenResists = new ResistanceSlot[3];

        public ResistanceProfile()
        {
            for (int i = 0; i < 3; i++)
            {
                ControlResists[i].StatusId = -1;
                WeakenResists[i].StatusId = -1;
            }
        }

        public int GetStatusResistPct(int statusId)
        {
            if (!Enabled || statusId < 0) return 0;
            int best = 0;
            for (int i = 0; i < ControlResists.Length; i++)
            {
                if (ControlResists[i].StatusId == statusId && ControlResists[i].Percent > best)
                    best = ControlResists[i].Percent;
            }
            for (int i = 0; i < WeakenResists.Length; i++)
            {
                if (WeakenResists[i].StatusId == statusId && WeakenResists[i].Percent > best)
                    best = WeakenResists[i].Percent;
            }
            return best > 100 ? 100 : best;
        }

        public ResistanceProfile Clone()
        {
            var copy = new ResistanceProfile
            {
                Enabled = Enabled,
                CritResistPct = CritResistPct,
                FixedDamageResistPct = FixedDamageResistPct,
                PercentDamageResistPct = PercentDamageResistPct
            };
            for (int i = 0; i < 3; i++)
            {
                copy.ControlResists[i] = ControlResists[i];
                copy.WeakenResists[i] = WeakenResists[i];
            }
            return copy;
        }
    }

    public sealed class BattleItemSlot
    {
        public int ItemId;
        public BattleItemKind Kind;
        public int Amount;
        public int Count;
    }

    public sealed class BattleItemCommand
    {
        public int ItemId;
        public int TargetSkillId;
    }

    public sealed class TeamState
    {
        public int Side;
        public int ActiveIndex;
        public int TitleId;
        public int[] ClothIds;
        public readonly List<UnitState> Units = new List<UnitState>();
        public readonly List<UnitState> Companions = new List<UnitState>();
        public readonly List<BattleItemSlot> Items = new List<BattleItemSlot>();

        public BattleItemSlot FindItem(int itemId)
        {
            if (itemId <= 0) return null;
            for (int i = 0; i < Items.Count; i++)
            {
                if (Items[i] != null && Items[i].ItemId == itemId)
                    return Items[i];
            }
            return null;
        }

        public UnitState ActiveUnit
        {
            get
            {
                if (ActiveIndex < 0 || ActiveIndex >= Units.Count) return null;
                return Units[ActiveIndex];
            }
        }
    }

    public sealed class ExtraActionEntry
    {
        public UnitState Actor;
        public SkillState Skill;
        public bool AtActionPhaseEnd;
    }

    /// <summary>Step 6 缓冲的技能/魂印白字真伤条目（与异常 DoT 白字彻底拆轨，保留来源、穿透层与标签）。</summary>
    public sealed class BufferedWhiteDamageEntry
    {
        public int SourceSide;
        public UnitState SourceUnit;
        public SkillState Skill;
        public PriorityLayer ActionLayer;
        public int Amount;
        public string Tag;
    }

    public sealed class AttackSession
    {
        public const int DefaultCritRateBps = 625; // 精确 1/16 = 6.25%（万分比）

        public UnitState Attacker;
        public UnitState Defender;
        public SkillState Skill;
        public int TypeMulPct = 100;
        public int AccuracyPct = 100;
        public int CritRateBps = DefaultCritRateBps;
        public int CritRatePct
        {
            get { return CritRateBps / 100; }
            set { CritRateBps = value * 100; }
        }
        public bool SkillInvalidated;
        public bool AttackImmuned;
        public bool HitEffectsSuppressed;
        public bool IsHit;
        public bool IsCrit;
        public int ComputedDamage;

        public bool IsBufferingDamage;
        public int PendingRedDamage;
        public int PendingElementDamage;
        public int PendingPinkDamage;
        public int PendingPercentDamage;
        public int PendingDotPinkDamage;
        public int PendingWhiteDamage; // 仅存放对方异常 DoT 白字（无来源 L1_Normal）
        public int PendingDotDrainWhite;
        public readonly List<BufferedWhiteDamageEntry> PendingSkillWhiteDamages = new List<BufferedWhiteDamageEntry>();

        // Step 7 结算后的独立通道实扣统计（绝不把对方 DoT 混进攻方造成伤害）
        public int ActualRedDamage;
        public int ActualElementDamage;
        public int ActualPinkDamage;
        public int ActualWhiteDamage;
        public int TotalDealtDamage;
    }

    public sealed class ActionRecord
    {
        public int Turn;
        public ActionKind Kind;
        public int SourceSide;
        public UnitState SourceUnit;
        public int TargetSide;
        public UnitState TargetUnit;
        public SkillState Skill;
        public string Tag;
        public int IntParam;
        public HealSource HealSource;
        public SwitchReason SwitchReason;
        public RuleSource RuleSource;
        public RuleTiming RuleTiming;

        public bool Success { get { return Outcome == ActionOutcome.Succeeded; } }
        public ActionOutcome Outcome;
        public int ActualDelta;
        public int SettledAmount;  // ChangeHp: 过盾后扣血前结算值; ChangePp: 变更后PP; UseSkill: 投影先制
        public int TypeMulPct;     // UseSkill: 最终克制百分比
        public object ResultObject;
        public bool HitFlag;
        public bool CritFlag;
        public bool SkillInvalidated;
        public bool AttackImmuned;
        public bool HitEffectsSuppressed;
        public bool MutualDeathProtected; // 先致死保护触发标记（不篡改 SettledAmount 原值）
    }

    public sealed class BattleState
    {
        public int Turn;
        public int FirstSide;
        public bool NoOrderThisTurn;

        // 绑定提交指令的精灵和原技能槽，PP 随该技能的实际消耗变化。
        private readonly UnitState[] selectedActors = new UnitState[Side.Count];
        private readonly SkillState[] selectedSkills = new SkillState[Side.Count];

        internal void SetSelectedSkill(int side, SkillState skill)
        {
            selectedActors[side] = skill == null ? null : ActiveUnit(side);
            selectedSkills[side] = skill;
        }

        public SkillState SelectedSkill(UnitState unit)
        {
            if (unit == null || unit.Side < 0 || unit.Side >= Side.Count) return null;
            return selectedActors[unit.Side] == unit ? selectedSkills[unit.Side] : null;
        }

        public bool BattleEnded;
        public int OnDeathUnitInstanceId; // KB-03: OnDeath 结算期间正在阵亡的在场单位 InstanceId（仅允许显式在场自救复活）

        public readonly TeamState[] Teams = new TeamState[Side.Count];
        public readonly bool[] ActionCancelledThisTurn = new bool[Side.Count];
        public readonly bool[] SideDotSettledThisTurn = new bool[Side.Count];
        public readonly int?[] ResolvedSkillPriorityThisTurn = new int?[Side.Count];

        public readonly List<UnitState> PendingEnterUnits = new List<UnitState>();
        public readonly List<ExtraActionEntry> ExtraActions = new List<ExtraActionEntry>();

        public readonly List<Overlay> Overlays = new List<Overlay>();
        public readonly List<MarkEntry> Marks = new List<MarkEntry>();
        public readonly List<ActionRecord> History = new List<ActionRecord>();
        public readonly List<string> CausalDiagnostics = new List<string>();
        public AttackSession Session;

        public void RecordCausalDiagnostic(string kind, string detail)
        {
            if (CausalDiagnostics.Count >= 64) return;
            CausalDiagnostics.Add(string.Format("[{0}] {1}", kind ?? "Diag", detail ?? string.Empty));
        }

        public BattlePolicy Policy = BattlePolicy.CreateDefault();
        public IRng Rng = new XorShiftRng(20261208);
        public IV3TypeChart TypeChart;
        public RuleBook Rules = new RuleBook();

        public int ForceCritMode = -1; // -1=随机, 0=强制不暴击, 1=强制暴击
        public int NextOverlaySeq;
        public int NextShieldSeq;
        public int NextCompanionInstanceId = 1000000;

        public BattleState()
        {
            Teams[Side.Self] = new TeamState { Side = Side.Self };
            Teams[Side.Opp] = new TeamState { Side = Side.Opp };
        }

        public UnitState ActiveUnit(int side)
        {
            if (side < 0 || side >= Side.Count) return null;
            return Teams[side].ActiveUnit;
        }

        public bool HasAliveUnit(int side)
        {
            if (side < 0 || side >= Side.Count) return false;
            var units = Teams[side].Units;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].CurrentHp > 0) return true;
            }
            return false;
        }

        public bool IsUnitOnField(UnitState u)
        {
            if (u == null || u.CurrentHp <= 0 || u.Side < 0 || u.Side >= Side.Count) return false;
            UnitState active = ActiveUnit(u.Side);
            if (!u.IsCompanion) return u == active;
            if (!Teams[u.Side].Companions.Contains(u)) return false;
            return u.OwnerUnitInstanceId <= 0 || (active != null && u.OwnerUnitInstanceId == active.InstanceId);
        }

        public void GetFieldUnits(int side, List<UnitState> buffer)
        {
            buffer.Clear();
            if (side < 0 || side >= Side.Count) return;
            UnitState active = ActiveUnit(side);
            if (active != null && active.CurrentHp > 0) buffer.Add(active);

            var comps = Teams[side].Companions;
            for (int i = 0; i < comps.Count; i++)
            {
                UnitState c = comps[i];
                if (c.CurrentHp <= 0) continue;
                if (c.OwnerUnitInstanceId <= 0 || (active != null && c.OwnerUnitInstanceId == active.InstanceId))
                    buffer.Add(c);
            }
        }

        public UnitState FindBoundCompanion(UnitState owner)
        {
            if (owner == null || owner.Side < 0 || owner.Side >= Side.Count) return null;
            var comps = Teams[owner.Side].Companions;
            for (int i = comps.Count - 1; i >= 0; i--)
            {
                if (comps[i].OwnerUnitInstanceId == owner.InstanceId) return comps[i];
            }
            return null;
        }
    }
}
