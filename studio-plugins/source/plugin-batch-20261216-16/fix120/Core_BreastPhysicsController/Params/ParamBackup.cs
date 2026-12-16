namespace BreastPhysicsController
{
    internal class ParamBackup
    {
        public ParamBustOrg bust = new ParamBustOrg();
        public bool backupedBust { get; private set; }
        public ParamHipOrg hip = new ParamHipOrg();
        public bool backupedHip { get; private set; }
        private ParamBustOrg bustRight;
        private ParamHipOrg hipRight;

        private static bool CanCapture(DynamicBone_Ver02 target)
        {
            if (target == null || target.Patterns == null || target.Patterns.Count == 0 ||
                target.PtnNo < 0 || target.PtnNo >= target.Patterns.Count) return false;
            var particles = CharaParamControl.GetCharacterParticles(target);
            return particles != null && particles.Count > 0 && target.Patterns[target.PtnNo].ParticlePtns.Count == particles.Count;
        }

        private bool CanRestoreBust(ChaControl control)
        {
            return backupedBust && bustRight != null && bust.CanCopyTo(control.getDynamicBoneBust(ChaInfo.DynamicBoneKind.BreastL)) &&
                bustRight.CanCopyTo(control.getDynamicBoneBust(ChaInfo.DynamicBoneKind.BreastR));
        }

        private bool CanRestoreHip(ChaControl control)
        {
            return backupedHip && hipRight != null && hip.CanCopyTo(control.getDynamicBoneBust(ChaInfo.DynamicBoneKind.HipL)) &&
                hipRight.CanCopyTo(control.getDynamicBoneBust(ChaInfo.DynamicBoneKind.HipR));
        }

        public void BackupAll(ChaControl control)
        {
            BackupBustPair(control);
            BackupHipPair(control);
        }

        public bool BackupBustPair(ChaControl control)
        {
            if (backupedBust) return CanRestoreBust(control);
            var leftTarget = control.getDynamicBoneBust(ChaInfo.DynamicBoneKind.BreastL);
            var rightTarget = control.getDynamicBoneBust(ChaInfo.DynamicBoneKind.BreastR);
            if (!CanCapture(leftTarget) || !CanCapture(rightTarget)) return false;
            bust.CopyParamFrom(leftTarget);
            var right = new ParamBustOrg();
            right.CopyParamFrom(rightTarget);
            bustRight = right;
            backupedBust = true;
            return true;
        }

        public bool BackupHipPair(ChaControl control)
        {
            if (backupedHip) return CanRestoreHip(control);
            var leftTarget = control.getDynamicBoneBust(ChaInfo.DynamicBoneKind.HipL);
            var rightTarget = control.getDynamicBoneBust(ChaInfo.DynamicBoneKind.HipR);
            if (!CanCapture(leftTarget) || !CanCapture(rightTarget)) return false;
            hip.CopyParamFrom(leftTarget);
            var right = new ParamHipOrg();
            right.CopyParamFrom(rightTarget);
            hipRight = right;
            backupedHip = true;
            return true;
        }

        public void RestoreAll(ChaControl control)
        {
            // Native reset copies template values to live particles. Restore coefficients after it.
            if (CanRestoreBust(control)) control.ReSetupDynamicBoneBust();
            RestoreBust(control);
            RestoreHip(control);
        }

        public bool RestoreBust(ChaControl control)
        {
            if (!CanRestoreBust(control)) return false;
            bool left = CharaParamControl.ApplyParamBust(bust, control.getDynamicBoneBust(ChaInfo.DynamicBoneKind.BreastL));
            bool right = CharaParamControl.ApplyParamBust(bustRight, control.getDynamicBoneBust(ChaInfo.DynamicBoneKind.BreastR));
            if (!left || !right) return false;
            backupedBust = false;
            bust.Clear();
            bustRight?.Clear();
            bustRight = null;
            return true;
        }

        public bool RestoreHip(ChaControl control)
        {
            if (!CanRestoreHip(control)) return false;
            bool left = CharaParamControl.ApplyParamHip(hip, control.getDynamicBoneBust(ChaInfo.DynamicBoneKind.HipL));
            bool right = CharaParamControl.ApplyParamHip(hipRight, control.getDynamicBoneBust(ChaInfo.DynamicBoneKind.HipR));
            if (!left || !right) return false;
            backupedHip = false;
            hip.Clear();
            hipRight?.Clear();
            hipRight = null;
            return true;
        }
    }
}
