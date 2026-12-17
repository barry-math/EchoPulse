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
    public static class DamageMath
    {
        public static int Compute(
            BattleState state,
            UnitState atk,
            UnitState def,
            SkillState skill,
            int resolvedSkillElementId,
            int typeMulPct,
            bool isCrit,
            ExecContext ctx,
            List<Overlay> powerMatchedOut = null)
        {
            int power = skill != null ? RuleEngine.ProjectSkillInt(state, skill, ProjField.SkillPower, skill.Power, ctx, powerMatchedOut) : 0;
            if (power <= 0 || typeMulPct <= 0) return 0;

            bool isPhys = skill.Category == SkillCategory.Physical;
            StatKind atkStatKind = isPhys ? StatKind.Atk : StatKind.SpAtk;
            StatKind defStatKind = isPhys ? StatKind.Def : StatKind.SpDef;

            int atkVal = RuleEngine.ToInt(RuleEngine.ReadProp(state, atk, "stat", (int)atkStatKind, ctx));
            int defVal = RuleEngine.ToInt(RuleEngine.ReadProp(state, def, "stat", (int)defStatKind, ctx));
            int atkStage = RuleEngine.ToInt(RuleEngine.ReadProp(state, atk, "stage", (int)atkStatKind, ctx));
            int defStage = RuleEngine.ToInt(RuleEngine.ReadProp(state, def, "stage", (int)defStatKind, ctx));

            if (isCrit)
            {
                if (atkStage < 0) atkStage = 0;
                if (defStage > 0) defStage = 0;
            }

            double effAtk = atkVal * StageMul(atkStage);
            double effDef = Math.Max(1.0, defVal * StageMul(defStage));
            double raw = ((42.0 * power * (effAtk / effDef)) / 50.0) + 2.0;

            int skElem = resolvedSkillElementId;
            int atkElem = RuleEngine.ToInt(RuleEngine.ReadProp(state, atk, "elementId", 0, ctx));
            // 本系 1.5 倍：单/双属性完全一致，或双属性精灵使用其包含的任一单属性技能均享 1.5 倍
            if (skElem > 0 && StatusRules.HasBaseElement(state, atkElem, skElem)) raw *= 1.5;

            raw *= (typeMulPct / 100.0);
            if (isCrit) raw *= 1.5;
            raw *= StatusRules.GetDefenderStatusDamageMul(def);

            int randPct = state.Rng != null ? (217 + state.Rng.NextInt(39)) : 236;
            raw *= (randPct / 255.0);

            int finalDmg = (int)Math.Floor(raw);
            return finalDmg < 0 ? 0 : finalDmg;
        }

        /// <summary>
        /// 命中能力等级倍率：正等级 +1~+6 采用 (2+级)/2（+6 为 4 倍）；负等级 -1~-6 采用固定衰减表。
        /// 使用 switch 避免 HybridCLR FieldRVA 常量数组。
        /// </summary>
        public static double GetHitStageMultiplier(int stage)
        {
            if (stage > 6) stage = 6;
            if (stage < -6) stage = -6;
            if (stage >= 0) return (2.0 + stage) / 2.0;
            switch (stage)
            {
                case -1: return 0.85;
                case -2: return 0.70;
                case -3: return 0.55;
                case -4: return 0.45;
                case -5: return 0.35;
                default: return 0.25;
            }
        }

        private static double StageMul(int stage)
        {
            if (stage > 6) stage = 6;
            if (stage < -6) stage = -6;
            return stage >= 0 ? (2.0 + stage) / 2.0 : 2.0 / (2.0 - stage);
        }
    }
}
