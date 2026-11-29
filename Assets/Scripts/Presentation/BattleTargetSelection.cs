using System.Collections.Generic;
using FE.Core;

namespace FE.Presentation
{
    public sealed class BattleTargetSelection
    {
        private readonly List<BattleUnit> targets = new();

        public IReadOnlyList<BattleUnit> Targets => targets;
        public BattleUnit ActiveTarget { get; private set; }
        public BattleUnit HoveredTarget { get; private set; }
        public int ActiveIndex { get; private set; } = -1;
        public bool HasTargets => targets.Count > 0;

        public bool Begin(
            IReadOnlyList<BattleUnit> targets,
            BattleUnit preferredTarget)
        {
            this.targets.Clear();
            ActiveTarget = null;
            HoveredTarget = null;
            ActiveIndex = -1;

            if (targets == null)
            {
                return false;
            }

            foreach (BattleUnit target in targets)
            {
                if (target == null ||
                    target.IsDead ||
                    this.targets.Contains(target))
                {
                    continue;
                }

                this.targets.Add(target);
            }

            if (this.targets.Count == 0)
            {
                return false;
            }

            if (preferredTarget != null &&
                this.targets.Contains(preferredTarget))
            {
                ActiveIndex = this.targets.IndexOf(preferredTarget);
            }
            else
            {
                ActiveIndex = 0;
            }

            ActiveTarget = this.targets[ActiveIndex];
            return true;
        }

        public bool TryHover(BattleUnit target)
        {
            int index = targets.IndexOf(target);
            if (index < 0)
            {
                HoveredTarget = null;
                return false;
            }

            HoveredTarget = target;
            ActiveTarget = target;
            ActiveIndex = index;
            return true;
        }

        public void ClearHover()
        {
            HoveredTarget = null;
        }

        public void Clear()
        {
            targets.Clear();
            ActiveTarget = null;
            HoveredTarget = null;
            ActiveIndex = -1;
        }

        public void SelectPrevious()
        {
            SelectOffset(-1);
        }

        public void SelectNext()
        {
            SelectOffset(1);
        }

        private void SelectOffset(int offset)
        {
            if (targets.Count == 0)
            {
                return;
            }

            ActiveIndex =
                (ActiveIndex + offset + targets.Count) %
                targets.Count;
            ActiveTarget = targets[ActiveIndex];
            HoveredTarget = null;
        }
    }
}
