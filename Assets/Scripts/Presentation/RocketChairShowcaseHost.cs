using System.Collections.Generic;
using UnityEngine;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>
    /// Live preview host for the 3D Rocket Chair ("Ghế Tên Lửa") + Zodiac characters.
    /// In Play Mode, press Space to trigger the full Ignite -> Launch -> Fireworks -> Gone sequence!
    /// </summary>
    [ExecuteAlways]
    public sealed class RocketChairShowcaseHost : MonoBehaviour
    {
        private ZodiacCharacter3DBuilder _charBuilder;
        private readonly List<RocketChair3D> _chairs = new List<RocketChair3D>();
        private readonly List<Material> _stageMaterials = new List<Material>();
        private RocketLaunchCinematic _cinematic;
        private Transform _root;

        private void OnEnable()
        {
            RebuildDefaultLineup();
        }

        private void OnDisable()
        {
            Clear();
        }

        private void Update()
        {
            if (!UnityEngine.Application.isPlaying) return;
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.spaceKey.wasPressedThisFrame)
            {
                PlayCinematicDemo(2);
            }
        }

        public RocketChair3D GetChair(int index) => index >= 0 && index < _chairs.Count ? _chairs[index] : null;
        public RocketChair3D[] GetAllChairs() => _chairs.ToArray();

        public void PlayCinematicDemo(int victimIndex = 2)
        {
            if (_chairs.Count < 4) return;
            EnsureCinematic();
            RocketChair3D victim = _chairs[victimIndex];
            RocketChair3D watcher = _chairs[(victimIndex + 3) % _chairs.Count];
            _cinematic.Play(victim, victim.transform.position, watcher, _chairs.ToArray());
        }

        public RocketLaunchCinematic EnsureCinematic()
        {
            if (_cinematic == null)
            {
                _cinematic = GetComponent<RocketLaunchCinematic>();
                if (_cinematic == null) _cinematic = gameObject.AddComponent<RocketLaunchCinematic>();
            }
            _cinematic.Initialize(Camera.main);
            return _cinematic;
        }

        public void RebuildDefaultLineup()
        {
            Clear();
            _charBuilder = new ZodiacCharacter3DBuilder();
            _root = new GameObject("RocketShowcase_Generated").transform;
            _root.SetParent(transform, false);
            _root.gameObject.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            // Cozy circular wooden/slate table arena floor
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            floor.name = "ArenaFloor";
            floor.transform.SetParent(_root, false);
            floor.transform.localPosition = new Vector3(0f, -0.10f, 0f);
            floor.transform.localScale = new Vector3(18f, 0.10f, 18f);
            floor.GetComponent<Renderer>().sharedMaterial = MakeMat(lit, new Color(0.09f, 0.11f, 0.16f), 0.22f);
            StripCollider(floor);

            // Round felt center table for context
            GameObject table = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            table.name = "RoundTable";
            table.transform.SetParent(_root, false);
            table.transform.localPosition = new Vector3(0f, 0.35f, 1.85f);
            table.transform.localScale = new Vector3(3.4f, 0.08f, 2.2f);
            table.GetComponent<Renderer>().sharedMaterial = MakeMat(lit, new Color(0.06f, 0.28f, 0.20f), 0.12f);
            StripCollider(table);

            // 4 Rocket Chairs arranged left-to-right showing all stages at once:
            // [0] Mão (Safe), [1] Dần (Burning 2), [2] Thìn (Burning 1), [3] Hợi (Pre-Launch t=0.65s)
            int[] zodiacIds = { 3, 2, 4, 11 };
            float[] xs = { 3.8f, 1.25f, -1.25f, -3.8f };
            float[] yaws = { -22f, -8f, 8f, 22f };

            for (int i = 0; i < 4; i++)
            {
                GameObject chairGo = new GameObject($"RocketChair_{i}");
                chairGo.transform.SetParent(_root, false);
                chairGo.transform.localPosition = new Vector3(xs[i], 0f, -0.6f);
                chairGo.transform.localRotation = Quaternion.Euler(0f, yaws[i], 0f);
                RocketChair3D chair = chairGo.AddComponent<RocketChair3D>();
                chair.Build(zodiacIds[i], RocketChairState.Safe, _charBuilder);
                _chairs.Add(chair);
            }

            SetStagePose();
        }

        public void SetStagePose()
        {
            if (_chairs.Count < 4) return;
            _chairs[0].SetState(RocketChairState.Safe);
            _chairs[1].SetState(RocketChairState.BurningFuse2);
            _chairs[2].SetState(RocketChairState.BurningFuse1);
            _chairs[3].SetSequenceProgress(0.68f); // right before liftoff!
        }

        public void SetAllSafe()
        {
            foreach (RocketChair3D c in _chairs) c.SetState(RocketChairState.Safe);
        }

        public void SetMidLaunchPose(int index = 2, float t = 1.38f)
        {
            SetAllSafe();
            if (index >= 0 && index < _chairs.Count) _chairs[index].SetSequenceProgress(t);
        }

        public void SetFireworksPose(int index = 2, float t = 2.15f)
        {
            SetAllSafe();
            if (index >= 0 && index < _chairs.Count) _chairs[index].SetSequenceProgress(t);
        }

        public void FaceAllBadgesToward(Camera cam)
        {
            foreach (RocketChair3D c in _chairs) c.FaceBadgeToward(cam);
        }

        public void Clear()
        {
            _chairs.Clear();
            if (_root != null)
            {
                if (UnityEngine.Application.isPlaying) Destroy(_root.gameObject);
                else DestroyImmediate(_root.gameObject);
                _root = null;
            }
            if (_charBuilder != null)
            {
                _charBuilder.Dispose();
                _charBuilder = null;
            }
            foreach (Material m in _stageMaterials)
            {
                if (m == null) continue;
                if (UnityEngine.Application.isPlaying) Destroy(m);
                else DestroyImmediate(m);
            }
            _stageMaterials.Clear();
        }

        private Material MakeMat(Shader shader, Color color, float smoothness)
        {
            Material m = new Material(shader) { color = color };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            _stageMaterials.Add(m);
            return m;
        }

        private static void StripCollider(GameObject go)
        {
            Collider c = go.GetComponent<Collider>();
            if (c == null) return;
            if (UnityEngine.Application.isPlaying) Destroy(c);
            else DestroyImmediate(c);
        }
    }
}
