using System.Collections.Generic;

namespace Seer.Battle.Next.Rules
{
    /// <summary>
    /// 运行期规则索引（按技能/效果 ID、魂印 ID 索引已加载的极简 IR 规则列表，以及官方效果参数个数表）。
    /// </summary>
    public sealed class RuleBook
    {
        public readonly Dictionary<int, List<IrRule>> SkillRules = new Dictionary<int, List<IrRule>>();
        public readonly Dictionary<int, List<IrRule>> EffectRules = new Dictionary<int, List<IrRule>>();
        public readonly Dictionary<int, List<IrRule>> SoulIconRules = new Dictionary<int, List<IrRule>>();
        public readonly Dictionary<int, List<IrRule>> SoulRules = new Dictionary<int, List<IrRule>>();
        public readonly Dictionary<string, MarkDef> MarkDefs = new Dictionary<string, MarkDef>();
        public readonly Dictionary<int, int> EffectArgsNum = new Dictionary<int, int>();

        public void RegisterSkillRule(int skillId, IrRule rule)
        {
            if (rule == null) return;
            List<IrRule> list;
            if (!SkillRules.TryGetValue(skillId, out list))
            {
                list = new List<IrRule>();
                SkillRules[skillId] = list;
            }
            list.Add(rule);
        }

        public void RegisterSoulRule(int soulId, IrRule rule)
        {
            if (rule == null) return;
            List<IrRule> list;
            if (!SoulRules.TryGetValue(soulId, out list))
            {
                list = new List<IrRule>();
                SoulRules[soulId] = list;
            }
            list.Add(rule);
        }

        public List<IrRule> GetSkillRules(int skillId)
        {
            List<IrRule> list;
            return SkillRules.TryGetValue(skillId, out list) ? list : null;
        }

        public void RegisterEffectRule(int effectId, IrRule rule)
        {
            if (rule == null) return;
            List<IrRule> list;
            if (!EffectRules.TryGetValue(effectId, out list))
            {
                list = new List<IrRule>();
                EffectRules[effectId] = list;
            }
            list.Add(rule);
        }

        public List<IrRule> GetEffectRules(int effectId)
        {
            List<IrRule> list;
            return EffectRules.TryGetValue(effectId, out list) ? list : null;
        }

        public void RegisterSoulIconRule(int iconId, IrRule rule)
        {
            if (rule == null) return;
            List<IrRule> list;
            if (!SoulIconRules.TryGetValue(iconId, out list))
            {
                list = new List<IrRule>();
                SoulIconRules[iconId] = list;
            }
            list.Add(rule);
        }

        public List<IrRule> GetSoulIconRules(int iconId)
        {
            List<IrRule> list;
            return SoulIconRules.TryGetValue(iconId, out list) ? list : null;
        }

        public List<IrRule> GetSoulRules(int soulId)
        {
            List<IrRule> list;
            return SoulRules.TryGetValue(soulId, out list) ? list : null;
        }

        public void RegisterMarkDef(MarkDef def)
        {
            if (def == null || string.IsNullOrEmpty(def.Key)) return;
            MarkDefs[def.Key] = def;
        }

        public MarkDef GetMarkDef(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            MarkDef def;
            return MarkDefs.TryGetValue(key, out def) ? def : null;
        }

        public int GetEffectArgsNum(int effectId)
        {
            int n;
            return EffectArgsNum.TryGetValue(effectId, out n) ? n : 0;
        }
    }
}
