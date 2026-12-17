using System.Collections.Generic;
using System.Text;
using Seer.Battle.Next.Domain;
using Seer.Battle.Next.Ledger;

namespace Seer.Battle.Next.Events
{
    /// <summary>
    /// 公理四：因果上下文栈与规则局部作用域（彻底消灭散落的手动重入锁）。
    /// V1.1.0 Stage 4：补充 ParentContext / ParentAction / TriggerSource / CurrentPhase 因果诊断链。
    /// </summary>
    public sealed class ExecContext
    {
        public int Depth;
        public readonly HashSet<string> ActiveRuleIds;
        public readonly Dictionary<string, object> Locals;

        public readonly ExecContext ParentContext;
        public string ParentAction;
        public string TriggerSource;
        public string CurrentPhase;

        public int SelfSide;
        public UnitState SelfUnit;
        public UnitState OppUnit;
        public SkillState CurrentSkill;
        public ActionRecord LastRecord;
        public int[] CurrentArgs;
        public ActionRequest CurrentRequest;
        public string CurrentSourcePrefix;
        public int MountSlotCounter;

        public ExecContext(
            int selfSide,
            UnitState selfUnit,
            UnitState oppUnit,
            string currentPhase = null,
            string triggerSource = null)
        {
            Depth = 0;
            ActiveRuleIds = new HashSet<string>();
            Locals = new Dictionary<string, object>();
            ParentContext = null;
            ParentAction = null;
            TriggerSource = triggerSource;
            CurrentPhase = currentPhase;
            SelfSide = selfSide;
            SelfUnit = selfUnit;
            OppUnit = oppUnit;
        }

        private ExecContext(
            int depth,
            HashSet<string> activeRuleIds,
            ExecContext parentContext,
            string parentAction,
            string triggerSource,
            string currentPhase,
            int selfSide,
            UnitState selfUnit,
            UnitState oppUnit,
            SkillState currentSkill,
            ActionRecord lastRecord,
            Dictionary<string, object> snapshotVars,
            int[] currentArgs,
            ActionRequest currentRequest)
        {
            Depth = depth;
            ActiveRuleIds = activeRuleIds;
            ParentContext = parentContext;
            ParentAction = parentAction;
            TriggerSource = triggerSource;
            CurrentPhase = currentPhase;
            Locals = new Dictionary<string, object>();
            if (snapshotVars != null)
            {
                foreach (var kv in snapshotVars)
                {
                    Locals[kv.Key] = kv.Value;
                }
            }
            SelfSide = selfSide;
            SelfUnit = selfUnit;
            OppUnit = oppUnit;
            CurrentSkill = currentSkill;
            LastRecord = lastRecord;
            CurrentArgs = currentArgs;
            CurrentRequest = currentRequest;
        }

        public ExecContext ChildScope(
            int selfSide,
            UnitState selfUnit,
            UnitState oppUnit,
            SkillState currentSkill,
            ActionRecord lastRecord,
            Dictionary<string, object> snapshotVars,
            int[] currentArgs = null,
            ActionRequest currentRequest = null,
            string parentAction = null,
            string triggerSource = null,
            string currentPhase = null)
        {
            string resolvedParentAction = parentAction;
            if (string.IsNullOrEmpty(resolvedParentAction))
            {
                if (lastRecord != null) resolvedParentAction = lastRecord.Kind.ToString();
                else if (CurrentRequest != null) resolvedParentAction = CurrentRequest.Kind.ToString();
            }

            string resolvedTriggerSource = triggerSource;
            if (string.IsNullOrEmpty(resolvedTriggerSource))
            {
                if (lastRecord != null && !string.IsNullOrEmpty(lastRecord.Tag))
                    resolvedTriggerSource = lastRecord.Tag;
                else if (!string.IsNullOrEmpty(CurrentSourcePrefix))
                    resolvedTriggerSource = CurrentSourcePrefix;
                else if (lastRecord != null)
                    resolvedTriggerSource = lastRecord.RuleSource.ToString();
            }

            return new ExecContext(
                Depth + 1,
                ActiveRuleIds,
                this,
                resolvedParentAction,
                resolvedTriggerSource,
                currentPhase ?? CurrentPhase,
                selfSide,
                selfUnit,
                oppUnit,
                currentSkill,
                lastRecord,
                snapshotVars,
                currentArgs ?? CurrentArgs,
                currentRequest ?? CurrentRequest);
        }

        public string FormatCausalChain(int maxSteps = 16)
        {
            if (maxSteps <= 0) return string.Empty;
            var frames = new List<string>();
            ExecContext cur = this;
            int count = 0;
            while (cur != null && count < maxSteps)
            {
                string phase = string.IsNullOrEmpty(cur.CurrentPhase) ? "-" : cur.CurrentPhase;
                string act = string.IsNullOrEmpty(cur.ParentAction)
                    ? (cur.CurrentRequest != null ? cur.CurrentRequest.Kind.ToString() : "-")
                    : cur.ParentAction;
                string src = string.IsNullOrEmpty(cur.TriggerSource)
                    ? (string.IsNullOrEmpty(cur.CurrentSourcePrefix) ? "-" : cur.CurrentSourcePrefix)
                    : cur.TriggerSource;
                frames.Add(string.Format("d{0}({1}/{2}/{3})", cur.Depth, phase, act, src));
                cur = cur.ParentContext;
                count++;
            }
            frames.Reverse();
            var sb = new StringBuilder();
            for (int i = 0; i < frames.Count; i++)
            {
                if (i > 0) sb.Append(" -> ");
                sb.Append(frames[i]);
            }
            return sb.ToString();
        }
    }
}
