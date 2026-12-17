using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Seer.Opponents
{
    public enum TacticalRole
    {
        Balanced = 0,
        Sweeper = 1,
        Interceptor = 2,
        Pivot = 3,
        Sacrificial = 4
    }

    /// <summary>
    /// Per-pet strategic weighting injected at battle start (default 1.0; extensible by future LLM strategist).
    /// </summary>
    public sealed class UnitStrategicWeight
    {
        public int PetId;
        public TacticalRole Role;
        public double WeightMultiplier = 1.0;
    }


    /// <summary>
    /// Directed matchup bias injected by a strategic advisor (e.g. an opening/midgame LLM strategist).
    /// Positive Bonus encourages keeping/sending MyPetId against OppPetId; negative discourages it.
    /// </summary>
    public sealed class MatchupPreference
    {
        public int MyPetId;
        public int OppPetId;
        public double Bonus;
    }

    /// <summary>
    /// Pure-C# strategic guidance DTO consumed by search or LLM-assisted opponent controllers.
    /// Decouples tactical search from any specific LLM/HTTP/prompt implementation.
    /// </summary>
    public sealed class BattleStrategyPlan
    {
        /// <summary>Optional monotonic version tag for midgame plan refreshes.</summary>
        public int PlanVersion;

        /// <summary>-1.0 (defensive) .. 0.0 (balanced) .. +1.0 (aggressive push/closeout).</summary>
        public double AggressionBias;

        /// <summary>-1.0 (reluctant to switch) .. 0.0 (normal) .. +1.0 (eager pivot/reposition).</summary>
        public double SwitchTolerance;

        /// <summary>-1.0 (proactive sustain/heal) .. 0.0 (dynamic default) .. +1.0 (very conservative potion usage).</summary>
        public double PotionConservatism;

        /// <summary>Optional per-pet role and value multiplier overrides keyed by PetId.</summary>
        public readonly Dictionary<int, UnitStrategicWeight> UnitWeights = new Dictionary<int, UnitStrategicWeight>();

        /// <summary>Optional active matchup preferences between specific PetIds.</summary>
        public readonly List<MatchupPreference> MatchupPreferences = new List<MatchupPreference>();

        /// <summary>Optional human-readable summary for logging/debugging.</summary>
        public string Rationale;

        public void SetUnitWeight(int petId, double multiplier, TacticalRole role = TacticalRole.Balanced)
        {
            if (petId <= 0) return;
            double clamped = multiplier < 0.35 ? 0.35 : (multiplier > 2.0 ? 2.0 : multiplier);
            UnitWeights[petId] = new UnitStrategicWeight
            {
                PetId = petId,
                Role = role,
                WeightMultiplier = clamped
            };
        }

        public void AddMatchupPreference(int myPetId, int oppPetId, double bonus)
        {
            if (myPetId <= 0 || oppPetId <= 0) return;
            double clamped = bonus < -25.0 ? -25.0 : (bonus > 25.0 ? 25.0 : bonus);
            MatchupPreferences.Add(new MatchupPreference
            {
                MyPetId = myPetId,
                OppPetId = oppPetId,
                Bonus = clamped
            });
        }

        public double GetMatchupBonus(int myPetId, int oppPetId)
        {
            double total = 0.0;
            for (int i = 0; i < MatchupPreferences.Count; i++)
            {
                MatchupPreference pref = MatchupPreferences[i];
                if (pref != null && pref.MyPetId == myPetId && pref.OppPetId == oppPetId)
                    total += pref.Bonus;
            }
            return total;
        }

        public BattleStrategyPlan Clone()
        {
            var copy = new BattleStrategyPlan
            {
                PlanVersion = PlanVersion,
                AggressionBias = AggressionBias,
                SwitchTolerance = SwitchTolerance,
                PotionConservatism = PotionConservatism,
                Rationale = Rationale
            };
            foreach (KeyValuePair<int, UnitStrategicWeight> kv in UnitWeights)
            {
                if (kv.Value == null) continue;
                copy.UnitWeights[kv.Key] = new UnitStrategicWeight
                {
                    PetId = kv.Value.PetId,
                    Role = kv.Value.Role,
                    WeightMultiplier = kv.Value.WeightMultiplier
                };
            }
            for (int i = 0; i < MatchupPreferences.Count; i++)
            {
                MatchupPreference p = MatchupPreferences[i];
                if (p == null) continue;
                copy.MatchupPreferences.Add(new MatchupPreference
                {
                    MyPetId = p.MyPetId,
                    OppPetId = p.OppPetId,
                    Bonus = p.Bonus
                });
            }
            return copy;
        }
    }

    /// <summary>
    /// Low-frequency strategic advisor contract for future LLM integration.
    /// Pure local search mode uses NullBattleStrategyAdvisor (zero overhead).
    /// </summary>
    public interface IBattleStrategyAdvisor
    {
        /// <summary>Called once during InitializeAsync with the initial battle observation.</summary>
        Task<BattleStrategyPlan> BuildOpeningPlanAsync(BattleObservation initialObservation, CancellationToken cancellationToken);

        /// <summary>
        /// Optionally called on rare midgame triggers (e.g. prolonged stagnation) to adapt the active plan.
        /// Implementations may return currentPlan unchanged or null.
        /// </summary>
        Task<BattleStrategyPlan> RefineMidgamePlanAsync(
            BattleObservation observation,
            BattleStrategyPlan currentPlan,
            int stagnantTurns,
            CancellationToken cancellationToken);
    }

    /// <summary>
    /// Zero-overhead default advisor for pure local search mode.
    /// </summary>
    public sealed class NullBattleStrategyAdvisor : IBattleStrategyAdvisor
    {
        public static readonly NullBattleStrategyAdvisor Instance = new NullBattleStrategyAdvisor();

        private static readonly Task<BattleStrategyPlan> NullPlanTask = Task.FromResult<BattleStrategyPlan>(null);

        private NullBattleStrategyAdvisor()
        {
        }

        public Task<BattleStrategyPlan> BuildOpeningPlanAsync(BattleObservation initialObservation, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return NullPlanTask;
        }

        public Task<BattleStrategyPlan> RefineMidgamePlanAsync(
            BattleObservation observation,
            BattleStrategyPlan currentPlan,
            int stagnantTurns,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return NullPlanTask;
        }
    }
}
