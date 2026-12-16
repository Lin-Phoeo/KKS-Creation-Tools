using System.Linq;
using UnityEngine;

namespace BreastPhysicsController
{
    public class ParamBustOrg
    {
        //parameters
        public Vector3 gravity;
        public ParamBone[] parameters { get; private set; }
        public ParamBone[] particles { get; private set; }
        private Vector3 patternGravity;
        private ParamBone[] liveParticles;
        private int runtimePattern;
        private DynamicBone_Ver02 originalTarget;
        private DynamicBone_Ver02.BoneParameter[] originalParameters;
        private DynamicBone_Ver02.ParticlePtn[] originalTemplates;
        private DynamicBone_Ver02.Particle[] originalParticles;

        public ParamBustOrg()
        {
            gravity = new Vector3();
        }

        public override string ToString()
        {
            string value = "";
            value += "ParamBustOrg.ToString()\r\n";
            value += "Parameters:\r\n";
            value += $"gravity:{gravity.ToString()}\r\n";

            for (int i = 0; i < parameters.Count(); i++)
            {
                value += parameters[i].ToString();
            }
            value += "Particles:\r\n";
            for (int i = 0; i < particles.Count(); i++)
            {
                value += particles[i].ToString();
            }
            return value;
        }

        public void Clear()
        {
            gravity.Set(0, 0, 0);
            parameters = null;
            particles = null;
            liveParticles = null;
            originalTarget = null;
            originalParameters = null;
            originalTemplates = null;
            originalParticles = null;
        }

        public void CopyParamFrom(DynamicBone_Ver02 target)
        {
            originalTarget = target;
            originalParameters = target.Patterns[0].Params.ToArray();
            originalTemplates = target.Patterns[0].ParticlePtns.ToArray();
            originalParticles = CharaParamControl.GetCharacterParticles(target).ToArray();
            gravity.Set(target.Gravity.x, target.Gravity.y, target.Gravity.z);
            patternGravity = target.Patterns[0].Gravity;
            runtimePattern = target.PtnNo;
            parameters = new ParamBone[target.Patterns[0].Params.Count()];
            for (int i = 0; i < parameters.Count(); i++)
            {
                ParamBone param = new ParamBone("");
                param.IsRotationCalc = target.Patterns[0].Params[i].IsRotationCalc;
                param.Damping = target.Patterns[0].Params[i].Damping;
                param.Elasticity = target.Patterns[0].Params[i].Elasticity;
                param.Stiffness = target.Patterns[0].Params[i].Stiffness;
                param.Inert = target.Patterns[0].Params[i].Inert;
                parameters[i] = param;
            }

            particles = new ParamBone[target.Patterns[0].ParticlePtns.Count()];
            for (int i = 0; i < particles.Count(); i++)
            {
                particles[i] = new ParamBone("");
                particles[i].IsRotationCalc = target.Patterns[0].ParticlePtns[i].IsRotationCalc;
                particles[i].Damping = target.Patterns[0].ParticlePtns[i].Damping;
                particles[i].Elasticity = target.Patterns[0].ParticlePtns[i].Elasticity;
                particles[i].Stiffness = target.Patterns[0].ParticlePtns[i].Stiffness;
                particles[i].Inert = target.Patterns[0].ParticlePtns[i].Inert;
            }
            var sourceParticles = CharaParamControl.GetCharacterParticles(target);
            liveParticles = new ParamBone[sourceParticles.Count];
            for (int i = 0; i < sourceParticles.Count; i++)
            {
                liveParticles[i] = new ParamBone("");
                liveParticles[i].CopyParameterFrom(sourceParticles[i]);
            }
        }

        public bool CanCopyTo(DynamicBone_Ver02 target)
        {
            if (target == null || !ReferenceEquals(target, originalTarget) || target.Patterns.Count == 0) return false;
            var targetParticles = CharaParamControl.GetCharacterParticles(target);
            if (parameters == null || particles == null || liveParticles == null || targetParticles == null) return false;
            if (parameters.Length != target.Patterns[0].Params.Count ||
                particles.Length != target.Patterns[0].ParticlePtns.Count ||
                liveParticles.Length != targetParticles.Count) return false;
            if (runtimePattern < 0 || runtimePattern >= target.Patterns.Count ||
                target.Patterns[runtimePattern].ParticlePtns.Count != targetParticles.Count) return false;
            return originalParameters.SequenceEqual(target.Patterns[0].Params) &&
                originalTemplates.SequenceEqual(target.Patterns[0].ParticlePtns) && originalParticles.SequenceEqual(targetParticles);
        }

        public bool CopyParamTo(DynamicBone_Ver02 target)
        {
            if (!CanCopyTo(target)) return false;
            var targetParticles = CharaParamControl.GetCharacterParticles(target);

            target.Patterns[0].Gravity = patternGravity;
            for (int i = 0; i < parameters.Length; i++)
                parameters[i].CopyParameterTo(target.Patterns[0].Params[i]);
            for (int i = 0; i < particles.Length; i++)
            {
                var source = particles[i];
                var destination = target.Patterns[0].ParticlePtns[i];
                destination.IsRotationCalc = source.IsRotationCalc;
                destination.Damping = source.Damping;
                destination.Elasticity = source.Elasticity;
                destination.Stiffness = source.Stiffness;
                destination.Inert = source.Inert;
            }
            if (!target.setPtn(runtimePattern, true)) return false;
            target.Gravity = gravity;
            for (int i = 0; i < liveParticles.Length; i++)
            {
                var source = liveParticles[i];
                var destination = targetParticles[i];
                destination.IsRotationCalc = source.IsRotationCalc;
                destination.Damping = source.Damping;
                destination.Elasticity = source.Elasticity;
                destination.Stiffness = source.Stiffness;
                destination.Inert = source.Inert;
            }
            return true;
        }
    }
}
