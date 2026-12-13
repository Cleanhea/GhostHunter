using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GhostHunter.Gameplay.Casino
{
    /// <summary>
    /// 룰렛 휠·경마 트랙 같은 런타임 절차 소품을 플랫 셰이딩 로우폴리로 짓는 작은 메시 빌더.
    /// 면마다 정점을 따로 두어 카지노 홀의 다른 소품과 같은 각진 음영이 나오고, 서브메시 번호로 재질 슬롯을 나눈다.
    /// 앞면 판정은 유니티 규칙(위에서 본 시계 방향 = 앞면)을 따른다.
    /// </summary>
    internal sealed class CasinoMeshKit
    {
        private readonly List<Vector3> _verts = new(1024);
        private readonly List<Vector3> _normals = new(1024);
        private readonly List<Vector2> _uvs = new(1024);
        private readonly List<List<int>> _tris = new();

        public CasinoMeshKit(int subMeshCount = 1)
        {
            for (int i = 0; i < Mathf.Max(1, subMeshCount); i++)
                _tris.Add(new List<int>(1024));
        }

        public int VertexCount => _verts.Count;

        /// <summary>네 점(a→b→c→d, 바깥에서 볼 때 시계 방향)으로 평면 사각형 하나.</summary>
        public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            n = n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.up;
            int i = _verts.Count;
            _verts.Add(a); _verts.Add(b); _verts.Add(c); _verts.Add(d);
            _normals.Add(n); _normals.Add(n); _normals.Add(n); _normals.Add(n);
            _uvs.Add(uvA); _uvs.Add(uvB); _uvs.Add(uvC); _uvs.Add(uvD);
            List<int> t = _tris[sub];
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
            t.Add(i); t.Add(i + 2); t.Add(i + 3);
        }

        public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            => Quad(sub, a, b, c, d, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f));

        public void Triangle(int sub, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            n = n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.up;
            int i = _verts.Count;
            _verts.Add(a); _verts.Add(b); _verts.Add(c);
            _normals.Add(n); _normals.Add(n); _normals.Add(n);
            _uvs.Add(Vector2.zero); _uvs.Add(Vector2.up); _uvs.Add(Vector2.one);
            List<int> t = _tris[sub];
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }

        /// <summary>중심·크기·회전으로 상자 6면.</summary>
        public void Box(int sub, Vector3 center, Vector3 size, Quaternion rotation)
        {
            Vector3 h = size * 0.5f;
            Vector3 P(float x, float y, float z) => center + rotation * new Vector3(x * h.x, y * h.y, z * h.z);
            Vector3 p000 = P(-1, -1, -1), p100 = P(1, -1, -1), p010 = P(-1, 1, -1), p110 = P(1, 1, -1);
            Vector3 p001 = P(-1, -1, 1), p101 = P(1, -1, 1), p011 = P(-1, 1, 1), p111 = P(1, 1, 1);
            Quad(sub, p010, p011, p111, p110); // 윗면
            Quad(sub, p000, p100, p101, p001); // 아랫면
            Quad(sub, p001, p101, p111, p011); // +z
            Quad(sub, p100, p000, p010, p110); // -z
            Quad(sub, p101, p100, p110, p111); // +x
            Quad(sub, p000, p001, p011, p010); // -x
        }

        public void Box(int sub, Vector3 center, Vector3 size) => Box(sub, center, size, Quaternion.identity);

        /// <summary>
        /// 축(로컬 +z) 방향으로 뒤 단면(backSize)에서 앞 단면(frontSize)으로 좁아지는 사다리꼴 상자.
        /// 말 몸통·목·머리·다리처럼 굵기가 변하는 부위에 쓴다. 단면 크기는 (x = 폭, y = 높이).
        /// </summary>
        public void TaperedBox(int sub, Vector3 center, Quaternion rotation, float length, Vector2 backSize, Vector2 frontSize,
            float frontYOffset = 0f)
        {
            float hl = length * 0.5f;
            Vector3 P(float sx, float sy, float z, Vector2 s, float yOff)
                => center + rotation * new Vector3(sx * s.x * 0.5f, sy * s.y * 0.5f + yOff, z);
            Vector3 b00 = P(-1, -1, -hl, backSize, 0f), b10 = P(1, -1, -hl, backSize, 0f);
            Vector3 b01 = P(-1, 1, -hl, backSize, 0f), b11 = P(1, 1, -hl, backSize, 0f);
            Vector3 f00 = P(-1, -1, hl, frontSize, frontYOffset), f10 = P(1, -1, hl, frontSize, frontYOffset);
            Vector3 f01 = P(-1, 1, hl, frontSize, frontYOffset), f11 = P(1, 1, hl, frontSize, frontYOffset);
            Quad(sub, b01, f01, f11, b11); // 위
            Quad(sub, b00, b10, f10, f00); // 아래
            Quad(sub, f00, f10, f11, f01); // 앞(+z)
            Quad(sub, b10, b00, b01, b11); // 뒤(-z)
            Quad(sub, b10, b11, f11, f10); // +x
            Quad(sub, b00, f00, f01, b01); // -x
        }

        /// <summary>
        /// y축 둘레 원환(수평 띠). 안쪽 반지름·높이에서 바깥 반지름·높이로 이어지는 원뿔대 윗면이며,
        /// uv.x 는 <paramref name="uStart"/>→<paramref name="uEnd"/>(각도 0→2π), uv.y 는 안쪽 vIn → 바깥 vOut.
        /// </summary>
        public void Annulus(int sub, Vector3 center, float rIn, float rOut, float yIn, float yOut, int segments,
            float vIn = 0f, float vOut = 1f, float uStart = 0f, float uEnd = 1f, bool faceUp = true)
        {
            for (int s = 0; s < segments; s++)
            {
                float a0 = (float)s / segments * Mathf.PI * 2f;
                float a1 = (float)(s + 1) / segments * Mathf.PI * 2f;
                float u0 = Mathf.Lerp(uStart, uEnd, (float)s / segments);
                float u1 = Mathf.Lerp(uStart, uEnd, (float)(s + 1) / segments);
                Vector3 i0 = center + new Vector3(Mathf.Cos(a0) * rIn, yIn, Mathf.Sin(a0) * rIn);
                Vector3 i1 = center + new Vector3(Mathf.Cos(a1) * rIn, yIn, Mathf.Sin(a1) * rIn);
                Vector3 o0 = center + new Vector3(Mathf.Cos(a0) * rOut, yOut, Mathf.Sin(a0) * rOut);
                Vector3 o1 = center + new Vector3(Mathf.Cos(a1) * rOut, yOut, Mathf.Sin(a1) * rOut);
                // 각도가 커질수록 위에서 볼 때 반시계 → 시계 방향 앞면은 (i0, i1, o1, o0).
                if (faceUp)
                    Quad(sub, i0, i1, o1, o0, new Vector2(u0, vIn), new Vector2(u1, vIn), new Vector2(u1, vOut), new Vector2(u0, vOut));
                else
                    Quad(sub, o0, o1, i1, i0, new Vector2(u0, vOut), new Vector2(u1, vOut), new Vector2(u1, vIn), new Vector2(u0, vIn));
            }
        }

        /// <summary>y축 둘레 원통 벽(바깥을 향하는 면, inward = true 면 안쪽을 향함).</summary>
        public void CylinderWall(int sub, Vector3 center, float radius, float y0, float y1, int segments, bool inward = false)
        {
            for (int s = 0; s < segments; s++)
            {
                float a0 = (float)s / segments * Mathf.PI * 2f;
                float a1 = (float)(s + 1) / segments * Mathf.PI * 2f;
                Vector3 b0 = center + new Vector3(Mathf.Cos(a0) * radius, y0, Mathf.Sin(a0) * radius);
                Vector3 b1 = center + new Vector3(Mathf.Cos(a1) * radius, y0, Mathf.Sin(a1) * radius);
                Vector3 t0 = center + new Vector3(Mathf.Cos(a0) * radius, y1, Mathf.Sin(a0) * radius);
                Vector3 t1 = center + new Vector3(Mathf.Cos(a1) * radius, y1, Mathf.Sin(a1) * radius);
                if (inward)
                    Quad(sub, b0, b1, t1, t0);
                else
                    Quad(sub, b1, b0, t0, t1);
            }
        }

        /// <summary>y축 원뿔대(아래 반지름 r0·높이 y0 → 위 r1·y1) 옆면 + 선택적 윗뚜껑.</summary>
        public void Frustum(int sub, Vector3 center, float r0, float y0, float r1, float y1, int segments, bool capTop)
        {
            for (int s = 0; s < segments; s++)
            {
                float a0 = (float)s / segments * Mathf.PI * 2f;
                float a1 = (float)(s + 1) / segments * Mathf.PI * 2f;
                Vector3 b0 = center + new Vector3(Mathf.Cos(a0) * r0, y0, Mathf.Sin(a0) * r0);
                Vector3 b1 = center + new Vector3(Mathf.Cos(a1) * r0, y0, Mathf.Sin(a1) * r0);
                Vector3 t0 = center + new Vector3(Mathf.Cos(a0) * r1, y1, Mathf.Sin(a0) * r1);
                Vector3 t1 = center + new Vector3(Mathf.Cos(a1) * r1, y1, Mathf.Sin(a1) * r1);
                Quad(sub, b1, b0, t0, t1);
                if (capTop && r1 > 1e-5f)
                    Triangle(sub, center + new Vector3(0f, y1, 0f), t1, t0);
            }
        }

        /// <summary>두 점을 잇는 가는 각기둥(난간·막대·팔).</summary>
        public void Strut(int sub, Vector3 from, Vector3 to, float thickness)
        {
            Vector3 d = to - from;
            float len = d.magnitude;
            if (len < 1e-5f)
                return;
            Quaternion rot = Quaternion.LookRotation(d / len, Mathf.Abs(Vector3.Dot(d / len, Vector3.up)) > 0.98f ? Vector3.forward : Vector3.up);
            Box(sub, (from + to) * 0.5f, new Vector3(thickness, thickness, len), rot);
        }

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name };
            if (_verts.Count > 65000)
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(_verts);
            mesh.SetNormals(_normals);
            mesh.SetUVs(0, _uvs);
            mesh.subMeshCount = _tris.Count;
            for (int i = 0; i < _tris.Count; i++)
                mesh.SetTriangles(_tris[i], i, calculateBounds: false);
            mesh.RecalculateBounds();
            // 노멀맵이 없어도 탄젠트를 채워 둔다 — 탄젠트 0 정점은 일부 셰이더 경로에서 정규화 NaN 을 만들 수 있다.
            mesh.RecalculateTangents();
            return mesh;
        }

        /// <summary>메시 + 재질로 자식 렌더러 오브젝트를 만든다(충돌체 없음).</summary>
        public static GameObject Spawn(string name, Transform parent, Mesh mesh, params Material[] materials)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = materials;
            return go;
        }

        public static Material Lit(string name, Color color, float smoothness = 0.35f, float metallic = 0f,
            Color? emission = null, Texture2D baseMap = null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null)
                return null;
            var m = new Material(lit) { name = name };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            if (baseMap != null)
                m.SetTexture("_BaseMap", baseMap);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                if (baseMap != null)
                    m.SetTexture("_EmissionMap", baseMap);
            }
            return m;
        }

        public static void DestroyRuntime(Object obj)
        {
            if (obj == null)
                return;
            if (Application.isPlaying)
                Object.Destroy(obj);
            else
                Object.DestroyImmediate(obj);
        }
    }
}
