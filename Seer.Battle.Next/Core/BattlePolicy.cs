using System.Collections.Generic;

namespace Seer.Battle.Next.Core
{
    public enum ProjectionOrderPolicy
    {
        BaseMulAddOverrideClamp = 0,
        BaseAddMulOverrideClamp = 1,
        MountOrderSequential = 2
    }

    public enum TieBreakPolicy
    {
        AllTied = 0,
        RandomOne = 1
    }

    public enum SameLayerOrderPolicy
    {
        FirstMoverThenMountSeq = 0,
        MountSeqOnly = 1
    }

    /// <summary>
    /// 同一方、同一时机内魂印规则与技能规则的默认先后顺序。
    /// 支持全局默认 + 按具体时机（RuleTiming 整型值）单独覆写。
    /// </summary>
    public enum RuleDispatchOrder
    {
        SoulThenSkill = 0,
        SkillThenSoul = 1
    }

    /// <summary>
    /// V1.1.0 Stage 4：规则与因果重入策略。
    /// </summary>
    public enum ReentryPolicy
    {
        Default = 0,
        StrictRuleNoReentry = 1
    }

    public sealed class BattlePolicy
    {
        public ProjectionOrderPolicy ProjectionOrder = ProjectionOrderPolicy.BaseMulAddOverrideClamp;
        public TieBreakPolicy GroupModeTieBreak = TieBreakPolicy.AllTied;
        public SameLayerOrderPolicy SameLayerOrder = SameLayerOrderPolicy.FirstMoverThenMountSeq;
        public RuleDispatchOrder DefaultRuleOrder = RuleDispatchOrder.SoulThenSkill;
        public readonly Dictionary<int, RuleDispatchOrder> TimingRuleOrderOverrides = new Dictionary<int, RuleDispatchOrder>();
        public int MaxCausalDepth = 16;
        public ReentryPolicy Reentry = ReentryPolicy.Default;
        public int MaxExtraActionsPerTurn = 16;
        public int MaxTurnEndRescanPasses = 4;

        public bool IsSoulFirstAtTiming(int timingInt)
        {
            RuleDispatchOrder ord;
            if (TimingRuleOrderOverrides != null && TimingRuleOrderOverrides.TryGetValue(timingInt, out ord))
                return ord == RuleDispatchOrder.SoulThenSkill;
            return DefaultRuleOrder == RuleDispatchOrder.SoulThenSkill;
        }

        public static BattlePolicy CreateDefault()
        {
            return new BattlePolicy();
        }
    }

    public interface IRng
    {
        int NextInt(int maxExclusive);
        bool RollPercent(int chancePct);
    }

    public sealed class XorShiftRng : IRng
    {
        private uint _state;

        public XorShiftRng(int seed)
        {
            _state = seed == 0 ? 20261208u : unchecked((uint)seed);
        }

        public int NextInt(int maxExclusive)
        {
            if (maxExclusive <= 1) return 0;
            uint x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return (int)(x % (uint)maxExclusive);
        }

        public bool RollPercent(int chancePct)
        {
            if (chancePct <= 0) return false;
            if (chancePct >= 100) return true;
            return NextInt(100) < chancePct;
        }
    }

    public interface IV3TypeChart
    {
        int GetMultiplierPct(int atkElementId, int defElementId);
        int[] GetBaseElements(int elementId);
    }
}
