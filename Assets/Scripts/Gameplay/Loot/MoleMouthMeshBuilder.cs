using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GhostHunter.Gameplay.Loot
{
    /// <summary>
    /// 1인칭 입 운반 연출용 두더지 주둥이·앞니·아래턱 3D 메시(상악·하악 분리)와 URP 머티리얼을 절차적으로 생성한다.
    /// <para>
    /// 색상은 캐릭터 모델(<c>Assets/Mesh/T-Pose.fbm/Mole_BaseColor.png</c>)의 갈색 털·크림색 볼·분홍 코·상아색 앞니
    /// 팔레트를 그대로 따르며, 별도 에셋·프리팹 배선 없이 단독 테스트와 모든 스테이지·빌드에서 동일하게 표시된다.
    /// </para>
    /// </summary>
    public static class MoleMouthMeshBuilder
    {
        public const int SubmeshFur = 0;
        public const int SubmeshCream = 1;
        public const int SubmeshPink = 2;
        public const int SubmeshTeeth = 3;
        public const int SubmeshInner = 4;
        public const int SubmeshCount = 5;

        // Mole_BaseColor.png 실측 팔레트
        private static readonly Color FurColor = new(0.48f, 0.34f, 0.20f, 1f);
        private static readonly Color CreamColor = new(0.92f, 0.78f, 0.54f, 1f);
        private static readonly Color PinkColor = new(0.91f, 0.43f, 0.58f, 1f);
        private static readonly Color TeethColor = new(0.99f, 0.97f, 0.91f, 1f);
        private static readonly Color InnerColor = new(0.24f, 0.10f, 0.13f, 1f);

        private sealed class MeshBuffer
        {
            public readonly List<Vector3> Vertices = new(1024);
            public readonly List<Vector3> Normals = new(1024);
            public readonly List<Vector2> Uvs = new(1024);
            public readonly List<int>[] SubmeshTris;

            public MeshBuffer()
            {
                SubmeshTris = new List<int>[SubmeshCount];
                for (int i = 0; i < SubmeshCount; i++)
                    SubmeshTris[i] = new List<int>(512);
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                if (Vertices.Count > 65000)
                    mesh.indexFormat = IndexFormat.UInt32;

                mesh.SetVertices(Vertices);
                mesh.SetNormals(Normals);
                mesh.SetUVs(0, Uvs);
                mesh.subMeshCount = SubmeshCount;
                for (int i = 0; i < SubmeshCount; i++)
                    mesh.SetTriangles(SubmeshTris[i], i);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        /// <summary>
        /// 1인칭 상악(두더지 갈색 콧등 · 크림 볼 주머니 · 분홍 코 · 분홍 잇몸 · 큼직한 앞니 2개 · 송곳니 · 수염 6가닥) 메시를 만든다.
        /// 피벗은 턱 경첩 원점(0, 0, 0), +Z 전방.
        /// </summary>
        public static Mesh BuildUpperJawMesh(string name = "SM_MoleMouth_Upper_Runtime")
        {
            var buf = new MeshBuffer();

            // 1) 갈색 콧등 아치(눈 아래에서 앞으로 뻗어 내려가는 두더지 주둥이 등)
            AddEllipsoid(buf, SubmeshFur,
                center: new Vector3(0f, 0.015f, 0.042f),
                radii: new Vector3(0.056f, 0.024f, 0.052f),
                rotation: Quaternion.Euler(9f, 0f, 0f),
                latSegments: 10, lonSegments: 16);

            // 2) 좌·우 통통한 크림색 볼/주둥이 쿠션
            AddEllipsoid(buf, SubmeshCream,
                center: new Vector3(-0.036f, -0.002f, 0.058f),
                radii: new Vector3(0.030f, 0.019f, 0.033f),
                rotation: Quaternion.Euler(8f, -20f, 10f),
                latSegments: 8, lonSegments: 14);
            AddEllipsoid(buf, SubmeshCream,
                center: new Vector3(0.036f, -0.002f, 0.058f),
                radii: new Vector3(0.030f, 0.019f, 0.033f),
                rotation: Quaternion.Euler(8f, 20f, -10f),
                latSegments: 8, lonSegments: 14);

            // 3) 둥글고 촉촉한 분홍 두더지 코 끝
            AddEllipsoid(buf, SubmeshPink,
                center: new Vector3(0f, 0.011f, 0.088f),
                radii: new Vector3(0.019f, 0.013f, 0.015f),
                rotation: Quaternion.Euler(14f, 0f, 0f),
                latSegments: 8, lonSegments: 14);

            // 콧구멍 음영 점 2개
            AddEllipsoid(buf, SubmeshInner,
                center: new Vector3(-0.0075f, 0.0085f, 0.100f),
                radii: new Vector3(0.0036f, 0.0028f, 0.0025f),
                rotation: Quaternion.Euler(0f, -18f, 0f),
                latSegments: 5, lonSegments: 8);
            AddEllipsoid(buf, SubmeshInner,
                center: new Vector3(0.0075f, 0.0085f, 0.100f),
                radii: new Vector3(0.0036f, 0.0028f, 0.0025f),
                rotation: Quaternion.Euler(0f, 18f, 0f),
                latSegments: 5, lonSegments: 8);

            // 4) 분홍 상악 잇몸 & 어두운 입천장
            AddEllipsoid(buf, SubmeshPink,
                center: new Vector3(0f, -0.011f, 0.062f),
                radii: new Vector3(0.043f, 0.009f, 0.020f),
                rotation: Quaternion.identity,
                latSegments: 6, lonSegments: 12);
            AddEllipsoid(buf, SubmeshInner,
                center: new Vector3(0f, -0.009f, 0.044f),
                radii: new Vector3(0.041f, 0.010f, 0.028f),
                rotation: Quaternion.identity,
                latSegments: 6, lonSegments: 12);

            // 5) 두더지 시그니처 상악 앞니 2개(약간 앞으로 뻗어 가구 모서리를 꽉 찍어 무는 치즐형)
            AddBuckTooth(buf, SubmeshTeeth,
                rootCenter: new Vector3(-0.013f, -0.009f, 0.072f),
                width: 0.022f, height: 0.036f, thickness: 0.010f,
                pointDown: true,
                rotation: Quaternion.Euler(-11f, -5f, 2.5f));
            AddBuckTooth(buf, SubmeshTeeth,
                rootCenter: new Vector3(0.013f, -0.009f, 0.072f),
                width: 0.022f, height: 0.036f, thickness: 0.010f,
                pointDown: true,
                rotation: Quaternion.Euler(-11f, 5f, -2.5f));

            // 6) 좌·우 작은 옆니(송곳니 너브)
            AddEllipsoid(buf, SubmeshTeeth,
                center: new Vector3(-0.032f, -0.018f, 0.062f),
                radii: new Vector3(0.0068f, 0.0115f, 0.0058f),
                rotation: Quaternion.Euler(-8f, -14f, 6f),
                latSegments: 6, lonSegments: 10);
            AddEllipsoid(buf, SubmeshTeeth,
                center: new Vector3(0.032f, -0.018f, 0.062f),
                radii: new Vector3(0.0068f, 0.0115f, 0.0058f),
                rotation: Quaternion.Euler(-8f, 14f, -6f),
                latSegments: 6, lonSegments: 10);

            // 7) 좌·우 귀여운 수염 3가닥씩
            AddWhisker(buf, SubmeshInner, new Vector3(-0.050f, 0.003f, 0.066f), new Vector3(-0.102f, 0.012f, 0.076f), 0.0020f);
            AddWhisker(buf, SubmeshInner, new Vector3(-0.052f, -0.002f, 0.064f), new Vector3(-0.106f, -0.002f, 0.072f), 0.0020f);
            AddWhisker(buf, SubmeshInner, new Vector3(-0.049f, -0.007f, 0.062f), new Vector3(-0.098f, -0.015f, 0.068f), 0.0018f);

            AddWhisker(buf, SubmeshInner, new Vector3(0.050f, 0.003f, 0.066f), new Vector3(0.102f, 0.012f, 0.076f), 0.0020f);
            AddWhisker(buf, SubmeshInner, new Vector3(0.052f, -0.002f, 0.064f), new Vector3(0.106f, -0.002f, 0.072f), 0.0020f);
            AddWhisker(buf, SubmeshInner, new Vector3(0.049f, -0.007f, 0.062f), new Vector3(0.098f, -0.015f, 0.068f), 0.0018f);

            return buf.ToMesh(name);
        }

        /// <summary>
        /// 1인칭 하악(크림 아랫입술·턱 · 갈색 턱 옆털 · 어두운 입안 · 분홍 혀 · 아랫앞니 2개) 메시를 만든다.
        /// 피벗은 하악 경첩 원점(0, 0, 0), +X 회전으로 입을 벌린다.
        /// </summary>
        public static Mesh BuildLowerJawMesh(string name = "SM_MoleMouth_Lower_Runtime")
        {
            var buf = new MeshBuffer();

            // 1) 크림색 아랫입술·턱 쿠션
            AddEllipsoid(buf, SubmeshCream,
                center: new Vector3(0f, -0.019f, 0.054f),
                radii: new Vector3(0.044f, 0.014f, 0.036f),
                rotation: Quaternion.Euler(-4f, 0f, 0f),
                latSegments: 8, lonSegments: 14);

            // 2) 좌·우 갈색 아랫볼 프레임
            AddEllipsoid(buf, SubmeshFur,
                center: new Vector3(-0.046f, -0.014f, 0.038f),
                radii: new Vector3(0.023f, 0.017f, 0.032f),
                rotation: Quaternion.Euler(0f, -16f, -8f),
                latSegments: 7, lonSegments: 12);
            AddEllipsoid(buf, SubmeshFur,
                center: new Vector3(0.046f, -0.014f, 0.038f),
                radii: new Vector3(0.023f, 0.017f, 0.032f),
                rotation: Quaternion.Euler(0f, 16f, 8f),
                latSegments: 7, lonSegments: 12);

            // 3) 입안 바닥 음영 & 분홍 혀(입을 벌릴 때 살짝 보임)
            AddEllipsoid(buf, SubmeshInner,
                center: new Vector3(0f, -0.012f, 0.044f),
                radii: new Vector3(0.035f, 0.008f, 0.028f),
                rotation: Quaternion.identity,
                latSegments: 6, lonSegments: 12);
            AddEllipsoid(buf, SubmeshPink,
                center: new Vector3(0f, -0.007f, 0.050f),
                radii: new Vector3(0.022f, 0.0075f, 0.022f),
                rotation: Quaternion.Euler(5f, 0f, 0f),
                latSegments: 7, lonSegments: 12);

            // 4) 아랫앞니 2개(위로 솟아 상악 앞니와 가구 모서리를 위아래로 맞물림)
            AddBuckTooth(buf, SubmeshTeeth,
                rootCenter: new Vector3(-0.010f, -0.013f, 0.068f),
                width: 0.016f, height: 0.021f, thickness: 0.008f,
                pointDown: false,
                rotation: Quaternion.Euler(10f, -4f, -2f));
            AddBuckTooth(buf, SubmeshTeeth,
                rootCenter: new Vector3(0.010f, -0.013f, 0.068f),
                width: 0.016f, height: 0.021f, thickness: 0.008f,
                pointDown: false,
                rotation: Quaternion.Euler(10f, 4f, 2f));

            return buf.ToMesh(name);
        }

        /// <summary>URP Lit 기반 두더지 주둥이·앞니 5종 런타임 머티리얼을 생성한다.</summary>
        public static Material[] CreateRuntimeMaterials()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Sprites/Default");

            return new[]
            {
                MakeMaterial(shader, "M_MoleMouth_Fur_Runtime", FurColor, smoothness: 0.16f),
                MakeMaterial(shader, "M_MoleMouth_Cream_Runtime", CreamColor, smoothness: 0.22f),
                MakeMaterial(shader, "M_MoleMouth_Pink_Runtime", PinkColor, smoothness: 0.48f),
                MakeMaterial(shader, "M_MoleMouth_Teeth_Runtime", TeethColor, smoothness: 0.76f),
                MakeMaterial(shader, "M_MoleMouth_Inner_Runtime", InnerColor, smoothness: 0.12f),
            };
        }

        private static Material MakeMaterial(Shader shader, string name, Color color, float smoothness)
        {
            var mat = new Material(shader) { name = name };
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color"))
                mat.SetColor("_Color", color);
            if (mat.HasProperty("_Metallic"))
                mat.SetFloat("_Metallic", 0f);
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", smoothness);
            return mat;
        }

        private static void AddEllipsoid(
            MeshBuffer buf,
            int submesh,
            Vector3 center,
            Vector3 radii,
            Quaternion rotation,
            int latSegments,
            int lonSegments)
        {
            int startVertex = buf.Vertices.Count;
            int stride = lonSegments + 1;

            for (int lat = 0; lat <= latSegments; lat++)
            {
                float v = lat / (float)latSegments;
                float phi = v * Mathf.PI;
                float sinPhi = Mathf.Sin(phi);
                float cosPhi = Mathf.Cos(phi);

                for (int lon = 0; lon <= lonSegments; lon++)
                {
                    float u = lon / (float)lonSegments;
                    float theta = u * Mathf.PI * 2f;
                    float sinTheta = Mathf.Sin(theta);
                    float cosTheta = Mathf.Cos(theta);

                    Vector3 unit = new(sinTheta * sinPhi, cosPhi, cosTheta * sinPhi);
                    Vector3 localPos = new(unit.x * radii.x, unit.y * radii.y, unit.z * radii.z);
                    Vector3 localNormal = new(
                        unit.x / Mathf.Max(1e-4f, radii.x),
                        unit.y / Mathf.Max(1e-4f, radii.y),
                        unit.z / Mathf.Max(1e-4f, radii.z));
                    localNormal = localNormal.sqrMagnitude > 1e-8f ? localNormal.normalized : Vector3.up;

                    buf.Vertices.Add(center + rotation * localPos);
                    buf.Normals.Add((rotation * localNormal).normalized);
                    buf.Uvs.Add(new Vector2(u, 1f - v));
                }
            }

            List<int> tris = buf.SubmeshTris[submesh];
            for (int lat = 0; lat < latSegments; lat++)
            {
                int row0 = startVertex + lat * stride;
                int row1 = startVertex + (lat + 1) * stride;
                for (int lon = 0; lon < lonSegments; lon++)
                {
                    int a = row0 + lon;
                    int b = row1 + lon;
                    int c = row0 + lon + 1;
                    int d = row1 + lon + 1;

                    // 북극/남극 퇴화 삼각형은 건너뛰어 법선·바인딩을 깨끗하게 유지한다.
                    if (lat > 0)
                    {
                        tris.Add(a);
                        tris.Add(b);
                        tris.Add(c);
                    }
                    if (lat < latSegments - 1)
                    {
                        tris.Add(b);
                        tris.Add(d);
                        tris.Add(c);
                    }
                }
            }
        }

        /// <summary>둥글게 모깎기된 치즐형 앞니(윗면 뿌리 → 끝단으로 얇아지며 살짝 굽은 두더지 앞니).</summary>
        private static void AddBuckTooth(
            MeshBuffer buf,
            int submesh,
            Vector3 rootCenter,
            float width,
            float height,
            float thickness,
            bool pointDown,
            Quaternion rotation)
        {
            const int rings = 6;
            const int radial = 12;
            int startVertex = buf.Vertices.Count;
            int stride = radial + 1;
            float dirY = pointDown ? -1f : 1f;

            for (int r = 0; r <= rings; r++)
            {
                float t = r / (float)rings;
                // 끝단(t=1)으로 갈수록 두께가 얇아지고 살짝 둥글게 모여 치즐 모양을 만든다.
                float y = dirY * (height * t);
                float widthScale = 1f - 0.14f * t * t;
                float thickScale = Mathf.Lerp(1f, 0.36f, t * t);
                if (r == rings)
                {
                    widthScale *= 0.82f;
                    thickScale *= 0.45f;
                }
                float curveZ = Mathf.Sin(t * Mathf.PI) * thickness * 0.28f;
                float rx = width * 0.5f * widthScale;
                float rz = thickness * 0.5f * thickScale;

                for (int s = 0; s <= radial; s++)
                {
                    float u = s / (float)radial;
                    float angle = u * Mathf.PI * 2f;
                    float cosA = Mathf.Cos(angle);
                    float sinA = Mathf.Sin(angle);

                    // 슈퍼타원(|x|^n + |z|^n = 1, n=3)으로 둥근 사각 앞니 단면을 만든다.
                    float sx = Mathf.Sign(cosA) * Mathf.Pow(Mathf.Abs(cosA), 0.68f);
                    float sz = Mathf.Sign(sinA) * Mathf.Pow(Mathf.Abs(sinA), 0.68f);

                    Vector3 localPos = new(sx * rx, y, sz * rz + curveZ);
                    Vector3 localNormal = new(sx / Mathf.Max(1e-4f, rx), 0f, sz / Mathf.Max(1e-4f, rz));
                    if (r == rings)
                        localNormal += new Vector3(0f, dirY * 1.4f, 0f);
                    localNormal = localNormal.sqrMagnitude > 1e-8f ? localNormal.normalized : new Vector3(0f, dirY, 0f);

                    buf.Vertices.Add(rootCenter + rotation * localPos);
                    buf.Normals.Add((rotation * localNormal).normalized);
                    buf.Uvs.Add(new Vector2(u, t));
                }
            }

            List<int> tris = buf.SubmeshTris[submesh];
            for (int r = 0; r < rings; r++)
            {
                int row0 = startVertex + r * stride;
                int row1 = startVertex + (r + 1) * stride;
                for (int s = 0; s < radial; s++)
                {
                    int a = row0 + s;
                    int b = row1 + s;
                    int c = row0 + s + 1;
                    int d = row1 + s + 1;
                    AddOutwardQuad(buf.Vertices, buf.Normals, tris, a, b, d, c);
                }
            }

            // 앞니 끝단 캡
            int tipCenter = buf.Vertices.Count;
            Vector3 tipLocal = new(0f, dirY * (height * 1.02f), 0f);
            Vector3 tipNormal = (rotation * new Vector3(0f, dirY, 0f)).normalized;
            buf.Vertices.Add(rootCenter + rotation * tipLocal);
            buf.Normals.Add(tipNormal);
            buf.Uvs.Add(new Vector2(0.5f, 1f));

            int tipRing = startVertex + rings * stride;
            for (int s = 0; s < radial; s++)
            {
                int v0 = tipRing + s;
                int v1 = tipRing + s + 1;
                AddOutwardTriangle(buf.Vertices, tris, tipCenter, v0, v1, tipNormal);
            }
        }

        private static void AddWhisker(MeshBuffer buf, int submesh, Vector3 start, Vector3 end, float baseRadius)
        {
            const int sides = 5;
            Vector3 axis = end - start;
            float length = axis.magnitude;
            if (length < 1e-4f)
                return;

            Vector3 dir = axis / length;
            Vector3 ortho = Mathf.Abs(Vector3.Dot(dir, Vector3.up)) > 0.9f ? Vector3.forward : Vector3.up;
            Vector3 right = Vector3.Cross(ortho, dir).normalized;
            Vector3 up = Vector3.Cross(dir, right).normalized;

            int baseStart = buf.Vertices.Count;
            for (int i = 0; i <= sides; i++)
            {
                float angle = (i / (float)sides) * Mathf.PI * 2f;
                Vector3 n = (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)).normalized;
                buf.Vertices.Add(start + n * baseRadius);
                buf.Normals.Add(n);
                buf.Uvs.Add(new Vector2(i / (float)sides, 0f));
            }

            int tipIndex = buf.Vertices.Count;
            buf.Vertices.Add(end);
            buf.Normals.Add(dir);
            buf.Uvs.Add(new Vector2(0.5f, 1f));

            List<int> tris = buf.SubmeshTris[submesh];
            for (int i = 0; i < sides; i++)
            {
                int a = baseStart + i;
                int b = baseStart + i + 1;
                Vector3 desired = (buf.Normals[a] + buf.Normals[b]).normalized;
                AddOutwardTriangle(buf.Vertices, tris, a, tipIndex, b, desired);
            }
        }

        private static void AddOutwardQuad(
            List<Vector3> vertices,
            List<Vector3> normals,
            List<int> tris,
            int a,
            int b,
            int d,
            int c)
        {
            Vector3 desired = (normals[a] + normals[b] + normals[c] + normals[d]).normalized;
            AddOutwardTriangle(vertices, tris, a, b, c, desired);
            AddOutwardTriangle(vertices, tris, b, d, c, desired);
        }

        private static void AddOutwardTriangle(
            List<Vector3> vertices,
            List<int> tris,
            int i0,
            int i1,
            int i2,
            Vector3 desiredNormal)
        {
            Vector3 cross = Vector3.Cross(vertices[i1] - vertices[i0], vertices[i2] - vertices[i0]);
            if (Vector3.Dot(cross, desiredNormal) >= 0f)
            {
                tris.Add(i0);
                tris.Add(i1);
                tris.Add(i2);
            }
            else
            {
                tris.Add(i0);
                tris.Add(i2);
                tris.Add(i1);
            }
        }
    }
}
