using System.Collections.Generic;
using UnityEngine;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>
    /// Displays all 12 3D Vietnamese Zodiac characters (12 Con Giáp) in a studio 4x3 lineup.
    /// Works in both Edit Mode and Play Mode so opening ZodiacShowcase3D.unity shows them immediately.
    /// </summary>
    [ExecuteAlways]
    public sealed class ZodiacShowcaseHost : MonoBehaviour
    {
        public bool AutoBuild = true;
        private ZodiacCharacter3DBuilder _builder;
        private readonly List<Material> _stageMaterials = new List<Material>();
        private Transform _generatedRoot;

        private void OnEnable()
        {
            if (AutoBuild) Rebuild();
        }

        private void OnDisable()
        {
            Clear();
        }

        public void Rebuild()
        {
            Clear();
            _builder = new ZodiacCharacter3DBuilder();
            _generatedRoot = new GameObject("ZodiacLineup_Generated").transform;
            _generatedRoot.SetParent(transform, false);
            _generatedRoot.gameObject.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) lit = Shader.Find("Standard");

            // Studio backdrop floor (large circular stage feel, no wall blocking rear camera!)
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            floor.name = "StudioFloor";
            floor.transform.SetParent(_generatedRoot, false);
            floor.transform.localPosition = new Vector3(0f, -0.32f, -2.5f);
            floor.transform.localScale = new Vector3(24f, 0.14f, 18f);
            floor.GetComponent<Renderer>().sharedMaterial = MakeMat(lit, new Color(0.10f, 0.11f, 0.16f), 0.20f);
            StripCollider(floor);

            // 4 columns x 3 stepped rows facing +Z (toward the camera), reading left-to-right!
            const float colSpacing = 2.45f;
            const float rowStepZ = -2.55f;
            const float rowStepY = 1.25f;
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            for (int id = 0; id < ZodiacCharacterCatalog.Count; id++)
            {
                int row = id / 4; // 0 front, 2 back
                int col = id % 4;
                // Camera sits at +Z looking toward -Z, so +X is screen-left
                float x = (1.5f - col) * colSpacing;
                float z = row * rowStepZ;
                float baseTopY = row * rowStepY;

                Transform slot = new GameObject($"Slot_{id:00}").transform;
                slot.SetParent(_generatedRoot, false);
                slot.localPosition = new Vector3(x, 0f, z);

                // Stepped cylindrical pedestal
                float pedHeight = baseTopY + 0.18f;
                GameObject ped = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ped.name = "Pedestal";
                ped.transform.SetParent(slot, false);
                ped.transform.localPosition = new Vector3(0f, pedHeight * 0.5f - 0.18f, 0f);
                ped.transform.localScale = new Vector3(1.52f, pedHeight * 0.5f, 1.52f);
                ped.GetComponent<Renderer>().sharedMaterial = MakeMat(lit, new Color(0.18f, 0.19f, 0.25f), 0.35f);
                StripCollider(ped);

                // Accent rim ring on top of pedestal
                GameObject rim = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                rim.name = "PedestalRim";
                rim.transform.SetParent(slot, false);
                rim.transform.localPosition = new Vector3(0f, baseTopY - 0.01f, 0f);
                rim.transform.localScale = new Vector3(1.58f, 0.025f, 1.58f);
                rim.GetComponent<Renderer>().sharedMaterial = MakeMat(lit, ZodiacCharacterCatalog.PedestalAccent(id), 0.55f);
                StripCollider(rim);

                // Character seated on top of pedestal, gently angled inward for crisp 3/4 silhouette read
                GameObject character = _builder.BuildCharacter(id, slot);
                character.transform.localPosition = new Vector3(0f, baseTopY + 0.02f, 0f);
                character.transform.localRotation = Quaternion.Euler(0f, 14f - col * 9f, 0f);

                // Clean label perched neatly on the front edge of the pedestal
                GameObject labelGo = new GameObject("Label");
                labelGo.transform.SetParent(slot, false);
                labelGo.transform.localPosition = new Vector3(0f, baseTopY - 0.14f, 0.84f);
                labelGo.transform.localRotation = Quaternion.Euler(14f, 180f, 0f);
                TextMesh tm = labelGo.AddComponent<TextMesh>();
                tm.font = font;
                tm.text = ZodiacCharacterCatalog.AnimalLabel(id);
                tm.fontSize = 44;
                tm.characterSize = 0.042f;
                tm.anchor = TextAnchor.MiddleCenter;
                tm.alignment = TextAlignment.Center;
                tm.fontStyle = FontStyle.Bold;
                tm.color = new Color(1f, 0.94f, 0.78f);
            }
        }

        public void Clear()
        {
            if (_generatedRoot != null)
            {
                if (UnityEngine.Application.isPlaying) Destroy(_generatedRoot.gameObject);
                else DestroyImmediate(_generatedRoot.gameObject);
                _generatedRoot = null;
            }
            if (_builder != null)
            {
                _builder.Dispose();
                _builder = null;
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
