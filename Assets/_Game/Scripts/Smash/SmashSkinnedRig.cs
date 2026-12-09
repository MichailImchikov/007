using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;

namespace FPS.Smash
{
    /// <summary>
    /// Drives any Blender-authored rigged FBX fighter (Ronin, Titan, Spark, Arcanus, Phantom,
    /// Valkyrie, Pyro, Frost, Vector, Chronos, Berserk) inside SmashRig using Unity's
    /// PlayableGraph + AnimationMixerPlayable for silky crossfading and frame-accurate attack sync.
    /// Automatically attaches weapon smear anchors onto Weapon_R per weapon geometry and exposes all SkinnedMeshRenderers.
    /// </summary>
    public class SmashSkinnedRig : MonoBehaviour
    {
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        readonly Dictionary<string, int> clipIndex = new Dictionary<string, int>();
        readonly List<AnimationClipPlayable> playables = new List<AnimationClipPlayable>();
        readonly List<float> clipLengths = new List<float>();
        readonly List<bool> clipLoops = new List<bool>();
        float[] weights;

        string clipPrefix = "Ronin";
        int activeIdx = -1;
        FighterState prevState = FighterState.Idle;
        MoveId prevMove = MoveId.None;
        float prevStateT;
        bool graphValid;

        public Transform WeaponRoot { get; private set; }
        public Transform WeaponTip { get; private set; }
        public Transform WeaponBase { get; private set; }
        public readonly List<Renderer> Renderers = new List<Renderer>();

        public static SmashSkinnedRig TryCreate(FighterArchetype arch, Transform modelRoot)
        {
            string resPath = $"Smash/Fighters/{arch.id}/{arch.id}";
            Object[] allAssets = Resources.LoadAll(resPath);
            if (allAssets == null || allAssets.Length == 0)
                return null;

            GameObject prefab = null;
            var clips = new List<AnimationClip>();
            for (int i = 0; i < allAssets.Length; i++)
            {
                if (allAssets[i] is GameObject go && prefab == null)
                    prefab = go;
                else if (allAssets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                    clips.Add(clip);
            }

            if (prefab == null || clips.Count == 0)
                return null;

            var inst = Instantiate(prefab, modelRoot, false);
            inst.name = $"SkinnedModel_{arch.id}";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            // Match SmashRig visual height (~1.85m * heightScale)
            inst.transform.localScale = Vector3.one * (arch.heightScale * 1.02f);

            var driver = inst.AddComponent<SmashSkinnedRig>();
            driver.Initialize(arch, inst, clips);
            return driver;
        }

        void Initialize(FighterArchetype arch, GameObject root, List<AnimationClip> clips)
        {
            clipPrefix = arch.id.ToString();

            // Configure renderers for reliable 2.5D fighting-game visibility & crisp shadows
            var rends = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                var r = rends[i];
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;
                if (r is SkinnedMeshRenderer smr)
                    smr.updateWhenOffscreen = true;
                Renderers.Add(r);
            }

            // Locate Weapon_R bone so live 3D smear ribbon sweeps straight off the real weapon!
            WeaponRoot = FindDeepChild(root.transform, "Weapon_R");
            if (WeaponRoot)
            {
                GetWeaponSmearOffsets(arch.weapon, out Vector3 baseOff, out Vector3 tipOff);

                var wb = new GameObject("WeaponBase").transform;
                wb.SetParent(WeaponRoot, false);
                wb.localPosition = baseOff;
                WeaponBase = wb;

                var wt = new GameObject("WeaponTip").transform;
                wt.SetParent(WeaponRoot, false);
                wt.localPosition = tipOff;
                WeaponTip = wt;
            }

            // Build PlayableGraph + Mixer over every AnimationClip inside the FBX
            var animator = root.GetComponent<Animator>();
            if (!animator) animator = root.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            graph = PlayableGraph.Create($"SmashRigGraph_{root.name}");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);

            mixer = AnimationMixerPlayable.Create(graph, clips.Count);
            var output = AnimationPlayableOutput.Create(graph, "Animation", animator);
            output.SetSourcePlayable(mixer);

            weights = new float[clips.Count];
            for (int i = 0; i < clips.Count; i++)
            {
                var c = clips[i];
                var cp = AnimationClipPlayable.Create(graph, c);
                cp.SetApplyFootIK(false);
                cp.SetApplyPlayableIK(false);
                graph.Connect(cp, 0, mixer, i);

                string key = c.name;
                int bar = key.LastIndexOf('|');
                if (bar >= 0 && bar + 1 < key.Length)
                    key = key.Substring(bar + 1);

                clipIndex[key] = i;
                // Also register suffix key (e.g. "_Idle") for prefix-independent fallback
                int us = key.IndexOf('_');
                if (us >= 0 && us + 1 < key.Length)
                {
                    string suffix = key.Substring(us + 1);
                    if (!clipIndex.ContainsKey(suffix))
                        clipIndex[suffix] = i;
                }

                playables.Add(cp);
                clipLengths.Add(Mathf.Max(0.05f, c.length));
                clipLoops.Add(c.isLooping || key.EndsWith("_Idle") || key.EndsWith("_Run") || key.EndsWith("_Fall"));
                weights[i] = 0f;
                mixer.SetInputWeight(i, 0f);
            }

            if (TryResolveClip("Idle", out int idleIdx) || clips.Count > 0)
            {
                activeIdx = TryResolveClip("Idle", out int id2) ? id2 : 0;
                weights[activeIdx] = 1f;
                mixer.SetInputWeight(activeIdx, 1f);
            }

            graph.Play();
            graphValid = true;
            graph.Evaluate(0f);
        }

        static void GetWeaponSmearOffsets(WeaponKind w, out Vector3 baseOff, out Vector3 tipOff)
        {
            switch (w)
            {
                case WeaponKind.JetHammer:
                    baseOff = new Vector3(0f, 0.72f, 0f);
                    tipOff  = new Vector3(0f, 1.24f, 0f);
                    break;
                case WeaponKind.ShockGauntlets:
                    baseOff = new Vector3(0f, -0.02f, 0f);
                    tipOff  = new Vector3(0f, 0.28f, 0f);
                    break;
                case WeaponKind.ArcaneStaff:
                    baseOff = new Vector3(0f, 0.85f, 0f);
                    tipOff  = new Vector3(0f, 1.32f, 0f);
                    break;
                case WeaponKind.Scythe:
                    baseOff = new Vector3(0f, 0.90f, 0f);
                    tipOff  = new Vector3(0f, 1.38f, 0.36f);
                    break;
                case WeaponKind.EnergySpear:
                    baseOff = new Vector3(0f, 0.95f, 0f);
                    tipOff  = new Vector3(0f, 1.66f, 0f);
                    break;
                case WeaponKind.FlameCannon:
                    baseOff = new Vector3(0f, 0.55f, 0f);
                    tipOff  = new Vector3(0f, 1.08f, 0f);
                    break;
                case WeaponKind.FrostHalberd:
                    baseOff = new Vector3(0f, 0.88f, 0f);
                    tipOff  = new Vector3(0f, 1.56f, 0f);
                    break;
                case WeaponKind.RailRifle:
                    baseOff = new Vector3(0f, 0.50f, 0f);
                    tipOff  = new Vector3(0f, 1.30f, 0f);
                    break;
                case WeaponKind.ChronoBlades:
                    baseOff = new Vector3(0f, 0.16f, 0f);
                    tipOff  = new Vector3(0f, 0.94f, 0f);
                    break;
                case WeaponKind.TwinAxes:
                    baseOff = new Vector3(0f, 0.34f, 0f);
                    tipOff  = new Vector3(0f, 0.84f, 0f);
                    break;
                default: // Katana
                    baseOff = new Vector3(0f, 0.16f, 0f);
                    tipOff  = new Vector3(0f, 1.12f, 0f);
                    break;
            }
        }

        bool TryResolveClip(string suffix, out int idx)
        {
            if (clipIndex.TryGetValue($"{clipPrefix}_{suffix}", out idx))
                return true;
            return clipIndex.TryGetValue(suffix, out idx);
        }

        public void Evaluate(FighterArchetype arch, FighterState state, in MoveSpec activeMove,
                             float stateT, float dt, Vector2 vel, bool hitstop)
        {
            if (!graphValid || playables.Count == 0) return;

            string targetSuffix = ResolveClipSuffix(state, activeMove);
            if (!TryResolveClip(targetSuffix, out int targetIdx))
                targetIdx = TryResolveClip("Idle", out int idIdx) ? idIdx : 0;

            bool stateRestarted = (state != prevState)
                                  || (state == FighterState.Attack && (activeMove.id != prevMove || stateT < prevStateT - 0.02f));
            bool switched = (targetIdx != activeIdx) || stateRestarted;

            if (switched)
            {
                activeIdx = targetIdx;
                if (!clipLoops[activeIdx])
                    playables[activeIdx].SetTime(0.0);
            }

            // Crossfade speed: ultra-crisp on attacks/parries/hitstun, smooth on locomotion
            float blendRate = (state == FighterState.Attack || state == FighterState.Hitstun || state == FighterState.Shield || state == FighterState.Dodge)
                ? 24f : 14f;
            float maxDelta = blendRate * Mathf.Max(0.001f, dt);

            float sumW = 0f;
            for (int i = 0; i < weights.Length; i++)
            {
                float want = (i == activeIdx) ? 1f : 0f;
                weights[i] = Mathf.MoveTowards(weights[i], want, maxDelta);
                sumW += weights[i];
            }
            if (sumW > 1e-4f)
            {
                for (int i = 0; i < weights.Length; i++)
                    mixer.SetInputWeight(i, weights[i] / sumW);
            }

            // Drive clip time accurately (frame-synced to Attack startup/active/recovery, speed-scaled for Run!)
            float len = clipLengths[activeIdx];
            if (state == FighterState.Attack && activeMove.TotalDuration > 0.05f)
            {
                float norm = Mathf.Clamp01(stateT / activeMove.TotalDuration);
                playables[activeIdx].SetTime(norm * len);
                playables[activeIdx].SetSpeed(0.0);
            }
            else if (state == FighterState.Shield)
            {
                float tHold = Mathf.Min(stateT * 1.4f, len * 0.45f) + Mathf.Sin(stateT * 5f) * 0.04f;
                playables[activeIdx].SetTime(Mathf.Clamp(tHold, 0f, len * 0.72f));
                playables[activeIdx].SetSpeed(0.0);
            }
            else if (state == FighterState.Run)
            {
                float speedNorm = Mathf.Clamp(Mathf.Abs(vel.x) / Mathf.Max(4f, arch.runSpeed), 0.55f, 1.45f);
                playables[activeIdx].SetSpeed(hitstop ? 0.0 : speedNorm * 1.15f);
            }
            else if (clipLoops[activeIdx])
            {
                playables[activeIdx].SetSpeed(hitstop ? 0.0 : 1.0);
            }
            else
            {
                double curT = playables[activeIdx].GetTime();
                if (!hitstop)
                {
                    float rate = state == FighterState.Dodge ? 1.85f : (state == FighterState.Hitstun ? 1.4f : 1.0f);
                    curT = System.Math.Min(len - 0.005, curT + dt * rate);
                    playables[activeIdx].SetTime(curT);
                }
                playables[activeIdx].SetSpeed(0.0);
            }

            graph.Evaluate(hitstop ? 0f : dt);

            prevState = state;
            prevMove = activeMove.id;
            prevStateT = stateT;
        }

        static string ResolveClipSuffix(FighterState state, in MoveSpec mv)
        {
            switch (state)
            {
                case FighterState.Run:
                    return "Run";
                case FighterState.JumpSquat:
                case FighterState.AirRise:
                    return "Jump";
                case FighterState.AirDoubleJump:
                    return "AerialSpin";
                case FighterState.AirFall:
                    return "Fall";
                case FighterState.Shield:
                case FighterState.CounterStance:
                    return "Parry";
                case FighterState.Dodge:
                case FighterState.AirDodge:
                    return "DodgeRoll";
                case FighterState.Hitstun:
                case FighterState.Launch:
                case FighterState.Knockdown:
                    return "Hitstun";
                case FighterState.Victory:
                    return "Victory";
                case FighterState.Attack:
                    switch (mv.id)
                    {
                        case MoveId.Jab1:
                        case MoveId.ForwardAir:
                        case MoveId.NeutralHeavy:
                        case MoveId.SpecNeutral:
                        case MoveId.DownLight:
                            return "Jab1";
                        case MoveId.Jab2:
                            return "Jab2";
                        case MoveId.Jab3:
                        case MoveId.SideLight:
                        case MoveId.SideHeavy:
                            return "Jab3";
                        case MoveId.UpLight:
                        case MoveId.UpAir:
                        case MoveId.UpHeavy:
                            return "UpSlash";
                        case MoveId.SpecSide:
                        case MoveId.Ultimate:
                            return "IaiDash";
                        case MoveId.SpecDown:
                            return "Parry";
                        case MoveId.NeutralAir:
                        case MoveId.DownHeavy:
                        case MoveId.SpecUp:
                        case MoveId.DownAir:
                            return "AerialSpin";
                        default:
                            return "Jab1";
                    }
                default:
                    return "Idle";
            }
        }

        static Transform FindDeepChild(Transform parent, string targetName)
        {
            if (parent.name == targetName) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var found = FindDeepChild(parent.GetChild(i), targetName);
                if (found) return found;
            }
            return null;
        }

        void OnDestroy()
        {
            if (graphValid && graph.IsValid())
            {
                graph.Destroy();
                graphValid = false;
            }
        }
    }
}
